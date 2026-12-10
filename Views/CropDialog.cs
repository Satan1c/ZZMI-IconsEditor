using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ZZMI.IconsEditor.Core;
using static ZZMI.IconsEditor.Views.Ui;

namespace ZZMI.IconsEditor.Views;

// The crop dialog's content and its pointer and keyboard handling; the session owns the preview and the framing.
internal static class CropDialog
{
    internal const double Width = 664;

    private const double WheelZoomBase = 1.13;
    private const double KeyZoomStep = 1.1;
    private const double PanStep = 5;
    private const double LargePanStep = 20;

    // The close callback lets the dialog dismiss itself without naming the composition root's window type.
    internal static void Fill(
        Window dialog, CropSession session, string caption, Slot current,
        IReadOnlyList<CropKindGroup> otherKinds, Func<string, string> label, Action<bool> close)
    {
        dialog.KeyDown += (_, e) => e.Handled |= session.TryHandleKey(e);

        var reset = CommandButton(label("resetImage"), () =>
        {
            session.Reset();
            return Task.CompletedTask;
        });
        var save = CommandButton(label("saveCrop"), () => { close(true); return Task.CompletedTask; }, primary: true);
        save.IsDefault = true;
        var cancel = CommandButton(label("cancel"), () => { close(false); return Task.CompletedTask; });
        cancel.IsCancel = true;

        var (width, height) = current.RenderSize;
        var children = new List<Control>
        {
            Caption($"{caption}{DetailSeparator}{width} × {height}"),
            BuildFrame(session), Row(Caption(label("cropZoom")), session.Zoom, reset),
            Row(
                CommandButton(label("copyFraming"), () => { session.Copy(); return Task.CompletedTask; }),
                CommandButton(label("pasteFraming"), () => { session.Paste(); return Task.CompletedTask; })),
            session.Note, session.Partial, session.ApplyToAll
        };
        if (otherKinds.Count > 0)
            children.Add(Vertical(Caption(label("cropOtherKinds")), session.BuildPreviews(otherKinds, label).Surface));
        children.Add(Row(save, cancel));

        dialog.Content = Panel(Vertical([.. children]));
    }

    private static Border BuildFrame(CropSession session)
    {
        var frame = new Border
        {
            Classes = { "well" },
            Child = session.Surface,
            HorizontalAlignment = HorizontalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            ClipToBounds = true,
            Focusable = true
        };
        frame.PointerWheelChanged += (_, e) =>
        {
            session.ZoomBy(Math.Pow(WheelZoomBase, e.Delta.Y));
            e.Handled = true;
        };
        frame.DoubleTapped += (_, e) => session.CenterOn(e.GetPosition(session.Surface));
        WireDrag(frame, session.Pan, session.ZoomBy);
        return frame;
    }

    private static void WireDrag(Border frame, Action<Vector> move, Action<double> zoomBy)
    {
        Point? last = null;
        frame.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed)
                return;

            frame.Focus();
            last = e.GetPosition(frame);
            e.Pointer.Capture(frame);
        };
        frame.PointerMoved += (_, e) =>
        {
            if (last is not { } previous)
                return;

            var current = e.GetPosition(frame);
            last = current;
            move(current - previous);
        };
        frame.PointerReleased += (_, e) => e.Pointer.Capture(null);
        frame.PointerCaptureLost += (_, _) => last = null;
        frame.KeyDown += (_, e) =>
        {
            var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? LargePanStep : PanStep;
            var delta = e.Key switch
            {
                Key.Left => new Vector(-step, 0),
                Key.Right => new Vector(step, 0),
                Key.Up => new Vector(0, -step),
                Key.Down => new Vector(0, step),
                _ => default
            };
            if (delta != default)
                move(delta);
            else if (e.Key is Key.Add or Key.OemPlus)
                zoomBy(KeyZoomStep);
            else if (e.Key is Key.Subtract or Key.OemMinus)
                zoomBy(1 / KeyZoomStep);
            else
                return;

            e.Handled = true;
        };
    }
}
