using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;

namespace ZZMI.IconsEditor.Tests;

public sealed class KindPreviewsTests
{
    [Fact]
    public void The_preview_keeps_the_source_upright_like_the_main_crop_view()
    {
        using var source = SKBitmap.Decode(TestImages.TopWhiteBottomBlackPng(64));

        using var preview = SKBitmap.Decode(KindPreviews.RenderPreview(source, null, 64, 64, Framing.Centered, partial: false));

        Assert.Equal(SKColors.White, preview.GetPixel(32, 8));
        Assert.Equal(SKColors.Black, preview.GetPixel(32, 56));
    }
}
