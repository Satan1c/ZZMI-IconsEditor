using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ZZMI.IconsEditor.Controls;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Thumbnails;

namespace ZZMI.IconsEditor.Views;

// The card opens the editor; the switch beside it is a sibling, so its clicks never reach the card.
internal sealed class CharacterCard : Border
{
    private const int ThumbSize = 256;

    protected override Type StyleKeyOverride => typeof(Border);

    private readonly IEditorHost host;
    private readonly ThumbnailImage portrait = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock name = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock skins = new() { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly PillSwitch pill;
    private readonly Grid layout;
    private CharacterEntry? entry;
    private bool slanted;

    internal CharacterCard(IEditorHost host)
    {
        this.host = host;
        pill = new PillSwitch(host.SwitchLabels);
        Classes.Add("card");
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        Child = layout = Layout();

        pill.Click += async (_, _) =>
        {
            if (entry is { } current)
                await host.SetCharacter(current.Agent, PillSwitch.TurnsOn(pill.State));
        };
        Activation.Wire(this, Open);
    }

    internal void Bind(CharacterEntry value, bool slanted)
    {
        entry = value;
        name.Text = value.Name;
        skins.Text = value.SkinCount == 1
            ? host.Text.Format("skinCountOne", ("count", value.SkinCount))
            : host.Text.Format("skinCount", ("count", value.SkinCount));
        pill.State = value.State;
        Classes.Set("off", value.State == SwitchState.Off);
        ToolTip.SetTip(this, value.Name);

        Ui.NameCharacterSwitch(pill, host.Text, value.Name, value.State);
        if (this.slanted != slanted)
        {
            this.slanted = slanted;
            UpdateCardShape();
        }

        portrait.Show(host.Thumbnails, value.ThumbPath, ThumbSize, value.GameOriented);
    }

    private Task Open() => entry is null ? Task.CompletedTask : host.OpenCharacter(entry.Agent);

    private Grid Layout()
    {
        var thumb = new Border { Classes = { "thumb" }, Child = portrait };
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        footer.Children.Add(skins);
        Grid.SetColumn(pill, 1);
        footer.Children.Add(pill);

        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto,Auto"), RowSpacing = 8 };
        // Long names (Japanese, say) shrink to fit rather than trim; the tooltip carries the full text.
        var nameFit = new Viewbox { Child = name, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
        Grid.SetRow(nameFit, 1);
        Grid.SetRow(footer, 2);
        layout.Children.Add(thumb);
        layout.Children.Add(nameFit);
        layout.Children.Add(footer);
        return layout;
    }

    private void UpdateCardShape()
    {
        var angle = PortraitCarouselPanel.EdgeAngle;
        RenderTransform = slanted ? new SkewTransform { AngleX = angle } : null;

        // Keep the artwork, label and switch upright inside the slanted card.
        var upright = slanted ? new SkewTransform { AngleX = -angle } : null;
        portrait.RenderTransform = upright;
        foreach (var control in layout.Children.Skip(1))
            control.RenderTransform = upright;
    }
}
