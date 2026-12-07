using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

// The "start from menu art" composition: load the character's menu texture, center-frame it, render
// through the kind's mask at the kind's dimensions, and save it as a new custom variant. These tests
// pin the pipeline the host action (EditorWindow.Artwork.cs SeedFromMenuArt) runs, which the Avalonia
// window keeps untestable headlessly.
public sealed class SeedArtworkTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-seed-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private ModWorkspace OpenWithAlice()
    {
        var path = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.SolidPng(32, SKColors.Green));
        return ModWorkspace.Open(_directory);
    }

    // Mirrors SeedFromMenuArt: the card menu texture through the kind's mask at the kind's dimensions.
    private static byte[] Seed(ModWorkspace workspace, Slot target)
    {
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        using var source = Crop.Load(workspace.GetLiveTexture(menu));
        using var mask = IconMask.Load(target.Kind);
        return Crop.Render(source, mask, target.Width, target.Height, Framing.Centered, gameOrientation: true);
    }

    private void SeedSlot(ModWorkspace workspace, Slot target) =>
        workspace.SaveArtwork(target, Seed(workspace, target), null, n => $"Custom {n}", asNew: true);

    [Fact]
    public void The_circle_seed_lands_at_kind_dimensions_with_masked_corners()
    {
        var workspace = OpenWithAlice();
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        SeedSlot(workspace, circle);

        var choice = Assert.Single(workspace.GetIconChoices(circle));
        Assert.False(choice.IsBundled);
        Assert.Null(choice.Crop); // the seed keeps no stored source to re-crop from

        using var rendered = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        Assert.Equal(256, rendered.Width);
        Assert.Equal(256, rendered.Height);
        Assert.Equal(0, rendered.GetPixel(1, 1).Alpha);       // outside the circle: masked away
        Assert.Equal(255, rendered.GetPixel(128, 128).Alpha); // center: kept
    }

    [Fact]
    public void The_rectangle_seed_keeps_the_full_frame_at_its_own_dimensions()
    {
        var workspace = OpenWithAlice();
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        SeedSlot(workspace, rectangle);

        var choice = Assert.Single(workspace.GetIconChoices(rectangle));
        using var rendered = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        Assert.Equal(128, rendered.Width);
        Assert.Equal(64, rendered.Height);
        Assert.Equal(255, rendered.GetPixel(1, 1).Alpha);
        Assert.Equal(255, rendered.GetPixel(126, 62).Alpha);
    }

    [Fact]
    public void Seeding_a_kind_leaves_the_menu_slot_untouched()
    {
        var workspace = OpenWithAlice();
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        var bundled = workspace.GetDefaultTexture(menu);
        var before = File.ReadAllBytes(bundled);

        SeedSlot(workspace, workspace.Slots.Single(slot => slot.Kind == IconKind.Circle));

        // The seed writes only the kind's own variant folder; the menu's bundled file and its live art stay put.
        Assert.Equal(before, File.ReadAllBytes(bundled));
    }

    [Fact]
    public void The_ini_gains_the_kind_entry_after_a_seed_and_reopen()
    {
        var workspace = OpenWithAlice();
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        SeedSlot(workspace, circle);
        ModWorkspace.Open(_directory);

        var ini = File.ReadAllText(Path.Combine(_directory, "Icons.ini"));
        Assert.Contains("[TextureOverride.Alice.Default.Circle]", ini, StringComparison.Ordinal);
    }

    [Fact]
    public void Seeding_one_kind_leaves_the_sibling_slots_clean_after_a_reopen()
    {
        var workspace = OpenWithAlice();
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        SeedSlot(workspace, circle);
        var reopened = ModWorkspace.Open(_directory);

        Assert.Empty(reopened.MigrationIssues);
        var menu = reopened.Slots.Single(slot => slot.Kind == IconKind.Menu);
        Assert.Single(reopened.GetIconChoices(menu), choice => choice.IsBundled && choice.IsActive);
        Assert.Equal(File.ReadAllBytes(reopened.GetDefaultTexture(menu)), File.ReadAllBytes(reopened.GetLiveTexture(menu)));
    }
}
