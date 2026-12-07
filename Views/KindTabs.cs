using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

// The shape selector above the skin rows: one button per kind the character has slots for.
// The selected kind is disabled so the strip never offers a no-op; a single-kind character hides it.
internal sealed class KindTabs : StackPanel
{
    private const double TabSpacing = 8;

    private readonly IEditorHost host;

    internal KindTabs(IEditorHost host)
    {
        this.host = host;
        Orientation = Orientation.Horizontal;
        Spacing = TabSpacing;
        XYFocus.SetNavigationModes(this, XYFocusNavigationModes.Keyboard);
    }

    internal void Bind(IReadOnlyList<IconKind> kinds, IconKind selected, Action<IconKind> select)
    {
        Children.Clear();
        IsVisible = kinds.Count > 1;
        foreach (var kind in kinds)
        {
            var button = Ui.CommandButton(KindLabel(kind), () =>
            {
                select(kind);
                return Task.CompletedTask;
            });
            button.IsEnabled = kind != selected;
            Children.Add(button);
        }
    }

    private string KindLabel(IconKind kind) => kind switch
    {
        IconKind.Circle => host.L("kindCircle"),
        IconKind.Rectangle => host.L("kindRectangle"),
        _ => host.L("kindMenu")
    };
}
