using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

// The slots of one OTHER kind a crop save can batch-write to, beyond the current kind.
internal sealed record CropKindGroup(IconKind Kind, IReadOnlyList<Slot> Slots);

// One checkbox + small live preview per other kind, below the crop dialog's apply-to-all checkbox.
// A checked kind renders the current framing through its own mask at its slot dimensions; previews
// render only while checked and coalesce like CropSession's main loop — after a burst of input only
// the latest framing is drawn. The kind masks are decoded once here and disposed by CompleteAsync,
// so the caller must keep the source bitmap alive until then (CropSession.CompleteAsync does).
internal sealed class KindPreviews
{
    private const int PreviewWidth = 88;

    private readonly SKBitmap source;
    private readonly Func<Framing> framing;
    private readonly Func<bool> partial;
    private readonly Action<Exception> onError;
    private readonly List<Row> rows = [];
    private readonly Dictionary<IconKind, SKBitmap?> masks = [];
    private Task renderLoop = Task.CompletedTask;
    private bool dirty;
    private bool closed;

    internal KindPreviews(
        SKBitmap source, IReadOnlyList<CropKindGroup> groups,
        Func<Framing> framing, Func<bool> partial, Func<string, string> label, Action<Exception> onError)
    {
        this.source = source;
        this.framing = framing;
        this.partial = partial;
        this.onError = onError;

        foreach (var group in groups)
        {
            masks[group.Kind] = IconMask.Load(group.Kind);

            var preview = new Image
            {
                Width = PreviewWidth,
                Height = (int)Math.Round((double)PreviewWidth * group.Slots[0].Height / group.Slots[0].Width),
                Stretch = Stretch.Uniform
            };
            var check = new CheckBox { Content = label(KindKey(group.Kind)) };
            check.IsCheckedChanged += (_, _) =>
            {
                if (check.IsChecked == true)
                    Draw();
                else
                    Clear(preview); // unchecking stops redrawing and clears the last frame
            };

            rows.Add(new Row(group, check, preview));
        }

        Surface = Ui.Vertical([.. rows.Select(row => Ui.Row(row.Check, row.Preview))]);
    }

    internal StackPanel Surface { get; }

    internal IReadOnlyList<CropKindGroup> CheckedGroups() =>
        [.. rows.Where(row => row.Check.IsChecked == true).Select(row => row.Group)];

    public void Draw()
    {
        dirty = true;
        if (renderLoop.IsCompleted && !closed)
            renderLoop = RenderLoop();
    }

    // Joins the render loop, then releases every bitmap this set owns (previews and kind masks).
    public async Task CompleteAsync()
    {
        closed = true;
        await renderLoop;
        foreach (var row in rows)
        {
            row.Bitmap?.Dispose();
            row.Bitmap = null;
        }

        foreach (var mask in masks.Values)
            mask?.Dispose();
    }

    private async Task RenderLoop()
    {
        try
        {
            while (dirty && !closed)
            {
                dirty = false;
                var (current, usePartial) = (framing(), partial());
                foreach (var row in rows.Where(row => row.Check.IsChecked == true))
                {
                    var slot = row.Group.Slots[0]; // the kind's representative slot dimensions
                    var mask = masks[row.Group.Kind];
                    var (width, height) = slot.RenderSize; // previews mirror the save render size
                    var png = await Task.Run(() => Crop.Render(
                        source, mask, width, height, current, gameOrientation: true, usePartial));
                    if (closed)
                        return;
                    Show(row, png);
                }
            }
        }
        catch (Exception ex)
        {
            onError(ex);
        }
    }

    private static void Show(Row row, byte[] png)
    {
        using var stream = new MemoryStream(png);
        var next = new Bitmap(stream);
        row.Preview.Source = next;
        row.Bitmap?.Dispose();
        row.Bitmap = next;
    }

    private static void Clear(Image preview)
    {
        preview.Source = null;
    }

    private static string KindKey(IconKind kind) => kind switch
    {
        IconKind.Circle => "kindCircle",
        IconKind.Rectangle => "kindRectangle",
        _ => "kindMenu"
    };

    private sealed class Row(CropKindGroup group, CheckBox check, Image preview)
    {
        internal CropKindGroup Group { get; } = group;
        internal CheckBox Check { get; } = check;
        internal Image Preview { get; } = preview;
        internal Bitmap? Bitmap { get; set; }
    }
}