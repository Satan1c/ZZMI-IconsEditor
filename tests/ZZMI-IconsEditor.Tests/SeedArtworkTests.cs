using System.Buffers.Binary;
using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

// Custom artwork saved over the bundled defaults of a full character: sibling slots stay untouched,
// the ini keeps its entries, and reset or restore returns every slot to its bundled file.
public sealed class SeedArtworkTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-seed-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private ModWorkspace OpenWithAlice()
    {
        var path = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.SolidPng(32, SKColors.Green));
        TestImages.WriteDefaultIcons(_directory);
        return ModWorkspace.Open(_directory);
    }

    private static void AddCustom(ModWorkspace workspace, Slot target)
    {
        var (width, height) = target.RenderSize;
        workspace.SaveArtwork(target, TestImages.SolidPng(width, height, SKColors.Blue), null, n => $"Custom {n}", asNew: true);
    }

    [Fact]
    public void Customizing_a_kind_leaves_the_menu_slot_untouched()
    {
        var workspace = OpenWithAlice();
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        var bundled = workspace.GetDefaultTexture(menu);
        var before = File.ReadAllBytes(bundled);

        AddCustom(workspace, workspace.Slots.Single(slot => slot.Kind == IconKind.Circle));

        // The custom art writes only the kind's own variant folder; the menu's bundled file and its live art stay put.
        Assert.Equal(before, File.ReadAllBytes(bundled));
    }


    [Fact]
    public void Shape_artwork_is_listed_in_the_ini_after_enabling_the_shape()
    {
        var workspace = OpenWithAlice();
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        AddCustom(workspace, circle);
        Assert.False(File.Exists(Path.Combine(_directory, "Circle.ini")));
        workspace.SetSlot(circle, true);
        ModWorkspace.Open(_directory);

        var ini = File.ReadAllText(Path.Combine(_directory, "Circle.ini"));
        Assert.Contains("[TextureOverride.Alice.Default.Circle]", ini, StringComparison.Ordinal);
    }


    [Fact]
    public void Adjusting_a_copy_of_a_bundled_default_keeps_the_bundled_orientation()
    {
        // The AdjustCopy-bundled-fallback pipeline: the bundled default is the one game-oriented
        // dialog source, so EditCrop normalizes it to upright at load, the preview shows it upright
        // (no flip), and the save render flips exactly once. The stored texture must match the
        // bundled file's own orientation (pixel-row probe), not an inverted one.
        var upright = TestImages.TopWhiteBottomBlackPng(64);
        var card = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(card)!);
        File.WriteAllBytes(card, TestImages.FlipVertical(upright));
        TestImages.WriteDefaultIcons(_directory);
        var workspace = ModWorkspace.Open(_directory);
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        var bundled = workspace.GetDefaultTexture(menu);

        // The dialog load: the bundled default comes back upright (white top half on top).
        using var normalized = Crop.LoadUpright(bundled, gameOriented: true);
        Assert.Equal(SKColors.White, normalized.GetPixel(32, 16));
        Assert.Equal(SKColors.Black, normalized.GetPixel(32, 48));

        // The save render flips the upright source exactly once, like the crop dialog's save path;
        // the save stores the upright bitmap (not the stored file's raw bytes) as the re-crop
        // source, keeping editor/sources' "upright raw files" contract.
        var png = Crop.Render(normalized, null, 64, 64, Framing.Centered, gameOrientation: true);
        var source = Crop.Encode(normalized);
        workspace.SaveArtwork(menu, png, null, n => $"Custom {n}", asNew: true,
            new CropUpload(source, Framing.Centered, Partial: false));

        var choice = Assert.Single(workspace.GetIconChoices(menu), candidate => !candidate.IsBundled);
        using var stored = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        using var original = SKBitmap.Decode(File.ReadAllBytes(bundled));
        for (var row = 0; row < 64; row++)
            Assert.Equal(original.GetPixel(32, row), stored.GetPixel(32, row));

        // The stored re-crop source is upright: RecropIcon loads it as-is (no normalization flag)
        // and one render flip returns the same orientation as the original save.
        var storedSource = Path.Combine(_directory, "editor", "sources", "custom", "female", "alice", "default", choice.Id + ".png");
        Assert.Equal(source, File.ReadAllBytes(storedSource));
        using var reloaded = Crop.Load(storedSource);
        var recropped = Crop.Render(reloaded, null, 64, 64, Framing.Centered, gameOrientation: true);
        using var reRendered = SKBitmap.Decode(recropped);
        Assert.Equal(stored.GetPixel(32, 8), reRendered.GetPixel(32, 8));
        Assert.Equal(stored.GetPixel(32, 56), reRendered.GetPixel(32, 56));
    }


    [Fact]
    public void Customizing_one_kind_leaves_the_sibling_slots_clean_after_a_reopen()
    {
        var workspace = OpenWithAlice();
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        AddCustom(workspace, circle);
        var reopened = ModWorkspace.Open(_directory);

        Assert.Empty(reopened.MigrationIssues);
        var menu = reopened.Slots.Single(slot => slot.Kind == IconKind.Menu);
        Assert.Single(reopened.GetIconChoices(menu), choice => choice.IsBundled && choice.IsActive);
        Assert.Equal(File.ReadAllBytes(reopened.GetDefaultTexture(menu)), File.ReadAllBytes(reopened.GetLiveTexture(menu)));
    }


    [Fact]
    public void Resetting_all_defaults_restores_menus_and_removes_shapes_for_every_agent()
    {
        TestImages.WriteDefault(_directory, "female/ellen/default/default.menu.6fdd590c.png", 32);
        TestImages.WriteDefault(_directory, "female/ellen/default/default.circle.aaaa0001.png", 128);
        TestImages.WriteDefault(_directory, "female/ellen/default/default.rectangle.6c54850d.png", 128, 64);
        var workspace = OpenWithAlice();
        foreach (var slot in workspace.Slots)
        {
            workspace.SetSlot(slot, true);
            AddCustom(workspace, slot);
        }

        var result = workspace.ResetArtwork(workspace.Slots);
        var reopened = ModWorkspace.Open(_directory);
        var switches = reopened.GetSwitches();

        Assert.Empty(result.Failures);
        Assert.Equal(6, result.Restored);
        foreach (var menu in reopened.Slots.Where(slot => slot.Kind == IconKind.Menu))
        {
            Assert.True(switches.IsEnabled(menu));
            Assert.Equal(reopened.GetDefaultTexture(menu), reopened.GetLiveTexture(menu));
        }

        foreach (var shape in reopened.Slots.Where(slot => slot.Kind != IconKind.Menu))
        {
            Assert.False(switches.IsEnabled(shape));
            Assert.False(reopened.HasGameTexture(shape));
            Assert.Contains(reopened.GetIconChoices(shape), choice => !choice.IsBundled);
            Assert.False(File.Exists(Path.Combine(_directory, shape.Kind.IniFile())));
        }
    }

    [Fact]
    public void Restoring_one_agent_removes_only_that_agents_shape_overrides()
    {
        TestImages.WriteDefault(_directory, "female/ellen/default/default.menu.6fdd590c.png", 32);
        TestImages.WriteDefault(_directory, "female/ellen/default/default.rectangle.6c54850d.png", 128, 64);
        var workspace = OpenWithAlice();
        var slots = workspace.Slots.Where(slot => slot.AgentId == "alice").ToArray();
        foreach (var slot in workspace.Slots)
        {
            workspace.SetSlot(slot, true);
            if (slot.AgentId != "alice")
                continue;
            AddCustom(workspace, slot);
        }

        var menu = slots.Single(slot => slot.Kind == IconKind.Menu);
        File.Delete(workspace.GetLiveTexture(menu));
        File.Delete(Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.dds"));
        workspace = ModWorkspace.Open(_directory);
        Assert.Contains(workspace.MigrationIssues, issue => issue.Slot.Key == menu.Key);

        var result = workspace.ResetArtwork(slots);
        Assert.Empty(workspace.MigrationIssues);
        Assert.Contains(menu.Override, File.ReadAllText(Path.Combine(_directory, menu.Kind.IniFile())));

        var reopened = ModWorkspace.Open(_directory);
        var switches = reopened.GetSwitches();

        Assert.Empty(result.Failures);
        Assert.Equal(3, result.Restored);
        Assert.True(switches.IsEnabled(menu));
        Assert.Contains(reopened.GetIconChoices(menu), choice => choice.IsBundled && choice.IsActive);

        foreach (var shape in slots.Where(slot => slot.Kind != IconKind.Menu))
        {
            Assert.False(switches.IsEnabled(shape));
            Assert.False(reopened.HasGameTexture(shape));
            Assert.Contains(reopened.GetIconChoices(shape), choice => !choice.IsBundled && choice.IsActive);
        }

        var ellen = reopened.Slots.Single(slot => slot.AgentId == "ellen" && slot.Kind == IconKind.Rectangle);
        Assert.True(switches.IsEnabled(ellen));
        Assert.True(reopened.HasGameTexture(ellen));
        Assert.False(File.Exists(Path.Combine(_directory, "Circle.ini")));
        var rectangleIni = File.ReadAllText(Path.Combine(_directory, ellen.Kind.IniFile()));
        Assert.Contains(ellen.Override, rectangleIni);
        Assert.DoesNotContain(slots.Single(slot => slot.Kind == IconKind.Rectangle).Override, rectangleIni);

        var rectangle = slots.Single(slot => slot.Kind == IconKind.Rectangle);
        reopened.SetSlot(rectangle, true);
        Assert.True(reopened.HasGameTexture(rectangle));
        Assert.Contains(rectangle.Override, File.ReadAllText(Path.Combine(_directory, rectangle.Kind.IniFile())));
    }

    [Fact]
    public void A_wide_rectangle_slot_accepts_legacy_art_and_saves_new_crops_at_256_by_128()
    {
        var path = TestImages.WriteDefault(_directory, "female/alice/default/default.rectangle.93ef2127.png", 164, 64);
        var workspace = ModWorkspace.Open(_directory);
        var slot = Assert.Single(workspace.Slots);
        var legacy = TestImages.SolidPng(328, 128, SKColors.Green);
        workspace.SaveArtwork(slot, legacy);

        workspace = ModWorkspace.Open(_directory);
        Assert.Empty(workspace.MigrationIssues);
        Assert.Equal(legacy, File.ReadAllBytes(workspace.GetLiveTexture(slot)));
        Assert.Equal((256, 128), slot.RenderSize);

        using var source = Crop.LoadUpright(path, gameOriented: true);
        var (width, height) = slot.RenderSize;
        var crop = Crop.Render(source, null, width, height, Framing.Centered, gameOrientation: true);
        workspace.SaveArtwork(slot, crop);

        Assert.Equal(crop, File.ReadAllBytes(workspace.GetLiveTexture(slot)));
        Assert.Equal((width, height), DdsSize(RectangleTexturePath()));
    }

    private static (int Width, int Height) DdsSize(string path)
    {
        var header = File.ReadAllBytes(path);
        return (
            BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(DdsHeader.WidthOffset)),
            BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(DdsHeader.HeightOffset)));
    }

    [Fact]
    public void Restoring_the_bundled_default_of_a_circle_slot_restores_the_bundled_png()
    {
        var workspace = OpenWithAlice();
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        AddCustom(workspace, circle);

        workspace.ActivateArtwork(circle, ModWorkspace.Bundled);

        Assert.Single(workspace.GetIconChoices(circle), choice => choice.IsBundled && choice.IsActive);
        Assert.Equal(DdsWriter.FromPng(File.ReadAllBytes(workspace.GetDefaultTexture(circle))), File.ReadAllBytes(CircleTexturePath()));
    }


    private string CircleTexturePath() => Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds");

    private string RectangleTexturePath() => Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.rectangle.dds");
}
