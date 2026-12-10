using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class CropMaskTests
{
    [Fact]
    public void The_circle_mask_makes_the_render_transparent_outside_the_circle()
    {
        using var source = new SKBitmap(64, 64);
        source.Erase(SKColors.Red);
        using var mask = new SKBitmap(64, 64);
        using (var canvas = new SKCanvas(mask))
        using (var paint = new SKPaint { Color = SKColors.White })
            canvas.DrawCircle(32, 32, 30, paint);

        using var rendered = SKBitmap.Decode(Crop.Render(source, mask, 64, 64, Framing.Centered, gameOrientation: true));

        Assert.Equal(255, rendered.GetPixel(32, 32).Alpha);   // inside the circle
        Assert.Equal(0, rendered.GetPixel(1, 1).Alpha);       // outside the circle
    }

    [Fact]
    public void A_null_mask_keeps_the_full_frame()
    {
        using var source = new SKBitmap(64, 64);
        source.Erase(SKColors.Red);

        using var rendered = SKBitmap.Decode(Crop.Render(source, null, 64, 64, Framing.Centered, gameOrientation: true));

        Assert.Equal(255, rendered.GetPixel(1, 1).Alpha);
        Assert.Equal(255, rendered.GetPixel(62, 62).Alpha);
    }

    [Fact]
    public void A_rectangle_preview_matches_the_saved_frame_and_dims_the_overflow()
    {
        using var source = new SKBitmap(80, 20);
        source.Erase(new SKColor(0, 0, 255, 128));

        using var preview = SKBitmap.Decode(CropPreview.Render(source, null, (40, 20), (80, 40), Framing.Centered, partial: false));
        using var saved = SKBitmap.Decode(Crop.Render(source, null, 40, 20, Framing.Centered, gameOrientation: true));

        Assert.Equal(saved.GetPixel(20, 9), preview.GetPixel(40, 20));
        Assert.Equal(51, preview.GetPixel(10, 20).Alpha);
    }

    [Fact]
    public void The_preview_with_a_null_mask_draws_the_full_frame_at_full_strength()
    {
        using var source = new SKBitmap(40, 20);
        source.Erase(SKColors.Blue);

        using var preview = SKBitmap.Decode(CropPreview.Render(source, null, (40, 20), (60, 40), Framing.Centered, partial: false));

        // Inside the frame: source at full strength over transparent canvas.
        Assert.Equal(255, preview.GetPixel(30, 20).Alpha);
    }
}
