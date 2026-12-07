using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

public sealed class ModExceptionTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-exception-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_core_failure_formats_through_its_key_with_the_english_fallback_as_message()
    {
        var path = Path.Combine(_directory, "broken.png");
        File.WriteAllText(path, "not an image");

        var error = Assert.Throws<ModException>(() => Crop.Load(path));

        Assert.Equal("imageUnreadable", error.MessageKey);
        Assert.Equal(error.Message, new Localizer(_directory).Localize(error));
    }

    [Fact]
    public void Values_are_substituted_into_the_localized_message()
    {
        using var mod = new ModFixture();
        var workspace = mod.Open();
        var slot = mod.SlotOf(workspace, ModFixture.AnbySlot);

        var error = Assert.Throws<ModException>(() =>
            workspace.SaveArtwork(slot, TestImages.SolidPng(ModFixture.TextureSize / 2, SKColors.Red)));

        Assert.Equal("textureSize", error.MessageKey);
        Assert.Equal(ModFixture.TextureSize, error.Values.Single(value => value.Name == "width").Value);
        Assert.Equal(ModFixture.TextureSize, error.Values.Single(value => value.Name == "height").Value);

        var text = new Localizer(_directory).Localize(error);
        Assert.Contains($"{ModFixture.TextureSize} × {ModFixture.TextureSize}", text, StringComparison.Ordinal);
    }
}
