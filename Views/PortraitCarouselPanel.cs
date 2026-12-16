using Avalonia;
using Avalonia.Controls;

namespace ZZMI.IconsEditor.Views;

internal sealed class PortraitCarouselPanel(double cardWidth, double cardHeight, double spacing) : Panel
{
    // Horizontal displacement per pixel down along the card edge.
    internal const double EdgeLean = 0.28;
    internal static double EdgeAngle => Math.Atan(EdgeLean) * 180 / Math.PI;

    private double viewportHeight;
    private double offset;
    private int columns = 1;

    internal double LoopPeriod { get; private set; }

    internal void SetViewport(double height, double verticalOffset)
    {
        if (viewportHeight != height)
        {
            viewportHeight = height;
            InvalidateMeasure();
        }

        if (offset != verticalOffset)
        {
            offset = verticalOffset;
            InvalidateArrange();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : cardWidth;
        var usableWidth = Math.Max(cardWidth, width - EdgeLean * viewportHeight);
        columns = Math.Max(1, (int)((usableWidth + spacing) / (cardWidth + spacing)));

        foreach (var child in Children)
            child.Measure(new Size(cardWidth, cardHeight));

        var rows = (Children.Count + columns - 1) / columns;
        var period = rows * (cardHeight + spacing);
        // With a full card of clearance, no card can appear at both edges of the viewport.
        LoopPeriod = viewportHeight > 0 && period >= viewportHeight + cardHeight ? period : 0;
        return new Size(width, LoopPeriod > 0 ? 3 * LoopPeriod : Math.Max(0, period - spacing));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (var start = 0; start < Children.Count; start += columns)
        {
            var count = Math.Min(columns, Children.Count - start);
            var width = count * cardWidth + (count - 1) * spacing;
            var y = start / columns * (cardHeight + spacing);
            if (LoopPeriod > 0)
            {
                // Place the row in the first cycle where it is visible or still ahead of the viewport.
                var cycle = Math.Max(0, Math.Ceiling((offset - cardHeight - y) / LoopPeriod));
                y += cycle * LoopPeriod;
            }

            var visibleCenter = y - offset + cardHeight / 2;
            var x = (finalSize.Width - width) / 2 + EdgeLean * (visibleCenter - viewportHeight / 2);

            for (var column = 0; column < count; column++)
                Children[start + column].Arrange(new Rect(x + column * (cardWidth + spacing), y, cardWidth, cardHeight));
        }

        return finalSize;
    }
}
