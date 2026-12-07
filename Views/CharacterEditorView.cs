using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ZZMI.IconsEditor.Controls;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Thumbnails;

namespace ZZMI.IconsEditor.Views;

internal sealed class CharacterEditorView : Grid
{
    private const int PreviewSize = 640;
    private const double PreviewHeight = 340;
    private const double SkinColumnWidth = 320;

    private readonly IEditorHost host;
    private readonly TextBlock title = new() { Classes = { "heading", "page" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly PillSwitch characterPill;
    private readonly StackPanel skinList = new() { Spacing = 8 };
    private readonly KindTabs kinds;
    private readonly TextBlock cropHint = new() { Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };
    private readonly ThumbnailImage preview = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock previewCaption = new() { Classes = { "muted" } };
    private readonly IconStrip strip;
    private readonly Button restore;
    private readonly Button fullImage;
    private readonly Button editCrop;
    private readonly Button seedFromMenu;
    private readonly Button resetCharacter;
    private EditorData? data;

    internal CharacterEditorView(IEditorHost host)
    {
        this.host = host;
        strip = new IconStrip(host);
        kinds = new KindTabs(host);
        characterPill = new PillSwitch(host.SwitchLabels);
        // These handlers outlive the first Bind, so the data is guarded inside each lambda.
        restore = Ui.CommandButton(host.L("restoreBundled"), () =>
        {
            if (data is { } current) host.RestoreBundled(current.Selected);
            return Task.CompletedTask;
        });
        fullImage = Ui.CommandButton(host.L("loadFullImage"), () =>
        {
            if (data is { } current && current.FullImage is { } image) host.LoadFullImage(current.Agent, current.Selected, image);
            return Task.CompletedTask;
        });
        editCrop = Ui.CommandButton(host.L("editCrop"), () =>
        {
            if (data is not { } current)
                return Task.CompletedTask;
            if (current.Active is { IsBundled: true })
                host.AdjustCopy(current.Selected);
            else
                host.RecropIcon(current.Selected);
            return Task.CompletedTask;
        });
        ToolTip.SetShowOnDisabled(editCrop, true);
        // Hidden unless the shown kind is unconfigured and the character has library-card menu art.
        seedFromMenu = Ui.CommandButton(host.L("kindStarter"), () =>
        {
            if (data is { } current && current.MenuThumb is not null) host.SeedFromMenuArt(current.Agent, current.Selected);
            return Task.CompletedTask;
        });
        seedFromMenu.IsVisible = false;
        resetCharacter = Ui.CommandButton(host.L("resetCharacterDefaults"), () =>
        {
            if (data is { } current) host.ResetCharacter(current.Agent);
            return Task.CompletedTask;
        });
        characterPill.Click += async (_, _) =>
        {
            if (data is { } current)
                await host.SetCharacter(current.Agent, PillSwitch.TurnsOn(characterPill.State));
        };

        RowDefinitions = new RowDefinitions("Auto,*");
        RowSpacing = 14;
        Focusable = true;
        XYFocus.SetNavigationModes(skinList, XYFocusNavigationModes.Keyboard);
        Children.Add(Header());
        Children.Add(Body());
    }

    internal void Bind(EditorData value)
    {
        data = value;
        title.Text = value.Name;
        characterPill.State = value.State;
        Ui.NameCharacterSwitch(characterPill, host.Text, value.Name, value.State);
        kinds.Bind(value.Kinds, value.Kind, selected => host.SelectKind(value.Agent, selected));

        ShowSkins(value);
        preview.Show(host.Thumbnails, value.Active?.ImagePath, PreviewSize);
        previewCaption.Text = value.Selected is { } selected
            ? $"{selected.Width} × {selected.Height}{Ui.DetailSeparator}{selected.TextureFile}"
            : "";
        strip.Bind(value.Selected, value.Choices);
        // A kind slot has no bundled default, so there is nothing to restore it to.
        restore.IsEnabled = value.Active is { IsBundled: false } && !value.Unconfigured;
        fullImage.IsEnabled = value.FullImage is not null;
        ShowEditCrop(value);
        cropHint.Text = host.L(value.Unconfigured ? "kindUnconfigured" : HintKey(value.Kind));
        seedFromMenu.IsVisible = value.Unconfigured && value.MenuThumb is not null;
    }

    private static string HintKey(IconKind kind) => kind switch
    {
        IconKind.Circle => "kindCircleHint",
        IconKind.Rectangle => "kindRectangleHint",
        _ => "iconAvatarHint"
    };

    private void ShowEditCrop(EditorData value)
    {
        var active = value.Active;
        if (active is { IsBundled: true })
        {
            // The bundled default has no source of its own: the same button becomes "Adjust a
            // copy", enabled when there is something to seed from (the full portrait; the bundled
            // fallback needs neither, but a kind slot's bundled arm is unreachable when
            // unconfigured — Active is null there and the button stays disabled below).
            editCrop.Content = host.Text.Format("adjustCopy", ("slot", value.Selected.Name));
            editCrop.IsEnabled = true;
            ToolTip.SetTip(editCrop, null);
            return;
        }

        editCrop.Content = host.L("editCrop");
        var enabled = active?.SourcePath is not null;
        editCrop.IsEnabled = enabled;
        ToolTip.SetTip(editCrop, enabled ? null : host.L("editCropNoSourceTip"));
    }

    private Grid Header()
    {
        var back = Ui.CommandButton("← " + host.L("back"), host.ShowLibrary);
        var right = Ui.Row(characterPill, resetCharacter);
        right.VerticalAlignment = VerticalAlignment.Center;

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 16 };
        SetColumn(title, 1);
        SetColumn(right, 2);
        header.Children.Add(back);
        header.Children.Add(title);
        header.Children.Add(right);
        return header;
    }

    private Grid Body()
    {
        var scroll = new ScrollViewer { Content = skinList, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var heading = Ui.Heading(host.L("skinsHeading"));
        SetRow(heading, 1);
        SetRow(scroll, 2);
        var skins = Ui.Panel(new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*"),
            RowSpacing = 10,
            Children = { kinds, heading, scroll }
        });

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions($"{SkinColumnWidth},*"), ColumnSpacing = 16 };
        var main = Ui.Panel(new ScrollViewer { Content = Main(), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        SetColumn(main, 1);
        body.Children.Add(skins);
        body.Children.Add(main);
        SetRow(body, 1);
        return body;
    }

    private StackPanel Main()
    {
        var well = new Border { Classes = { "well", "thumb" }, Height = PreviewHeight, Padding = new Thickness(8), Child = preview };
        return Ui.Vertical(
            Ui.Heading(host.L("currentTexture")), well, previewCaption,
            Ui.Heading(host.L("iconsHeading")), strip,
            Ui.Row(restore, fullImage, editCrop),
            Ui.Row(cropHint, seedFromMenu));
    }

    private void ShowSkins(EditorData value)
    {
        skinList.Children.Clear();
        foreach (var skin in value.Skins)
        {
            var row = new SkinRow(host);
            row.Bind(skin, skin.Slot.Key == value.Selected.Key);
            skinList.Children.Add(row);
        }
    }
}
