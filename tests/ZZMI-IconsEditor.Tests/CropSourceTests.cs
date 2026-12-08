using System.Text.Json;
using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class CropSourceTests : IDisposable
{
    private static readonly Framing Framed = new(2.5, 0.25, -0.125);

    private readonly ModFixture _mod = new();
    private readonly ModWorkspace _workspace;
    private readonly Slot _slot;

    public CropSourceTests()
    {
        _workspace = _mod.Open();
        _slot = _mod.SlotOf(_workspace, ModFixture.AnbySlot);
    }

    public void Dispose() => _mod.Dispose();

    [Fact]
    public void Upload_keeps_the_original_bytes_and_the_framing()
    {
        var original = TestImages.TwoToneJpeg(40, 20, orientation: 1);

        var id = Upload(original, partial: true).Active;

        var choice = ActiveChoice();
        Assert.Equal(id, choice.Id);
        Assert.Equal(original, File.ReadAllBytes(choice.SourcePath!));
        Assert.EndsWith($"{id}.jpg", choice.SourcePath);
        Assert.Equal(new CropParams($"editor/sources/custom/female/anby/default/{id}.jpg", 2.5, 0.25, -0.125, true), choice.Crop);
    }

    [Fact]
    public void Crop_is_written_only_for_variants_that_have_one()
    {
        Upload(TestImages.SolidPng(8, SKColors.Red));
        _workspace.CreateArtwork(_slot, "Plain");

        var variants = JsonDocument.Parse(File.ReadAllText(CatalogPath())).RootElement.GetProperty("variants");

        Assert.True(variants[0].TryGetProperty("crop", out _));
        Assert.False(variants[1].TryGetProperty("crop", out _));
    }

    [Fact]
    public void Recrop_overwrites_the_same_variant_and_its_live_texture()
    {
        var original = TestImages.SolidPng(8, SKColors.Red);
        var id = Upload(original).Active;
        var recropped = TestImages.SolidPng(ModFixture.TextureSize, SKColors.Blue);

        var catalog = _workspace.RecropArtwork(_slot, id, recropped, new Framing(4, 0.5, 0.5), partial: true);

        var variant = Assert.Single(catalog.Variants);
        Assert.Equal((id, "Custom 1"), (variant.Id, variant.Name));
        Assert.Equal(id, catalog.Active);
        Assert.Equal(recropped, File.ReadAllBytes(_workspace.GetLiveTexture(_slot)));
        Assert.Equal(DdsWriter.FromPng(recropped), File.ReadAllBytes(_mod.PathOf("icons", "default", "female", "anby", "default", "default.dds")));
        Assert.Equal(original, File.ReadAllBytes(ActiveChoice().SourcePath!));
        Assert.Equal(new Framing(4, 0.5, 0.5), ActiveChoice().Crop!.ToFraming());
        Assert.True(ActiveChoice().Crop!.Partial);
    }

    [Fact]
    public void Recrop_of_an_inactive_variant_leaves_the_live_texture_alone()
    {
        var first = Upload(TestImages.SolidPng(8, SKColors.Red)).Active;
        var live = TestImages.SolidPng(ModFixture.TextureSize, SKColors.Green);
        _workspace.SaveArtwork(_slot, live, first, n => $"Other {n}", asNew: true);

        _workspace.RecropArtwork(_slot, first, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Blue), Framed, partial: false);

        Assert.Equal(live, File.ReadAllBytes(_workspace.GetLiveTexture(_slot)));
    }

    [Fact]
    public void Recrop_without_a_stored_source_is_refused()
    {
        var id = _workspace.CreateArtwork(_slot, "Plain").Active;
        var before = File.ReadAllBytes(_workspace.GetLiveTexture(_slot));

        var error = Assert.Throws<ModException>(() =>
            _workspace.RecropArtwork(_slot, id, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Blue), Framed, partial: false));

        Assert.Equal("cropSourceMissing", error.MessageKey);
        Assert.Equal(before, File.ReadAllBytes(_workspace.GetLiveTexture(_slot)));
    }

    [Fact]
    public void Deleting_the_variant_deletes_its_source_and_renaming_keeps_it()
    {
        var id = Upload(TestImages.SolidPng(8, SKColors.Red)).Active;
        var source = ActiveChoice().SourcePath!;

        _workspace.RenameArtwork(_slot, id, "Renamed");
        Assert.True(File.Exists(source));
        Assert.NotNull(ActiveChoice().Crop);

        _workspace.DeleteArtwork(_slot, id);
        Assert.False(File.Exists(source));
    }

    [Fact]
    public void Saving_over_a_variant_without_an_upload_drops_its_stale_source()
    {
        var id = Upload(TestImages.SolidPng(8, SKColors.Red)).Active;
        var source = ActiveChoice().SourcePath!;

        _workspace.SaveArtwork(_slot, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Green));

        Assert.False(File.Exists(source));
        Assert.Null(ActiveChoice().Crop);
        Assert.Equal(id, ActiveChoice().Id);
    }

    [Fact]
    public void Batch_upload_keeps_a_source_for_every_slot()
    {
        var original = TestImages.SolidPng(8, SKColors.Red);
        var slots = new[] { _slot, _mod.SlotOf(_workspace, ModFixture.AnbySecondSlot) };
        var textures = slots.ToDictionary(slot => slot, _ => TestImages.SolidPng(ModFixture.TextureSize, SKColors.Red));

        _workspace.SaveArtworkBatch(textures, "Batch", new CropUpload(original, Framed, Partial: false));

        foreach (var slot in slots)
            Assert.Equal(original, File.ReadAllBytes(_workspace.GetIconChoices(slot).Single(choice => choice.IsActive).SourcePath!));
    }

    [Fact]
    public void Old_catalog_without_crop_still_loads()
    {
        var id = _workspace.CreateArtwork(_slot, "Old").Active;
        File.WriteAllText(CatalogPath(), $$"""{"active":"{{id}}","variants":[{"id":"{{id}}","name":"Old","renamed":false}]}""");

        var choice = ActiveChoice();

        Assert.Equal("Old", choice.Name);
        Assert.Null(choice.Crop);
        Assert.Null(choice.SourcePath);
    }

    [Fact]
    public void A_recorded_source_outside_the_variants_own_folder_is_ignored()
    {
        var id = Upload(TestImages.SolidPng(8, SKColors.Red)).Active;
        File.WriteAllText(CatalogPath(), $$$"""{"active":"{{{id}}}","variants":[{"id":"{{{id}}}","name":"X","crop":{"source":"Menu.ini","zoom":1,"x":0,"y":0,"partial":false}}]}""");

        Assert.Null(ActiveChoice().SourcePath);
        _workspace.DeleteArtwork(_slot, id);
        Assert.True(File.Exists(_mod.PathOf("Menu.ini")));
    }

    [Fact]
    public void Failed_save_rolls_back_the_variant_and_its_source()
    {
        var blocked = _mod.PathOf("editor", "sources", "custom");
        Directory.CreateDirectory(Path.GetDirectoryName(blocked)!);
        File.WriteAllText(blocked, "not a folder");
        var live = File.ReadAllBytes(_workspace.GetLiveTexture(_slot));

        Assert.ThrowsAny<IOException>(() => Upload(TestImages.SolidPng(8, SKColors.Red)));

        Assert.Empty(_workspace.GetArtwork(_slot).Variants);
        Assert.Equal(live, File.ReadAllBytes(_workspace.GetLiveTexture(_slot)));
        Assert.False(File.Exists(_mod.PathOf("editor", ".transaction.json")));
    }

    [Fact]
    public void Preview_dims_the_image_outside_the_frame_and_shows_it_fully_inside()
    {
        using var source = new SKBitmap(100, 50);
        source.Erase(SKColors.Red);
        using var mask = new SKBitmap(10, 10);
        mask.Erase(SKColors.White);

        var png = CropPreview.Render(source, mask, (40, 40), (100, 60), new Framing(1, 0, 0), partial: false);

        using var preview = SKBitmap.Decode(png);
        Assert.Equal(255, preview.GetPixel(50, 30).Alpha);
        Assert.InRange(preview.GetPixel(15, 30).Alpha, 90, 115);
    }

    [Fact]
    public void A_full_image_seed_saved_as_new_is_re_croppable_like_an_upload()
    {
        // Mirrors LoadFullImage/AdjustCopy: the crop save path now always passes a CropUpload,
        // even for stored (non-upload) sources, so the new variant must own a re-croppable source.
        var original = TestImages.SolidPng(8, SKColors.Red);

        var id = _workspace.SaveArtwork(
            _slot, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Red), null,
            n => $"Custom {n}", asNew: true, new CropUpload(original, Framed, Partial: false)).Active;

        var choice = _workspace.GetIconChoices(_slot).Single(candidate => candidate.Id == id);
        Assert.NotNull(choice.SourcePath);
        Assert.NotNull(choice.Crop);

        // The stored original passes the ownership check and re-crops.
        var catalog = _workspace.RecropArtwork(_slot, id, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Blue), new Framing(3, 0.5, 0.5), partial: false);
        Assert.Equal(id, catalog.Active);
        Assert.Equal(new Framing(3, 0.5, 0.5), _workspace.GetIconChoices(_slot).Single(candidate => candidate.Id == id).Crop!.ToFraming());
    }

    [Fact]
    public void The_bundled_fallback_seed_is_the_slots_own_default_png()
    {
        // Mirrors AdjustCopy's fallback branch: the bundled default for the exact slot, not the
        // live card texture. Anby's slot ships one; it is the same file the bundled IconChoice shows.
        var defaults = _workspace.GetDefaultTexture(_slot);
        var bundledChoice = _workspace.GetIconChoices(_slot).Single(choice => choice.IsBundled);

        // _workspace.Root, not _mod.Root: the app folder canonicalizes /var to /private/var through
        // the temp-dir symlink, and the stored path is built from the canonicalized root.
        Assert.StartsWith(Path.Combine(_workspace.Root, "editor", "defaults"), defaults, StringComparison.Ordinal);
        Assert.True(File.Exists(defaults));
        Assert.Equal(defaults, bundledChoice.ImagePath);
    }

    private ArtworkCatalog Upload(byte[] original, bool partial = false) => _workspace.SaveArtwork(
        _slot, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Red), null, n => $"Custom {n}", asNew: true,
        new CropUpload(original, Framed, partial));

    private IconChoice ActiveChoice() => _workspace.GetIconChoices(_slot).Single(choice => choice.IsActive);

    private string CatalogPath() => _mod.PathOf("editor", "variants", "female", "anby", "default", "catalog.json");
}
