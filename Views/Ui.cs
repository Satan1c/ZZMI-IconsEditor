using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ZZMI.IconsEditor.Controls;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Views;

// Small layout helpers shared by the window, its dialogs and the screens.
internal static class Ui
{
    // The one caption detail separator for view captions
    // (wider than EditorWindow's StatusSeparator " · ", which joins status-bar text):
    // a caption re-brand must never miss half the sites.
    internal const string DetailSeparator = "  ·  ";

    internal static Button CommandButton(string label, Func<Task> handler, bool primary = false)
    {
        var button = new Button { Content = label };
        if (primary)
            button.Classes.Add("action");

        button.Click += async (_, _) => await handler();
        return button;
    }

    internal static StackPanel Row(params Control[] controls)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var control in controls)
            panel.Children.Add(control);
        return panel;
    }

    internal static StackPanel Vertical(params Control[] controls)
    {
        var panel = new StackPanel { Spacing = 10 };
        foreach (var control in controls)
            panel.Children.Add(control);
        return panel;
    }

    internal static Border Panel(Control content) => new() { Classes = { "panel" }, Child = content };

    // Translations can outgrow the panel: titles shrink to fit rather than wrap, which would split a long word.
    // The size comes from the heading styles: the default, or the extra class ("page", "brand").
    internal static Viewbox Heading(string value, string? sizeClass = null)
    {
        var text = new TextBlock { Classes = { "heading" }, Text = value };
        if (sizeClass is not null)
            text.Classes.Add(sizeClass);

        return new Viewbox
        {
            Child = text,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
    }

    internal static void NameCharacterSwitch(PillSwitch pill, Localizer text, string name, SwitchState state) =>
        AutomationProperties.SetName(
            pill, text.Format(state == SwitchState.Off ? "enableCharacter" : "disableCharacter", ("name", name)));

    internal static TextBlock Caption(string value) =>
        new() { Classes = { "muted" }, Text = value, TextWrapping = TextWrapping.Wrap };
}
