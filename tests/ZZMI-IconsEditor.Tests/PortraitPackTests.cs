using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class PortraitPackTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("zzmi-portraits-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void First_open_generates_menu_art_and_shape_defaults_use_the_full_portrait()
    {
        var folder = Path.Combine(root, "editor", "sources");
        Directory.CreateDirectory(folder);
        var sourcePath = Path.Combine(folder, "alice.png");
        File.WriteAllBytes(sourcePath, TestImages.TopWhiteBottomBlackPng(96));
        File.WriteAllText(Path.Combine(folder, "slots.json"), """
            {
              "female/alice/default/default.menu.12345678.png": {"source":"alice.png","width":64,"height":64},
              "female/alice/default/default.circle.12345679.png": {"source":"alice.png","width":32,"height":32},
              "female/alice/default/default.rectangle.12345670.png": {"source":"alice.png","width":128,"height":64}
            }
            """);

        var workspace = ModWorkspace.Open(root);
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        var portrait = workspace.GetFullImage(menu, workspace.Agents.Single());
        Assert.Equal(Path.Combine(workspace.Root, "editor", "sources", "alice.png"), portrait);
        Assert.True(workspace.HasGameTexture(menu));
        Assert.Contains(menu.Override, File.ReadAllText(Path.Combine(root, "Menu.ini")));

        var menuPath = workspace.GetDefaultTexture(menu);
        var created = File.GetLastWriteTimeUtc(menuPath);
        using var rendered = SKBitmap.Decode(menuPath);
        Assert.Equal((64, 64), (rendered.Width, rendered.Height));
        Assert.Equal(SKColors.Black, rendered.GetPixel(32, 16));
        Assert.Equal(SKColors.White, rendered.GetPixel(32, 48));

        foreach (var shape in workspace.Slots.Where(slot => slot.Kind != IconKind.Menu))
        {
            Assert.False(workspace.HasGameTexture(shape));
            Assert.Equal(portrait, workspace.PreferredKindSource(shape));
            workspace.EnsureDefaultIcon(shape);
            var choice = Assert.Single(workspace.GetIconChoices(shape));
            using var bitmap = SKBitmap.Decode(choice.ImagePath);
            Assert.Equal(shape.RenderSize, (bitmap.Width, bitmap.Height));
            Assert.Equal(SKColors.Black, bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 4));
            Assert.Equal(SKColors.White, bitmap.GetPixel(bitmap.Width / 2, 3 * bitmap.Height / 4));
        }

        ModWorkspace.Open(root);
        Assert.Equal(created, File.GetLastWriteTimeUtc(menuPath));
        Assert.False(Directory.Exists(Path.Combine(root, "editor", "defaults")));
    }

    [Fact]
    public void Reading_icon_choices_leaves_the_disk_alone_until_the_default_icon_is_ensured()
    {
        var folder = Path.Combine(root, "editor", "sources");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "alice.png"), TestImages.TopWhiteBottomBlackPng(96));
        File.WriteAllText(Path.Combine(folder, "slots.json"), """
            {
              "female/alice/default/default.menu.12345678.png": {"source":"alice.png","width":64,"height":64},
              "female/alice/default/default.circle.12345679.png": {"source":"alice.png","width":32,"height":32}
            }
            """);
        var workspace = ModWorkspace.Open(root);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        var before = Assert.Single(workspace.GetIconChoices(circle));

        Assert.False(File.Exists(before.ImagePath));

        workspace.EnsureDefaultIcon(circle);

        Assert.True(File.Exists(Assert.Single(workspace.GetIconChoices(circle)).ImagePath));
    }

    [Fact]
    public void A_source_pack_replaces_the_cached_legacy_default_for_the_same_slot()
    {
        TestImages.WriteDefault(root, "female/alice/default/default.menu.12345678.png", 64);
        TestImages.WriteDefault(root, "female/alice/default/default.circle.12345679.png", 32);

        var old = ModWorkspace.Open(root);
        var oldMenu = old.Slots.Single(slot => slot.Kind == IconKind.Menu);
        old.SaveArtwork(oldMenu, TestImages.SolidPng(64, SKColors.Blue));
        File.Delete(Path.Combine(root, "icons", "default", "female", "alice", "default", "default.dds"));

        var oldCircle = old.Slots.Single(slot => slot.Kind == IconKind.Circle);
        old.EnsureDefaultIcon(oldCircle);
        var oldChoice = Assert.Single(old.GetIconChoices(oldCircle));

        var folder = Path.Combine(root, "editor", "sources");
        Directory.CreateDirectory(folder);
        var source = Path.Combine(folder, "alice.png");
        File.WriteAllBytes(source, TestImages.SolidPng(96, SKColors.Red));
        var manifest = Path.Combine(folder, "slots.json");
        File.WriteAllText(manifest, """
            {
              "female/alice/default/default.menu.12345678.png": {"source":"alice.png","width":64,"height":64},
              "female/alice/default/default.circle.12345679.png": {"source":"alice.png","width":32,"height":32}
            }
            """);
        var olderThanCache = File.GetLastWriteTimeUtc(oldChoice.ImagePath).AddDays(-1);
        File.SetLastWriteTimeUtc(manifest, olderThanCache);
        File.SetLastWriteTimeUtc(source, olderThanCache);

        var updated = ModWorkspace.Open(root);
        var newMenu = updated.Slots.Single(slot => slot.Kind == IconKind.Menu);
        Assert.True(File.Exists(updated.GetDefaultTexture(newMenu)));
        Assert.True(updated.HasGameTexture(newMenu));
        using var active = SKBitmap.Decode(updated.GetLiveTexture(newMenu));
        Assert.Equal(SKColors.Blue, active.GetPixel(32, 32));

        var newCircle = updated.Slots.Single(slot => slot.Kind == IconKind.Circle);
        updated.EnsureDefaultIcon(newCircle);
        var newChoice = Assert.Single(updated.GetIconChoices(newCircle));
        using var bitmap = SKBitmap.Decode(newChoice.ImagePath);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(32, 32));
        Assert.True(File.Exists(oldChoice.ImagePath));
    }

    [Fact]
    public void Generated_menu_crop_keeps_the_recorded_transparent_overflow()
    {
        var (workspace, menu) = OpenMenuWithCrop("32_-16_96_48");

        using var rendered = SKBitmap.Decode(workspace.GetDefaultTexture(menu));
        Assert.Equal(SKColors.Red, rendered.GetPixel(32, 40));
        Assert.Equal(0, rendered.GetPixel(32, 52).Alpha);
    }

    // The published packs have boxes running past the right edge of their image (promeia, lycaon, severian).
    [Fact]
    public void Generated_menu_crop_past_the_right_edge_renders_transparent_margin_at_scale()
    {
        var (workspace, menu) = OpenMenuWithCrop("80_32_144_96");

        using var rendered = SKBitmap.Decode(workspace.GetDefaultTexture(menu));
        Assert.Equal(SKColors.Red, rendered.GetPixel(47, 32));
        Assert.Equal(0, rendered.GetPixel(49, 32).Alpha);
        Assert.Equal(SKColors.Red, rendered.GetPixel(24, 32));
    }

    [Fact]
    public void The_crop_editor_starts_a_box_past_the_image_with_partial_overlap_and_the_recorded_scale()
    {
        var (_, menu) = OpenMenuWithCrop("80_32_144_96");
        using var source = SKBitmap.Decode(TestImages.SolidPng(128, SKColors.Red));

        var start = CropStart.FromPortrait(source, menu);

        Assert.True(start.Partial);
        Assert.Equal(2, start.Framing.Zoom, 9);
    }

    private (ModWorkspace Workspace, Slot Menu) OpenMenuWithCrop(string crop)
    {
        var folder = Path.Combine(root, "editor", "sources");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "alice.png"), TestImages.SolidPng(128, SKColors.Red));
        File.WriteAllText(Path.Combine(folder, "slots.json"), $$"""
            {
              "female/alice/default/default.menu.12345678.{{crop}}.png": {"source":"alice.png","width":64,"height":64}
            }
            """);

        var workspace = ModWorkspace.Open(root);
        return (workspace, Assert.Single(workspace.Slots));
    }
}
