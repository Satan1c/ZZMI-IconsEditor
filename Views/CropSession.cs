using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

// Preview renders run off the UI thread and coalesce: only the latest framing is drawn after a burst of input.
internal sealed class CropSession
{
    private const double CropSliderWidth = 190;
    private const int PreviewWidth = 370;

    // The canvas extends past the frame so the dimmed overflow of a wide or zoomed image stays visible.
    private const int CanvasMarginX = 110;
    private const int CanvasMarginY = 36;
    private const int OutlineThickness = 2;

    private readonly SKBitmap source;
    private readonly SKBitmap? mask;
    private readonly CropStart reset;
    private readonly Func<string, string> label;
    private readonly Action<Exception> onError;
    private readonly int previewHeight;
    private readonly (int Width, int Height) canvasSize;
    private Bitmap? bitmap;
    private Task renderLoop = Task.CompletedTask;
    private KindPreviews? previews;
    private bool dirty;
    private bool closed;

    public CropSession(
        SKBitmap source, SKBitmap? mask, Slot slot, CropStart initial, CropStart reset, TextBlock note,
        Func<string, string> label, Action<Exception> onError)
    {
        this.source = source;
        this.mask = mask;
        this.reset = reset;
        this.label = label;
        this.onError = onError;
        Slot = slot;
        Framing = initial.Framing;
        Note = note;
        previewHeight = (int)Math.Round((double)PreviewWidth * slot.Height / slot.Width);

        canvasSize = (PreviewWidth + 2 * CanvasMarginX, previewHeight + 2 * CanvasMarginY);

        Preview = new Image { Width = canvasSize.Width, Height = canvasSize.Height, Stretch = Stretch.Fill };
        Surface = new Grid { Children = { Preview, FrameOutline() } };
        Zoom = new Slider { Minimum = 1, Maximum = Framing.MaxZoom, Value = initial.Framing.Zoom, Width = CropSliderWidth };
        AutomationProperties.SetName(Zoom, label("cropZoom"));
        Partial = new CheckBox { Content = label("allowPartialCrop"), IsChecked = initial.Partial };
        ApplyToAll = new CheckBox { Content = label("applyAllSkins") };

        Zoom.ValueChanged += (_, e) =>
        {
            Framing = Framing with { Zoom = e.NewValue };
            Draw();
        };
        Partial.Click += (_, _) => Draw();
    }

    public Slot Slot { get; }
    public Framing Framing { get; private set; }
    public Image Preview { get; }
    public Grid Surface { get; }
    public Slider Zoom { get; }
    public CheckBox Partial { get; }
    public CheckBox ApplyToAll { get; }
    public TextBlock Note { get; }
    public bool CanApplyToAll { set => ApplyToAll.IsEnabled = value; }

    // The crop source, for the host's cross-kind renders on save; disposed by the dialog's using scope.
    internal SKBitmap Source => source;

    internal KindPreviews? Previews => previews;

    public bool AllowPartial => Partial.IsChecked == true;

    public void Draw()
    {
        Framing = Framing.Fit(source.Width, source.Height, Slot.Width, Slot.Height, AllowPartial);
        dirty = true;
        if (renderLoop.IsCompleted && !closed)
            renderLoop = RenderLoop();
        previews?.Draw();
    }

    public void ZoomBy(double factor) => Zoom.Value = Math.Clamp(Zoom.Value * factor, Zoom.Minimum, Zoom.Maximum);

    public void Pan(Vector delta)
    {
        Framing = Framing with { X = Framing.X + delta.X / PreviewWidth, Y = Framing.Y + delta.Y / previewHeight };
        Draw();
    }

    // The position is in canvas coordinates; the frame is centred on the canvas, so that centre is the reference.
    public void CenterOn(Point position)
    {
        Framing = Recentered(Framing, position, canvasSize, (PreviewWidth, previewHeight));
        Draw();
    }

    internal static Framing Recentered(
        Framing framing, Point position, (int Width, int Height) canvas, (int Width, int Height) frame)
    {
        var offset = position - new Point(canvas.Width / 2.0, canvas.Height / 2.0);
        return framing with { X = framing.X - offset.X / frame.Width, Y = framing.Y - offset.Y / frame.Height };
    }

    public void Reset()
    {
        Partial.IsChecked = reset.Partial;
        Framing = reset.Framing;
        Zoom.Value = reset.Framing.Zoom;
        Draw();
    }

    public void Copy()
    {
        CropClipboard.Copy(new CropSettings(source.Width, source.Height, Framing, AllowPartial));
        Note.Text = label("framingCopied");
    }

    public void Paste()
    {
        if (!CropClipboard.TryPaste(source.Width, source.Height, out var pasted))
        {
            Note.Text = label(CropClipboard.IsEmpty ? "framingPasteEmpty" : "framingSourceMismatch");
            return;
        }

        Partial.IsChecked = pasted.AllowPartial;
        Framing = pasted.Framing;
        Zoom.Value = Math.Clamp(Framing.Zoom, Zoom.Minimum, Zoom.Maximum);
        Draw();
        Note.Text = label("framingPasted");
    }

    public bool TryHandleKey(KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            return false;

        switch (e.Key)
        {
            case Key.C:
                Copy();
                return true;
            case Key.V:
                Paste();
                return true;
            default:
                return false;
        }
    }

    public Task<Dictionary<Slot, byte[]>> RenderAsync(IReadOnlyList<Slot> targets)
    {
        var (framing, partial) = (Framing, AllowPartial);
        return Task.Run(() => targets.ToDictionary(item => item,
            item =>
            {
                // Each target renders at its own render size (Slot.RenderSize):
                // menu targets at the game reference size, kind targets at twice it.
                var (width, height) = item.RenderSize;
                return Crop.Render(
                    source, mask, width, height, framing, gameOrientation: item.Kind.IsStoredFlipped(), partial);
            }));
    }

    // Built once, when the crop dialog lays out its per-kind section (the dialog's Fill is the only caller).
    internal KindPreviews BuildPreviews(IReadOnlyList<CropKindGroup> groups, Func<string, string> label)
    {
        previews ??= new KindPreviews(source, groups, () => Framing, () => AllowPartial, label, onError);
        return previews;
    }

    // Renders one extra-kind target through the given kind's mask, for the cross-kind batch on save,
    // at the target's render size (Slot.RenderSize).
    internal Task<byte[]> RenderKindAsync(Slot slot, SKBitmap? mask)
    {
        var (framing, partial) = (Framing, AllowPartial);
        var (width, height) = slot.RenderSize;
        return Task.Run(() => Crop.Render(
            source, mask, width, height, framing, gameOrientation: slot.Kind.IsStoredFlipped(), partial));
    }

    // The source and mask bitmaps are disposed by the caller, so any in-flight render must finish first.
    public async Task CompleteAsync()
    {
        closed = true;
        await renderLoop;
        if (previews is { } kindPreviews)
            await kindPreviews.CompleteAsync();
        bitmap?.Dispose();
        bitmap = null;
    }

    private async Task RenderLoop()
    {
        try
        {
            while (dirty && !closed)
            {
                dirty = false;
                var (framing, partial) = (Framing, AllowPartial);
                // Kind slots render their save output at 2x (Slot.RenderSize); the preview frame
                // only needs that ratio, so the rounded display size keeps the pixels near 1:1.
                var (width, height) = RenderFrame();
                // No flip here: the session source is upright (game-oriented sources are normalized at load),
                // so the preview shows it as stored and pan stays in source space.
                var png = await Task.Run(() => CropPreview.Render(source, mask, (width, height), canvasSize, framing, partial));
                if (!closed)
                    Show(png);
            }
        }
        catch (Exception ex)
        {
            onError(ex);
        }
    }

    // The rounded display frame of the slot's render size, at the preview's fixed width.
    private (int Width, int Height) RenderFrame()
    {
        var (renderWidth, renderHeight) = Slot.RenderSize;
        var height = (int)Math.Round((double)renderHeight * PreviewWidth / renderWidth);
        return (PreviewWidth, Math.Max(1, height));
    }

    // It sits just outside the frame so its stroke never covers the cropped pixels.
    private Border FrameOutline() => new()
    {
        Classes = { "cropFrame" },
        Width = PreviewWidth + 2 * OutlineThickness,
        Height = previewHeight + 2 * OutlineThickness,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        IsHitTestVisible = false
    };

    private void Show(byte[] png)
    {
        using var stream = new MemoryStream(png);
        var next = new Bitmap(stream);
        Preview.Source = next;
        bitmap?.Dispose();
        bitmap = next;
    }
}
