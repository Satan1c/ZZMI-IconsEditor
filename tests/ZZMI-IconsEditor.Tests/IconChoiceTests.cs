using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class IconChoiceTests : IDisposable
{
    private readonly ModFixture _mod = new();
    private readonly ModWorkspace _workspace;
    private readonly Slot _slot;

    public IconChoiceTests()
    {
        _workspace = _mod.Open();
        _slot = _mod.SlotOf(_workspace, ModFixture.AnbySlot);
    }

    public void Dispose() => _mod.Dispose();

    [Fact]
    public void A_slot_without_variants_offers_only_the_active_bundled_default()
    {
        var choice = Assert.Single(_workspace.GetIconChoices(_slot));

        Assert.Equal((ModWorkspace.Bundled, null, true, true), (choice.Id, choice.Name, choice.IsBundled, choice.IsActive));
        Assert.Equal(_workspace.GetDefaultTexture(_slot), choice.ImagePath);
    }

    [Fact]
    public void Variants_follow_the_bundled_default_in_catalog_order_and_the_active_one_is_marked()
    {
        var first = _workspace.CreateArtwork(_slot, "A").Active;
        var second = _workspace.CreateArtwork(_slot, "B").Active;

        var choices = _workspace.GetIconChoices(_slot);

        Assert.Equal([ModWorkspace.Bundled, first, second], choices.Select(choice => choice.Id));
        Assert.Equal([false, false, true], choices.Select(choice => choice.IsActive));
        Assert.All(choices, choice => Assert.True(File.Exists(choice.ImagePath)));
        Assert.EndsWith($"{second}.png", choices[2].ImagePath, StringComparison.Ordinal);
    }

    [Fact]
    public void Activating_the_bundled_default_through_the_same_call_marks_it_active()
    {
        _workspace.CreateArtwork(_slot, "A");

        _workspace.ActivateArtwork(_slot, ModWorkspace.Bundled);

        Assert.Equal([true, false], _workspace.GetIconChoices(_slot).Select(choice => choice.IsActive));
    }

    [Fact]
    public void A_caller_supplied_name_is_used_for_the_first_free_custom_number()
    {
        var png = TestImages.SolidPng(ModFixture.TextureSize, SkiaSharp.SKColors.Red);

        var catalog = _workspace.SaveArtwork(_slot, png, null, number => $"Eigene {number}");

        Assert.Equal("Eigene 1", Assert.Single(catalog.Variants).Name);
    }
}
