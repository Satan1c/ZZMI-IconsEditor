using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

// A framing together with the "allow partial overlap" state it only makes sense under:
// zoom 1 is cover-fit without it and contain-fit with it.
internal readonly record struct CropStart(Framing Framing, bool Partial)
{
    // Pixels at or below this alpha are treated as empty margin.
    internal const byte VisibleAlpha = 8;
    private const double Tolerance = 1e-9;

    public static CropStart Centered => new(Framing.Centered, false);

    internal static CropStart FromPortrait(SKBitmap source, Slot slot)
    {
        var (width, height) = slot.RenderSize;
        var partial = slot.DefaultSourceCrop is [var left, var top, var right, var bottom] &&
            (left < 0 || top < 0 || right > source.Width || bottom > source.Height);
        var framing = Framing.FromCrop(source, slot, partial).Fit(source.Width, source.Height, width, height, partial);
        return new CropStart(framing, partial);
    }

    // Fits the visible content inside a width × height frame, centred on it.
    // Cover-fit framing is kept when it can show that; otherwise partial overlap is switched on,
    // because the cover-fit limits would clamp a zoom below 1 or an offset that uncovers the frame.
    public static CropStart ContentFit(SKBitmap source, int width, int height)
    {
        if (VisibleBounds(source) is not { } bounds)
            return Centered;

        var scale = Math.Min(width / bounds.Width, height / bounds.Height);
        var x = (source.Width / 2.0 - bounds.MidX) * scale / width;
        var y = (source.Height / 2.0 - bounds.MidY) * scale / height;

        var cover = new Framing(scale / Framing.BaseScale(source.Width, source.Height, width, height), x, y);
        if (SurvivesFit(cover, source, width, height))
            return new CropStart(cover with { Zoom = Math.Max(1, cover.Zoom) }, false);

        var zoom = scale / Framing.BaseScale(source.Width, source.Height, width, height, partial: true);
        return new CropStart(new Framing(zoom, x, y), true);
    }

    private static bool SurvivesFit(Framing framing, SKBitmap source, int width, int height)
    {
        var fitted = framing.Fit(source.Width, source.Height, width, height, partial: false);
        return framing.Zoom >= 1 - Tolerance
            && Math.Abs(fitted.X - framing.X) < Tolerance
            && Math.Abs(fitted.Y - framing.Y) < Tolerance;
    }

    // The box around pixels above VisibleAlpha, or null when the image has none.
    // A format without a per-pixel alpha channel counts as fully visible.
    private static SKRect? VisibleBounds(SKBitmap source)
    {
        if (source.Info.ColorType is not (SKColorType.Rgba8888 or SKColorType.Bgra8888) || source.AlphaType == SKAlphaType.Opaque)
            return SKRect.Create(source.Width, source.Height);

        var pixels = source.GetPixelSpan();
        var (left, top, right, bottom) = (source.Width, source.Height, -1, -1);

        for (var row = 0; row < source.Height; row++)
        {
            var line = pixels.Slice(row * source.RowBytes, source.Width * source.BytesPerPixel);
            for (var column = 0; column < source.Width; column++)
            {
                if (line[column * source.BytesPerPixel + 3] <= VisibleAlpha)
                    continue;

                left = Math.Min(left, column);
                right = Math.Max(right, column);
                top = Math.Min(top, row);
                bottom = row;
            }
        }

        return right < 0 ? null : new SKRect(left, top, right + 1, bottom + 1);
    }
}
