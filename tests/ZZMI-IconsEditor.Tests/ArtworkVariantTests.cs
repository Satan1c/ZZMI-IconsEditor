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

    private string VariantPath(string id) =>
        _mod.PathOf("editor", "variants", ModFixture.AnbySlot, $"{id}.png");
}
