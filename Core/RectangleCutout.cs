using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

internal static class RectangleCutout
{
    internal static SKBitmap CreateMask()
    {
        const int width = 512;
        const int height = 256;
        var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var path = new SKPath();

        // The unselected Icons row opening, measured in upright 180 × 64 texture coordinates.
        path.MoveTo(32, 0);
        path.LineTo(174, 0);
        path.QuadTo(184, 0, 180, 9);
        path.LineTo(155, 58);
        path.QuadTo(152, 64, 145, 64);
        path.LineTo(6, 64);
        path.QuadTo(-4, 64, 1, 54);
        path.LineTo(24, 7);
        path.QuadTo(28, 0, 32, 0);
        path.Close();

        canvas.Clear(SKColors.Transparent);
        canvas.Scale(width / 180f, height / 64f);
        canvas.DrawPath(path, paint);
        return bitmap;
    }
}
