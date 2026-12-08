using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;

namespace ZZMI.IconsEditor.Tests;

public sealed class CrossKindRenderTests
{
    private const int MenuSize = 128;
    private const int RectangleWidth = 128;
    private const int RectangleHeight = 64;

    [Fact]
    public void A_rectangle_rendered_from_the_full_source_keeps_every_pixel()
    {
        using var full = SKBitmap.Decode(TestImages.SolidPng(200, 100, SKColors.Orange));

        using var rectangle = SKBitmap.Decode(
            Crop.Render(full, null, RectangleWidth, RectangleHeight, Framing.Centered, gameOrientation: false));

        Assert.All(Pixels(rectangle), pixel => Assert.Equal(byte.MaxValue, pixel.Alpha));
    }

    [Fact]
    public void A_rectangle_rendered_from_a_menu_cut_out_inherits_its_transparent_corners()
    {
        using var full = SKBitmap.Decode(TestImages.SolidPng(200, 100, SKColors.Orange));
        using var mask = IconMask.Load(IconKind.Menu);
        using var menu = SKBitmap.Decode(Crop.Render(full, mask, MenuSize, MenuSize, Framing.Centered, gameOrientation: false));

        using var rectangle = SKBitmap.Decode(
            Crop.Render(menu, null, RectangleWidth, RectangleHeight, Framing.Centered, gameOrientation: false));

        Assert.Contains(Pixels(rectangle), pixel => pixel.Alpha < byte.MaxValue);
    }

    [Fact]
    public void A_masked_bundled_source_offers_no_other_kind_to_the_batch()
    {
        IReadOnlyList<CropKindGroup> others = [new(IconKind.Rectangle, [])];

        Assert.Empty(EditorWindow.BatchKinds(others, maskedSource: true));
        Assert.Same(others, EditorWindow.BatchKinds(others, maskedSource: false));
    }

    private static IEnumerable<SKColor> Pixels(SKBitmap bitmap) =>
        Enumerable.Range(0, bitmap.Height).SelectMany(y => Enumerable.Range(0, bitmap.Width).Select(x => bitmap.GetPixel(x, y)));
}
