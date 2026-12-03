using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace ZZMI.IconsEditor.Views;

// A focusable surface that acts on a left click released inside it or on Enter/Space.
// Controls nested in it (such as a switch) handle their own events first, so they never trigger it.
internal static class Activation
{
    internal static void Wire(Control target, Func<Task> action)
    {
        target.PointerReleased += async (_, e) =>
        {
            if (!e.Handled && e.InitialPressMouseButton == MouseButton.Left && new Rect(target.Bounds.Size).Contains(e.GetPosition(target)))
                await action();
        };
        target.KeyDown += async (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space))
                return;

            e.Handled = true;
            await action();
        };
    }
}
