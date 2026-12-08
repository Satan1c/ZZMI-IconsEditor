using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Thumbnails;

namespace ZZMI.IconsEditor.Views;

internal sealed class IconTile : StackPanel
{
    private const int ThumbSize = 160;
    internal const double TileSize = 88;

    private readonly Border frame = new() { Classes = { "tile" }, Width = TileSize, Height = TileSize, Focusable = true };

    internal IconTile(IEditorHost host, Slot slot, IconChoice choice)
    {
        Width = TileSize;
        Spacing = 4;

        var label = host.IconLabel(choice);
        var portrait = new ThumbnailImage { Stretch = Stretch.Uniform };
        portrait.Show(host.Thumbnails, choice.ImagePath, ThumbSize, slot.Kind);

        var content = new Grid { Children = { portrait } };
        if (!choice.IsBundled)
            content.Children.Add(Actions(host, slot, choice, label));

        frame.Child = content;
        frame.Classes.Set("active", choice.IsActive);
        frame.Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(frame, label);
        Activation.Wire(frame, () => host.ActivateIcon(slot, choice));

        Children.Add(frame);
        Children.Add(new TextBlock
        {
            Text = label,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Classes = { "caption", choice.IsActive ? "active" : "muted" }
        });
    }

    private StackPanel Actions(IEditorHost host, Slot slot, IconChoice choice, string label)
    {
        var rename = ActionButton("✎", host.Text.Format("renameArtworkLabel", ("name", label)), () => host.RenameIcon(slot, choice));
        var delete = ActionButton("✕", host.Text.Format("deleteArtworkLabel", ("name", label)), () => host.DeleteIcon(slot, choice));
        delete.Classes.Add("danger");

        var menu = new ContextMenu();
        menu.Items.Add(MenuAction(host.L("renameArtwork"), () => host.RenameIcon(slot, choice)));
        menu.Items.Add(MenuAction(host.L("deleteArtwork"), () => host.DeleteIcon(slot, choice)));
        frame.ContextMenu = menu;

        return new StackPanel
        {
            Classes = { "tileActions" },
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(0, 3, 3, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { rename, delete }
        };
    }

    private static Button ActionButton(string glyph, string tip, Func<Task> action)
    {
        var button = new Button { Classes = { "tileAction" }, Content = glyph };
        ToolTip.SetTip(button, tip);
        AutomationProperties.SetName(button, tip);
        button.Click += async (_, e) =>
        {
            e.Handled = true;
            await action();
        };
        return button;
    }

    private static MenuItem MenuAction(string label, Func<Task> action)
    {
        var entry = new MenuItem { Header = label };
        entry.Click += async (_, _) => await action();
        return entry;
    }
}
