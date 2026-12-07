using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class ArtworkVariantTests : IDisposable
{
    private readonly ModFixture _mod = new();
    private readonly ModWorkspace _workspace;
    private readonly Slot _slot;

    public ArtworkVariantTests()
    {
        _workspace = _mod.Open();
        _slot = _mod.SlotOf(_workspace, ModFixture.AnbySlot);
    }

    public void Dispose() => _mod.Dispose();

    [Fact]
    public void Created_variant_has_its_png_on_disk_with_the_active_artwork()
    {
        var catalog = _workspace.CreateArtwork(_slot, "A");

        var variant = Assert.Single(catalog.Variants);
        Assert.Equal(variant.Id, catalog.Active);
        Assert.Equal(File.ReadAllBytes(_workspace.GetDefaultTexture(_slot)), File.ReadAllBytes(VariantPath(variant.Id)));
    }

    [Fact]
    public void Variants_can_be_created_activated_renamed_deleted_and_reset()
    {
        var edited = TestImages.SolidPng(ModFixture.TextureSize, SKColors.Yellow);
        var a = _workspace.CreateArtwork(_slot, "A").Active;
        _workspace.SaveArtwork(_slot, edited);

        var b = _workspace.CreateArtwork(_slot, "B").Active;
        Assert.Equal(edited, File.ReadAllBytes(VariantPath(b)));

        _workspace.ActivateArtwork(_slot, a);
        _workspace.ActivateArtwork(_slot, b);
        Assert.Equal(edited, File.ReadAllBytes(_workspace.GetLiveTexture(_slot)));

        var renamed = _workspace.RenameArtwork(_slot, b, "Renamed");
        Assert.Contains(renamed.Variants, variant => variant.Id == b && variant.Name == "Renamed");

        var deleted = _workspace.DeleteArtwork(_slot, b);
        Assert.Equal(ModWorkspace.Bundled, deleted.Active);
        Assert.False(File.Exists(VariantPath(b)));
        Assert.Equal(File.ReadAllBytes(_workspace.GetDefaultTexture(_slot)), File.ReadAllBytes(_workspace.GetLiveTexture(_slot)));

        _workspace.ActivateArtwork(_slot, a);
        var reset = _workspace.ResetArtwork([_slot]);
        Assert.Equal(1, reset.Restored);
        Assert.Empty(reset.Failures);
        Assert.Equal(ModWorkspace.Bundled, _workspace.GetArtwork(_slot).Active);
    }

    [Fact]
    public void Every_catalog_entry_has_a_png_after_repeated_creation()
    {
        _workspace.CreateArtwork(_slot, "A");
        _workspace.CreateArtwork(_slot, "B");
        var catalog = _workspace.CreateArtwork(_slot, "C");

        Assert.Equal(3, catalog.Variants.Count);
        Assert.All(catalog.Variants, variant => Assert.True(File.Exists(VariantPath(variant.Id))));
    }

    [Fact]
    public void Saving_over_the_bundled_artwork_creates_a_numbered_variant()
    {
        var catalog = _workspace.SaveArtwork(_slot, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Green));

        Assert.Equal("Custom 1", Assert.Single(catalog.Variants).Name);
    }

    [Fact]
    public void Saving_as_new_keeps_the_active_custom_variant_and_adds_another()
    {
        var first = _workspace.SaveArtwork(_slot, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Green)).Active;
        var green = File.ReadAllBytes(VariantPath(first));

        var catalog = _workspace.SaveArtwork(
            _slot, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Red), first, number => $"Own {number}", asNew: true);

        Assert.Equal(["Custom 1", "Own 1"], catalog.Variants.Select(variant => variant.Name));
        Assert.NotEqual(first, catalog.Active);
        Assert.Equal(green, File.ReadAllBytes(VariantPath(first)));
    }

    [Fact]
    public void Artwork_of_the_wrong_size_is_rejected_without_changing_the_mod()
    {
        var before = File.ReadAllBytes(_workspace.GetLiveTexture(_slot));

        Assert.Throws<ModException>(() => _workspace.SaveArtwork(_slot, TestImages.SolidPng(32, SKColors.Green)));

        Assert.Equal(before, File.ReadAllBytes(_workspace.GetLiveTexture(_slot)));
    }

    [Fact]
    public void Stale_expected_variant_is_refused()
    {
        _workspace.CreateArtwork(_slot, "A");

        Assert.Throws<ModException>(() => _workspace.CreateArtwork(_slot, "B", ModWorkspace.Bundled));
    }

    [Fact]
    public void Catalog_is_written_as_compact_json()
    {
        _workspace.CreateArtwork(_slot, "A");

        var catalog = File.ReadAllText(_mod.PathOf("editor", "variants", ModFixture.AnbySlot, "catalog.json"));
        Assert.DoesNotContain('\n', catalog);
    }

    [Fact]
    public void An_oversized_stored_variant_png_fails_with_the_keyed_cap_error()
    {
        var catalog = _workspace.CreateArtwork(_slot, "A");
        var variant = VariantPath(catalog.Active);
        var dds = _mod.PathOf("icons", $"{ModFixture.AnbySlot}.dds");
        var before = File.ReadAllBytes(dds);

        // The artwork cap is the 40 MB production constant and ReadArtwork is private with no shrink seam,
        // so the honest over-cap fixture is transient: 40 MB + 1 byte, deleted with the fixture on dispose.
        File.WriteAllBytes(variant, new byte[Crop.MaxImportBytes + 1]);

        var error = Assert.Throws<ModException>(() => _workspace.ActivateArtwork(_slot, catalog.Active));

        Assert.Equal("fileTooLarge", error.MessageKey);

        // The exception carries the canonical (symlink-resolved) root, which is what the gate read against.
        Assert.Equal(
            ("path", Path.Combine(_workspace.Root, "editor", "variants", ModFixture.AnbySlot, $"{catalog.Active}.png")),
            error.Values[0]);

        // The gate fires inside ReadArtwork before any change is journaled, so the game-visible DDS is untouched.
        Assert.Equal(before, File.ReadAllBytes(dds));
    }

    [Fact]
    public void A_default_texture_over_the_cap_fails_before_validation()
    {
        // ResetArtwork collects per-slot failures instead of throwing (IssueFilter), so the gate shows in Failures.
        File.WriteAllBytes(_workspace.GetDefaultTexture(_slot), new byte[Crop.MaxImportBytes + 1]);

        var result = _workspace.ResetArtwork([_slot]);

        Assert.Equal(0, result.Restored);
        var failure = Assert.Single(result.Failures);

        // The over-cap key proves DefaultBytes gated before ValidateTexture, which would report textureSize.
        Assert.Equal("fileTooLarge", failure.Error.MessageKey);
    }

    [Fact]
    public void An_oversized_parked_artwork_fails_with_the_keyed_cap_error()
    {
        // A slot without a catalog imports legacy edits through ReadOptional; the parked PNG is one of its reads.
        var parked = _mod.PathOf("editor", "edited", $"{ModFixture.AnbySlot}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(parked)!);
        File.WriteAllBytes(parked, new byte[Crop.MaxImportBytes + 1]);

        var error = Assert.Throws<ModException>(() => _workspace.GetArtwork(_slot));

        Assert.Equal("fileTooLarge", error.MessageKey);
    }

    [Fact]
    public void An_oversized_catalog_fails_with_the_keyed_cap_error()
    {
        _workspace.CreateArtwork(_slot, "A");
        var catalog = _mod.PathOf("editor", "variants", ModFixture.AnbySlot, "catalog.json");
        File.WriteAllBytes(catalog, new byte[BoundedRead.MaxDataFileBytes + 1]);

        var error = Assert.Throws<ModException>(() => _workspace.GetArtwork(_slot));

        Assert.Equal("fileTooLarge", error.MessageKey);
    }

    private string VariantPath(string id) =>
        _mod.PathOf("editor", "variants", ModFixture.AnbySlot, $"{id}.png");
}
