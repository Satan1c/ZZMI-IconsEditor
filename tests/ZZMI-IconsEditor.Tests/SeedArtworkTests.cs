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
    public void The_ini_gains_the_kind_entry_after_custom_art_and_reopen()
    {
        var workspace = OpenWithAlice();
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        AddCustom(workspace, circle);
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
    public void Resetting_all_defaults_restores_every_slot_to_its_bundled_file()
    {
        var workspace = OpenWithAlice();
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        AddCustom(workspace, circle);
        AddCustom(workspace, rectangle);
        var menuBefore = workspace.GetLiveTexture(menu);
        var menuBytes = File.ReadAllBytes(menuBefore);

        var result = workspace.ResetArtwork(workspace.Slots);

        Assert.Empty(result.Failures.Select(failure => failure.Error.Message));
        Assert.True(result.Restored >= 3);
        Assert.Equal(menuBytes, File.ReadAllBytes(workspace.GetLiveTexture(menu)));
        Assert.Equal(File.ReadAllBytes(workspace.GetDefaultTexture(circle)), File.ReadAllBytes(workspace.GetLiveTexture(circle)));
        Assert.Equal(File.ReadAllBytes(workspace.GetDefaultTexture(rectangle)), File.ReadAllBytes(workspace.GetLiveTexture(rectangle)));
        Assert.Single(workspace.GetIconChoices(circle), choice => choice.IsBundled && choice.IsActive);
        Assert.True(File.Exists(CircleTexturePath()));
        Assert.True(File.Exists(RectangleTexturePath()));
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
