using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

// The bundled icon, the custom ones, then a tile that adds a new custom icon.
internal sealed class IconStrip : WrapPanel
{
    private const double TileGap = 12;
    private const double AddGlyphSize = 34;

    private readonly IEditorHost host;

    internal IconStrip(IEditorHost host)
    {
        this.host = host;
        ItemSpacing = TileGap;
        LineSpacing = TileGap;
        XYFocus.SetNavigationModes(this, XYFocusNavigationModes.Keyboard);
    }

    internal void Bind(Slot slot, IReadOnlyList<IconChoice> choices)
    {
        Children.Clear();
        foreach (var choice in choices)
            Children.Add(new IconTile(host, slot, choice));

        Children.Add(AddTile(slot));
    }

    private StackPanel AddTile(Slot slot)
    {
        var frame = new Border
        {
            Classes = { "tile", "add" },
            Width = IconTile.TileSize,
            Height = IconTile.TileSize,
            Focusable = true,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock
            {
                Text = "+",
                FontSize = AddGlyphSize,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        ToolTip.SetTip(frame, host.L("importImage"));
        AutomationProperties.SetName(frame, host.L("importImage"));
        Activation.Wire(frame, () => host.AddIcon(slot));

        return new StackPanel { Width = IconTile.TileSize, Children = { frame } };
    }
}
