using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

internal static class CropPreview
{
    private const byte DimmedAlpha = 102;

    // The whole source is drawn dimmed on a canvas larger than the frame,
    // then the part inside the frame again at full strength.
    // The icon mask only cuts the full-strength part, so the area the game would drop stays dimmed too.
    // A null mask draws the entire frame at the source's original opacity.
    // The session source is always upright (game-oriented stored PNGs are normalized at load),
    // so the preview draws it unflipped: pan operates in source space, and only the save render flips once.
    public static byte[] Render(
        SKBitmap source, SKBitmap? mask, (int Width, int Height) frame, (int Width, int Height) canvasSize,
        Framing framing, bool partial)
    {
        using var output = new SKBitmap(canvasSize.Width, canvasSize.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(output);
        using var dimmed = new SKPaint { Color = new SKColor(255, 255, 255, DimmedAlpha) };
        using var destinationIn = new SKPaint { BlendMode = SKBlendMode.DstIn };
        using var sourceImage = SKImage.FromBitmap(source);
        canvas.Clear(SKColors.Transparent);

        var frameRect = SKRect.Create(
            (canvasSize.Width - frame.Width) / 2f, (canvasSize.Height - frame.Height) / 2f, frame.Width, frame.Height);
        var placed = framing.Place(source.Width, source.Height, frame.Width, frame.Height, partial);
        placed.Offset(frameRect.Left, frameRect.Top);

        if (mask is null)
        {
            canvas.Save();
            canvas.ClipRect(frameRect, SKClipOperation.Difference);
            canvas.DrawImage(sourceImage, placed, Crop.Sampling, dimmed);
            canvas.Restore();

            canvas.ClipRect(frameRect);
            canvas.DrawImage(sourceImage, placed, Crop.Sampling);
            return Crop.Encode(output);
        }

        canvas.DrawImage(sourceImage, placed, Crop.Sampling, dimmed);
        canvas.ClipRect(frameRect);
        using var maskImage = SKImage.FromBitmap(mask);
        using var destinationOut = new SKPaint { BlendMode = SKBlendMode.DstOut };
        canvas.DrawImage(maskImage, frameRect, Crop.Sampling, destinationOut);

        canvas.SaveLayer(frameRect, null);
        canvas.DrawImage(sourceImage, placed, Crop.Sampling);
        canvas.DrawImage(maskImage, frameRect, Crop.Sampling, destinationIn);
        canvas.Restore();

        return Crop.Encode(output);
    }
}
