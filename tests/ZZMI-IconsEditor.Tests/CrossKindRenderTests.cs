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

    [Theory]
    [InlineData(128)]
    [InlineData(164)]
    [InlineData(180)]
    public void The_rectangle_crop_slants_left_toward_the_bottom_in_the_upright_view(int rosterWidth)
    {
        var slot = new Slot("rectangle", "12345678", "alice", "default", rosterWidth, 64) { Kind = IconKind.Rectangle };
        var (width, height) = slot.RenderSize;
        using var mask = IconMask.Load(slot);
        using var source = new SKBitmap(width, height);
        source.Erase(new SKColor(0, 0, 255, 128));

        using var preview = SKBitmap.Decode(CropPreview.Render(
            source, mask, (width, height), (width, height), Framing.Centered, partial: false));
        using var saved = SKBitmap.Decode(Crop.Render(source, mask, width, height, Framing.Centered, gameOrientation: true));

        const int left = 25;
        const int right = 224;
        Assert.Equal(51, preview.GetPixel(left, 4).Alpha);
        Assert.Equal(128, preview.GetPixel(left, height - 5).Alpha);
        Assert.Equal(128, preview.GetPixel(right, 4).Alpha);
        Assert.Equal(51, preview.GetPixel(right, height - 5).Alpha);
        Assert.Equal(128, saved.GetPixel(left, 4).Alpha);
        Assert.Equal(0, saved.GetPixel(left, height - 5).Alpha);
        Assert.Equal(0, saved.GetPixel(right, 4).Alpha);
        Assert.Equal(128, saved.GetPixel(right, height - 5).Alpha);

        // The frame dump shows the middle of each slanted edge and the rounded lower-left corner.
        Assert.Equal(51, preview.GetPixel(10, 64).Alpha);
        Assert.Equal(128, preview.GetPixel(20, 64).Alpha);
        Assert.Equal(128, preview.GetPixel(232, 64).Alpha);
        Assert.Equal(51, preview.GetPixel(243, 64).Alpha);
        Assert.Equal(128, preview.GetPixel(3, 115).Alpha);
        Assert.InRange(preview.GetPixel(3, 127).Alpha, 51, 64);
        Assert.Equal(128, saved.GetPixel(3, 12).Alpha);
        Assert.InRange(saved.GetPixel(3, 0).Alpha, 0, 24);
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
