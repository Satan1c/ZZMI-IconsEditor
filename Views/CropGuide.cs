using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SkiaSharp;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

internal sealed class CropGuide : Control
{
    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<CropGuide, IBrush?>(nameof(Stroke));

    private readonly Geometry outline;

    static CropGuide() => AffectsRender<CropGuide>(StrokeProperty);

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    internal CropGuide(SKRect frame, Slot slot, SKBitmap? mask)
    {
        IsHitTestVisible = false;
        var bounds = new Rect(frame.Left, frame.Top, frame.Width, frame.Height);
        outline = slot.Kind switch
        {
            IconKind.Circle => new EllipseGeometry(bounds),
            IconKind.Rectangle => Trace(RectangleCutout.Points(frame, RectangleCutout.IsWide(slot))),
            _ => mask is null ? new RectangleGeometry(bounds) : TraceMenuMask(frame, mask)
        };
    }

    public override void Render(DrawingContext context)
    {
        if (Stroke is { } stroke)
            context.DrawGeometry(null, new Pen(stroke, 2), outline);
    }

    private static StreamGeometry Trace(IEnumerable<SKPoint> points)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        using var vertices = points.GetEnumerator();
        if (!vertices.MoveNext())
            return geometry;

        context.BeginFigure(new Point(vertices.Current.X, vertices.Current.Y), isFilled: false);
        while (vertices.MoveNext())
            context.LineTo(new Point(vertices.Current.X, vertices.Current.Y));

        context.EndFigure(isClosed: true);
        return geometry;
    }

    // The menu mask has rounded corners. Sample its alpha at the same resolution as the preview.
    private static StreamGeometry TraceMenuMask(SKRect frame, SKBitmap mask)
    {
        using var samples = new SKBitmap((int)frame.Width, (int)frame.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(samples);
        using var image = SKImage.FromBitmap(mask);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawImage(image, SKRect.Create(frame.Width, frame.Height), Crop.Sampling);

        var left = new List<SKPoint>();
        var right = new List<SKPoint>();
        var pixels = samples.GetPixelSpan();
        for (var y = 0; y < samples.Height; y++)
        {
            var row = pixels.Slice(y * samples.RowBytes, samples.Width * 4);
            var first = 0;
            var last = samples.Width - 1;
            while (first <= last && row[4 * first + 3] < 128)
                first++;

            if (first > last)
                continue;

            while (row[4 * last + 3] < 128)
                last--;

            left.Add(new SKPoint(frame.Left + first, frame.Top + y + 0.5f));
            right.Add(new SKPoint(frame.Left + last + 1, frame.Top + y + 0.5f));
        }

        right.Reverse();
        return Trace(left.Concat(right));
    }
}
