using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

internal readonly record struct Framing(double Zoom, double X, double Y)
{
    public static Framing Centered => new(1, 0, 0);

    private const double MaxFrameSize = 420;
    private const double MarginCap = 24;
    private const double MarginShare = 0.08;
    internal const double MaxZoom = 8;

    public Framing Fit(int sourceWidth, int sourceHeight, int width, int height, bool partial)
    {
        var scale = BaseScale(sourceWidth, sourceHeight, width, height, partial) * Zoom;

        var imageX = sourceWidth * scale / width;
        var imageY = sourceHeight * scale / height;

        var limitX = partial ? PartialLimit(imageX, width, height) : Math.Max(0, (imageX - 1) / 2);
        var limitY = partial ? PartialLimit(imageY, height, width) : Math.Max(0, (imageY - 1) / 2);

        return this with { X = Math.Clamp(X, -limitX, limitX), Y = Math.Clamp(Y, -limitY, limitY) };
    }

    // Where the source lands in a width × height frame.
    public SKRect Place(int sourceWidth, int sourceHeight, int width, int height, bool partial)
    {
        var scale = BaseScale(sourceWidth, sourceHeight, width, height, partial) * Zoom;
        var w = (float)(sourceWidth * scale);
        var h = (float)(sourceHeight * scale);
        var left = (float)((0.5 + X) * width) - w / 2;
        var top = (float)((0.5 + Y) * height) - h / 2;
        return new SKRect(left, top, left + w, top + h);
    }

    // The original caps the outside margin in frame pixels (24 px or 8% of its on-screen frame, at most 420 px wide),
    // so the ratio limit is derived from that reference frame.
    private static double PartialLimit(double image, int side, int other)
    {
        var frame = MaxFrameSize * side / Math.Max(side, other);
        return Math.Max(0, (image + 1) / 2 + Math.Min(MarginCap, frame * MarginShare) / frame);
    }

    public static double BaseScale(int sourceWidth, int sourceHeight, int width, int height, bool partial = false)
    {
        var horizontal = (double)width / sourceWidth;
        var vertical = (double)height / sourceHeight;
        return partial ? Math.Min(horizontal, vertical) : Math.Max(horizontal, vertical);
    }

    public static Framing FromCrop(SKBitmap source, Slot slot, bool partial = false)
    {
        if (slot.DefaultSourceCrop is not { Length: 4 } crop || crop[2] <= crop[0] || crop[3] <= crop[1])
            return Centered;

        var (width, height) = slot.RenderSize;
        var scale = (double)width / (crop[2] - crop[0]);
        return new Framing(
            Math.Clamp(scale / BaseScale(source.Width, source.Height, width, height, partial), 1, MaxZoom),
            (source.Width / 2.0 - (crop[0] + crop[2]) / 2.0) * scale / width,
            (source.Height / 2.0 - (crop[1] + crop[3]) / 2.0) * scale / height);
    }
}

internal static class Crop
{
    internal const long MaxImportBytes = 40 * ByteUnits.Megabyte;
    private const long MillionPixels = 1_000_000;
    internal const long MaxPixels = 64 * MillionPixels;

    internal static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    // Thumbnails shrink the image by a large factor, which aliases without mipmaps.
    private static readonly SKSamplingOptions Downscale = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public static SKBitmap Load(string path, bool import = false)
    {
        using var stream = File.OpenRead(path);
        if (import)
            EnsureWithinImportLimit(stream.Length);

        using var codec = SKCodec.Create(stream);
        if (codec is null ||
            (import && codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Webp)))
            throw ModMessages.ImageUnreadable();

        EnsureWithinPixelLimit(codec.Info.Width, codec.Info.Height);

        var decoded = SKBitmap.Decode(codec) ?? throw ModMessages.ImageDecodeFailed();
        return ApplyOrigin(decoded, codec.EncodedOrigin);
    }

    // The upload cap also guards a later re-read of a stored source (crop save); the limit parameter lets tests
    // shrink the 40 MB production cap.
    internal static void EnsureWithinImportLimit(long length, long limitBytes = MaxImportBytes)
    {
        if (length > limitBytes)
            throw ModMessages.ImageTooLarge(limitBytes / ByteUnits.Megabyte);
    }

    internal static void EnsureWithinPixelLimit(int width, int height)
    {
        if ((long)width * height > MaxPixels)
            throw ModMessages.ImageTooManyPixels(MaxPixels / MillionPixels);
    }

    // The orientation contract: stored PNGs (editor/variants, editor/defaults) are game-oriented,
    // so they look upside-down to a person, while dialog sources must be upright:
    // pan operates in source space, so the preview needs no flip, and the save render flips exactly once.
    // A game-oriented source is therefore normalized to upright right after Load;
    // Upright (the thumbnail path) flips for display instead, leaving stored bytes untouched.
    internal static SKBitmap LoadUpright(string path, bool gameOriented, bool import = false)
    {
        var source = Load(path, import);
        return gameOriented ? Flipped(source) : source;
    }

    // Returns a new, vertically flipped copy and disposes the input (the same shape as ApplyOrigin),
    // so LoadUpright's caller disposes only its own result.
    internal static SKBitmap Flipped(SKBitmap source)
    {
        var flipped = new SKBitmap(source.Info);

        try
        {
            DrawFlipped(source, flipped);
            return flipped;
        }
        catch
        {
            flipped.Dispose();
            throw;
        }
        finally
        {
            source.Dispose();
        }
    }

    private static void DrawFlipped(SKBitmap source, SKBitmap target)
    {
        using var image = SKImage.FromBitmap(source);
        using var canvas = new SKCanvas(target);

        canvas.Translate(0, source.Height);
        canvas.Scale(1, -1);
        canvas.DrawImage(image, new SKRect(0, 0, source.Width, source.Height),
            new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));
    }

    // SKBitmap.Decode ignores EXIF orientation, so phone photos would otherwise import rotated.
    private static SKBitmap ApplyOrigin(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
            return source;

        var transposed = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or
            SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var info = source.Info.WithSize(transposed ? source.Height : source.Width, transposed ? source.Width : source.Height);
        var oriented = new SKBitmap(info);

        using (var canvas = new SKCanvas(oriented))
        {
            canvas.SetMatrix(OriginMatrix(origin, source.Width, source.Height));
            canvas.DrawBitmap(source, 0, 0);
        }

        source.Dispose();
        return oriented;
    }

    private static SKMatrix OriginMatrix(SKEncodedOrigin origin, int width, int height) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
        _ => SKMatrix.Identity
    };

    // Also the thumbnail loader: it never upscales and is safe to call from any thread.
    public static byte[] Upright(string path, int maxSize, bool gameOriented = true)
    {
        using var input = Load(path);
        var scale = Math.Min(1, (double)maxSize / Math.Max(input.Width, input.Height));
        using var output = new SKBitmap(Math.Max(1, (int)(input.Width * scale)), Math.Max(1, (int)(input.Height * scale)));
        using var canvas = new SKCanvas(output);
        using var image = SKImage.FromBitmap(input);

        if (gameOriented)
            canvas.Scale(1, -1, 0, output.Height / 2f);

        canvas.DrawImage(image, new SKRect(0, 0, output.Width, output.Height), Downscale);
        return Encode(output);
    }

    // The seed downscale is deliberate and large (a 1024 px menu card to a 128-256 px icon), so the source
    // is pre-scaled with the cubic sampler the legacy "High" filter quality maps to; Render's own draw then
    // works near 1:1 and its plain linear sampling no longer aliases.
    // Always a new bitmap that the caller owns, even when no scaling is needed.
    internal static SKBitmap PreScale(SKBitmap source, int width, int height)
    {
        var scale = Math.Min(1.0, Math.Min((double)width / source.Width, (double)height / source.Height));
        if (scale >= 1)
            return source.Copy() ?? throw ModMessages.ImageDecodeFailed();

        return source.Resize(new SKSizeI(
            Math.Max(1, (int)Math.Round(source.Width * scale)),
            Math.Max(1, (int)Math.Round(source.Height * scale))), new SKSamplingOptions(SKCubicResampler.Mitchell))
            ?? throw ModMessages.ImageDecodeFailed();
    }

    // A null mask keeps the full frame: no cut-out is applied.
    public static byte[] Render(
        SKBitmap source, SKBitmap? mask, int width, int height, Framing framing, bool gameOrientation, bool partial = false) =>
        Render(source, mask, width, height, framing.Place(source.Width, source.Height, width, height, partial), gameOrientation);

    internal static byte[] Render(
        SKBitmap source, SKBitmap? mask, int width, int height, SKRect placement, bool gameOrientation)
    {
        using var output = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(output);
        using var destinationIn = new SKPaint { BlendMode = SKBlendMode.DstIn };
        using var sourceImage = SKImage.FromBitmap(source);
        canvas.Clear(SKColors.Transparent);

        if (gameOrientation)
            canvas.Scale(1, -1, 0, height / 2f);

        canvas.DrawImage(sourceImage, placement, Sampling);
        if (mask is not null)
        {
            using var maskImage = SKImage.FromBitmap(mask);
            canvas.DrawImage(maskImage, new SKRect(0, 0, width, height), Sampling, destinationIn);
        }

        return Encode(output);
    }

    // Format by content, because an upload's file name can carry any extension.
    public static string SourceExtension(byte[] original)
    {
        using var stream = new SKMemoryStream(original);
        using var codec = SKCodec.Create(stream);
        return codec?.EncodedFormat switch
        {
            SKEncodedImageFormat.Png => ".png",
            SKEncodedImageFormat.Jpeg => ".jpg",
            SKEncodedImageFormat.Webp => ".webp",
            _ => throw ModMessages.ImageUnreadable()
        };
    }

    internal static byte[] Encode(SKBitmap image)
    {
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return PngChunks.Normalize(encoded.ToArray());
    }
}
