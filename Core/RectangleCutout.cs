using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

internal static class RectangleCutout
{
    internal static bool IsWide(Slot slot) => slot.Width > 2L * slot.Height;

    // Keep the bundled padding, with the slant oriented as it appears in the highlighted game frame.
    internal static SKPoint[] Points(SKRect frame, bool wide)
    {
        var (referenceWidth, topLeft, topRight, bottomRight, bottomLeft) = wide
            ? (164, 31, 150, 132, 14)
            : (128, 26, 119, 101, 9);
        var scale = frame.Width / referenceWidth;

        return
        [
            new(frame.Left + topLeft * scale, frame.Top),
            new(frame.Left + topRight * scale, frame.Top),
            new(frame.Left + bottomRight * scale, frame.Bottom),
            new(frame.Left + bottomLeft * scale, frame.Bottom)
        ];
    }

    internal static SKBitmap CreateMask(bool wide)
    {
        const int width = 512;
        const int height = 256;
        var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var path = new SKPath();
        path.AddPoly(Points(SKRect.Create(width, height), wide), close: true);

        canvas.Clear(SKColors.Transparent);
        canvas.DrawPath(path, paint);
        return bitmap;
    }
}
