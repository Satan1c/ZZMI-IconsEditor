using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ZZMI.IconsEditor.Controls;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Thumbnails;

namespace ZZMI.IconsEditor.Views;

// A skin in the editor's left list: selecting it shows its icons, and its own switch is independent of the others.
internal sealed class SkinRow : Border
{
    private const int ThumbSize = 96;
    private const double ThumbBox = 46;

    protected override Type StyleKeyOverride => typeof(Border);

    private readonly IEditorHost host;
    private readonly ThumbnailImage portrait = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock name = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock warning = new() { Text = "⚠", Classes = { "error" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly PillSwitch pill;
    private SkinEntry? entry;

    internal SkinRow(IEditorHost host)
    {
        this.host = host;
        pill = new PillSwitch(host.SwitchLabels);
        Classes.Add("skin");
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(warning, host.L("migrationDetails"));
        Child = Layout();

        pill.Click += async (_, _) =>
        {
            if (entry is { } current)
                await host.SetSlot(current.Slot, PillSwitch.TurnsOn(pill.State));
        };
        Activation.Wire(this, Select);
    }

    internal void Bind(SkinEntry value, bool selected)
    {
        entry = value;
        name.Text = value.Name;
        warning.IsVisible = value.Broken;
        pill.State = value.Enabled ? SwitchState.On : SwitchState.Off;
        Classes.Set("selected", selected);
        Classes.Set("off", !value.Enabled);
        ToolTip.SetTip(this, value.Name);
        AutomationProperties.SetName(pill, host.Text.Format(value.Enabled ? "disableSlot" : "enableSlot"));
        portrait.Show(host.Thumbnails, value.ThumbPath, ThumbSize, value.Slot.Kind);
    }

    private Task Select() => entry is null ? Task.CompletedTask : host.SelectSlot(entry.Slot);

    private Grid Layout()
    {
        var thumb = new Border { Classes = { "thumb" }, Width = ThumbBox, Height = ThumbBox, Child = portrait };
        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 10 };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(warning, 2);
        Grid.SetColumn(pill, 3);
        layout.Children.Add(thumb);
        layout.Children.Add(name);
        layout.Children.Add(warning);
        layout.Children.Add(pill);
        return layout;
    }
}
