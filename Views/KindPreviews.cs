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
// render only while checked and coalesce like CropSession's main loop: after a burst of input,
// only the latest framing is drawn. The kind masks are decoded once here and disposed by CompleteAsync,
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

        LoadMasks(groups);

        foreach (var group in groups)
        {
            var (width, height) = group.Slots[0].RenderSize;
            var preview = new Image
            {
                Width = PreviewWidth,
                Height = (int)Math.Round((double)PreviewWidth * height / width),
                Stretch = Stretch.Uniform
            };
            var check = new CheckBox { Content = label(group.Kind.LabelKey()) };
            var row = new Row(group, check, preview);
            check.IsCheckedChanged += (_, _) =>
            {
                if (check.IsChecked == true)
                    Draw();
                else
                    Clear(row);
            };

            rows.Add(row);
        }

        Surface = Ui.Vertical([.. rows.Select(row => Ui.Row(row.Check, row.Preview))]);
    }

    internal StackPanel Surface { get; }

    // A later failing decode must not leak the masks already loaded, since no instance is returned to dispose them.
    private void LoadMasks(IReadOnlyList<CropKindGroup> groups)
    {
        try
        {
            foreach (var group in groups)
                masks[group.Kind] = IconMask.Load(group.Slots[0]);
        }
        catch
        {
            DisposeMasks();
            throw;
        }
    }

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

        DisposeMasks();
    }

    private void DisposeMasks()
    {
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
                    var slot = row.Group.Slots[0];
                    var mask = masks[row.Group.Kind];
                    var (width, height) = slot.RenderSize; // previews mirror the save render size
                    var png = await Task.Run(() => RenderPreview(source, mask, width, height, current, usePartial));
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

    // Upright, like the main crop view: only files written to disk are flipped into game orientation.
    internal static byte[] RenderPreview(
        SKBitmap source, SKBitmap? mask, int width, int height, Framing framing, bool partial) =>
        Crop.Render(source, mask, width, height, framing, gameOrientation: false, partial);

    private static void Show(Row row, byte[] png)
    {
        using var stream = new MemoryStream(png);
        var next = new Bitmap(stream);
        row.Preview.Source = next;
        row.Bitmap?.Dispose();
        row.Bitmap = next;
    }

    // Releases the frame with the image: the bitmap would otherwise stay held until the dialog closes.
    private static void Clear(Row row)
    {
        row.Preview.Source = null;
        row.Bitmap?.Dispose();
        row.Bitmap = null;
    }

    private sealed class Row(CropKindGroup group, CheckBox check, Image preview)
    {
        internal CropKindGroup Group { get; } = group;
        internal CheckBox Check { get; } = check;
        internal Image Preview { get; } = preview;
        internal Bitmap? Bitmap { get; set; }
    }
}
