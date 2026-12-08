using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

// The "start from menu art" composition: load the character's menu texture, center-frame it, render
// through the kind's mask at the kind's render size (Slot.RenderSize: 2x for kinds), and save it as
// a new custom variant. These tests pin the pipeline the host action (EditorWindow.Artwork.cs
// SeedFromMenuArt) runs, which the Avalonia window keeps untestable headlessly.
public sealed class SeedArtworkTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-seed-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private ModWorkspace OpenWithAlice()
    {
        var path = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.SolidPng(32, SKColors.Green));
        TestImages.WriteShapeDefaults(_directory);
        return ModWorkspace.Open(_directory);
    }

    // Mirrors SeedFromMenuArt's source preference and render size: full portrait when present,
    // menu card otherwise, at the kind's render dimensions.
    private static byte[] Seed(ModWorkspace workspace, Slot target)
    {
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        var sourcePath = workspace.PreferredKindSource(target) ?? workspace.GetLiveTexture(menu);
        return EditorWindow.RenderSeed(sourcePath, target, uprightSource: workspace.PreferredKindSource(target) is not null);
    }

    private void SeedSlot(ModWorkspace workspace, Slot target) =>
        workspace.SaveArtwork(target, Seed(workspace, target), null, n => $"Custom {n}", asNew: true);

    [Fact]
    public void The_circle_seed_renders_at_twice_the_roster_size_with_masked_corners()
    {
        var workspace = OpenWithAlice();
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        SeedSlot(workspace, circle);

        var choice = Assert.Single(workspace.GetIconChoices(circle), candidate => !candidate.IsBundled);
        Assert.False(choice.IsBundled);
        Assert.Null(choice.Crop); // the seed keeps no stored source to re-crop from

        using var rendered = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        Assert.Equal(512, rendered.Width);  // 256 roster dims × KindRenderScale
        Assert.Equal(512, rendered.Height);
        Assert.Equal(0, rendered.GetPixel(2, 2).Alpha);       // outside the circle: masked away
        Assert.Equal(255, rendered.GetPixel(256, 256).Alpha); // center: kept
    }

    [Fact]
    public void The_rectangle_seed_keeps_the_full_frame_at_twice_its_roster_size()
    {
        var workspace = OpenWithAlice();
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        SeedSlot(workspace, rectangle);

        var choice = Assert.Single(workspace.GetIconChoices(rectangle), candidate => !candidate.IsBundled);
        using var rendered = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        Assert.Equal(256, rendered.Width);  // 128 roster dims × KindRenderScale
        Assert.Equal(128, rendered.Height);
        Assert.Equal(255, rendered.GetPixel(2, 2).Alpha);
        Assert.Equal(255, rendered.GetPixel(252, 124).Alpha);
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

        var ini = File.ReadAllText(Path.Combine(_directory, "Circle.ini"));
        Assert.Contains("[TextureOverride.Alice.Default.Circle]", ini, StringComparison.Ordinal);
    }

    [Fact]
    public void A_portrait_seed_is_stored_flipped_relative_to_the_upright_source()
    {
        var path = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.SolidPng(32, SKColors.Green));
        TestImages.WriteShapeDefaults(_directory);
        var portrait = Path.Combine(_directory, "editor", "sources", "alice.png");
        Directory.CreateDirectory(Path.GetDirectoryName(portrait)!);
        File.WriteAllBytes(portrait, TestImages.TopWhiteBottomBlackPng(64));
        var workspace = ModWorkspace.Open(_directory);
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        SeedSlot(workspace, rectangle);

        var choice = Assert.Single(workspace.GetIconChoices(rectangle), candidate => !candidate.IsBundled);
        using var rendered = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        Assert.Equal(SKColors.Black, rendered.GetPixel(128, 8));   // the upright top marker ends up in the bottom row
        Assert.Equal(SKColors.White, rendered.GetPixel(128, 120));
    }

    [Fact]
    public void The_seed_does_not_flip_the_already_flipped_menu_texture_again()
    {
        // A stored menu texture is in game orientation: vertically flipped relative to upright art.
        // The seed must render it without a second flip, so the stored top row stays the top row of
        // the result instead of ending up at the bottom.
        var path = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.FlipVertical(TestImages.TopWhiteBottomBlackPng(64)));
        TestImages.WriteShapeDefaults(_directory);
        var workspace = ModWorkspace.Open(_directory);
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        SeedSlot(workspace, rectangle);

        var choice = Assert.Single(workspace.GetIconChoices(rectangle), candidate => !candidate.IsBundled);
        using var rendered = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        Assert.Equal(SKColors.Black, rendered.GetPixel(128, 8));   // stored (game-orientation) top stays on top
        Assert.Equal(SKColors.White, rendered.GetPixel(128, 120)); // stored bottom stays at the bottom
    }

    [Fact]
    public void A_re_crop_of_a_seeded_variant_lands_on_the_same_orientation_as_the_seed()
    {
        // The orientation contract: stored variant PNGs are game-oriented and stored re-crop
        // sources are raw/upright, so a re-crop renders the upright source through the one flip
        // Crop.Render(gameOrientation: true) applies and must land on the seed's orientation -
        // never on a second, inverted one.
        var upright = TestImages.TopWhiteBottomBlackPng(64);
        var card = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(card)!);
        File.WriteAllBytes(card, TestImages.FlipVertical(upright));
        TestImages.WriteShapeDefaults(_directory);
        var workspace = ModWorkspace.Open(_directory);
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        // The first crop of an upload: the upright file, flipped once into a game-oriented texture.
        var uploadPath = Path.Combine(_directory, "upload.png");
        File.WriteAllBytes(uploadPath, upright);
        using var upload = Crop.Load(uploadPath);
        var cropped = Crop.Render(upload, null, 256, 128, Framing.Centered, gameOrientation: true);
        using var expected = SKBitmap.Decode(cropped);
        Assert.Equal(SKColors.Black, expected.GetPixel(128, 8));   // the upright file's bottom ends up on top
        Assert.Equal(SKColors.White, expected.GetPixel(128, 120));

        // The seed renders the game-oriented card without a second flip: the same rows as the crop.
        SeedSlot(workspace, rectangle);
        var choice = Assert.Single(workspace.GetIconChoices(rectangle), candidate => !candidate.IsBundled);
        using var seeded = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        Assert.Equal(expected.GetPixel(128, 8), seeded.GetPixel(128, 8));
        Assert.Equal(expected.GetPixel(128, 120), seeded.GetPixel(128, 120));

        // SaveCrop stores the upright file as the variant's source; RecropIcon re-renders it with
        // the save render's flip and must return to the same orientation.
        var storedSource = Path.Combine(_directory, "editor", "sources", "custom", "alice.default.rectangle", "seed.png");
        Directory.CreateDirectory(Path.GetDirectoryName(storedSource)!);
        File.WriteAllBytes(storedSource, upright);
        workspace.SaveArtwork(rectangle, File.ReadAllBytes(choice.ImagePath), null, n => $"Custom {n}", asNew: true,
            new CropUpload(upright, Framing.Centered, Partial: false));

        using var reloaded = Crop.Load(storedSource);
        var recropped = Crop.Render(reloaded, null, 256, 128, Framing.Centered, gameOrientation: true);

        using var rendered = SKBitmap.Decode(recropped);
        Assert.Equal(expected.GetPixel(128, 8), rendered.GetPixel(128, 8));
        Assert.Equal(expected.GetPixel(128, 120), rendered.GetPixel(128, 120));
    }

    [Fact]
    public void Adjusting_a_copy_of_a_bundled_default_lands_on_the_same_orientation_as_the_seed()
    {
        // The AdjustCopy-bundled-fallback pipeline: the bundled default is the one game-oriented
        // dialog source, so EditCrop normalizes it to upright at load, the preview shows it upright
        // (no flip), and the save render flips exactly once. The stored texture must match the
        // bundled file's own orientation (pixel-row probe), not an inverted one.
        var upright = TestImages.TopWhiteBottomBlackPng(64);
        var card = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(card)!);
        File.WriteAllBytes(card, TestImages.FlipVertical(upright));
        TestImages.WriteShapeDefaults(_directory);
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

    [Fact]
    public void Resetting_all_defaults_restores_every_slot_to_its_bundled_file()
    {
        var workspace = OpenWithAlice();
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        SeedSlot(workspace, circle);
        SeedSlot(workspace, rectangle);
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

        SeedSlot(workspace, circle);

        workspace.ActivateArtwork(circle, ModWorkspace.Bundled);

        Assert.Single(workspace.GetIconChoices(circle), choice => choice.IsBundled && choice.IsActive);
        Assert.Equal(DdsWriter.FromPng(File.ReadAllBytes(workspace.GetDefaultTexture(circle))), File.ReadAllBytes(CircleTexturePath()));
    }

    [Fact]
    public void The_seed_renders_from_the_full_portrait_when_one_exists()
    {
        // A blue portrait at editor/sources/alice.png must reach the seed: the card default stays
        // green, so the rendered colors prove which source was used.
        var path = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.SolidPng(32, SKColors.Green));
        TestImages.WriteShapeDefaults(_directory);
        var portrait = Path.Combine(_directory, "editor", "sources", "alice.png");
        Directory.CreateDirectory(Path.GetDirectoryName(portrait)!);
        File.WriteAllBytes(portrait, TestImages.SolidPng(64, SKColors.Blue));
        var workspace = ModWorkspace.Open(_directory);
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        SeedSlot(workspace, rectangle);

        var choice = Assert.Single(workspace.GetIconChoices(rectangle), candidate => !candidate.IsBundled);
        using var rendered = SKBitmap.Decode(File.ReadAllBytes(choice.ImagePath));
        Assert.Equal(SKColors.Blue, rendered.GetPixel(128, 64)); // the portrait's blue, not the card's green
    }

    private string CircleTexturePath() => Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds");

    private string RectangleTexturePath() => Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.rectangle.dds");
}
