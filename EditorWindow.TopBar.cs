using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;
using ZZMI.IconsEditor.Views;
using static ZZMI.IconsEditor.Views.Ui;

namespace ZZMI.IconsEditor;

// The top bar: header, command buttons and the language and theme pickers.
internal sealed partial class EditorWindow
{
    private readonly List<Control> needsMod = [];
    private Button migration = new();
    private Button ddsFormatButton = new();
    private CheckBox profileAvatars = new();
    private CheckBox diagonalCarousel = new();

    private StackPanel BuildTopBar()
    {
        var header = new DockPanel { LastChildFill = true };
        var settings = Row(MakeLanguage(), MakeTheme());
        settings.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(settings, Dock.Right);
        header.Children.Add(settings);
        header.Children.Add(Heading(L("headerTitle"), "brand"));

        return Vertical(header, BuildCommands());
    }

    private WrapPanel BuildCommands()
    {
        needsMod.Clear();
        migration = NeedsMod(CommandButton(L("migrationDetails"), ShowMigrationIssues));
        ddsFormatButton = NeedsMod(CommandButton("", ToggleDdsFormat));
        profileAvatars = new CheckBox { Content = L("showProfileAvatars") };
        profileAvatars.Click += async (_, _) => await SetProfileAvatars(profileAvatars.IsChecked == true);
        needsMod.Add(profileAvatars);
        diagonalCarousel = new CheckBox { Content = L("diagonalCarousel") };
        diagonalCarousel.Click += async (_, _) => await SetDiagonalCarousel(diagonalCarousel.IsChecked == true);
        needsMod.Add(diagonalCarousel);

        var commands = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        commands.Children.Add(NeedsMod(CommandButton(L("importZip"), ImportZip)));
        commands.Children.Add(CommandButton(L("reloadSlots"), Reload));
        commands.Children.Add(CommandButton(L("installLanguage"), InstallLanguage));
        commands.Children.Add(NeedsMod(CommandButton(L("resetAllDefaults"), () => Restore(RequireWorkspace().Slots, all: true))));
        commands.Children.Add(ddsFormatButton);
        commands.Children.Add(profileAvatars);
        commands.Children.Add(diagonalCarousel);
        commands.Children.Add(migration);
        return commands;
    }

    private Button NeedsMod(Button button)
    {
        needsMod.Add(button);
        return button;
    }

    private void UpdateTopBar()
    {
        foreach (var button in needsMod)
            button.IsEnabled = workspace is not null;

        migration.IsVisible = workspace?.MigrationIssues.Count > 0;
        profileAvatars.IsVisible = hasProfileAvatars;
        profileAvatars.IsChecked = showProfileAvatars;
        diagonalCarousel.IsVisible = !hasProfileAvatars || !showProfileAvatars;
        diagonalCarousel.IsChecked = diagonalCarouselEnabled;

        var format = text.Format("ddsFormat", ("format", ddsFormat == DdsFormat.Bc1 ? "BC1" : "BC3"));
        ddsFormatButton.Content = format;
        AutomationProperties.SetName(ddsFormatButton, format);
        ToolTip.SetTip(ddsFormatButton, L("ddsFormatHelp"));
    }

    private ComboBox MakeLanguage()
    {
        var box = new ComboBox { ItemsSource = text.Languages, SelectedItem = text.Current, MinWidth = 112 };
        box.SelectionChanged += async (_, _) =>
        {
            if (box.SelectedItem is LanguagePack pack && pack.Id != text.Current.Id)
                await Run(async () =>
                {
                    await Task.Run(() => text.Select(pack.Id));
                    Build();
                });
        };
        AutomationProperties.SetName(box, L("language"));
        return box;
    }

    private ComboBox MakeTheme()
    {
        var box = new ComboBox
        {
            ItemsSource = new[] { L("themeStreet"), L("themePlain") },
            SelectedIndex = Array.IndexOf(ThemeIds, theme.Id)
        };
        box.SelectionChanged += async (_, _) =>
        {
            var id = ThemeIds[Math.Max(box.SelectedIndex, 0)];
            if (id != theme.Id)
                await Run(() =>
                {
                    theme.Select(id, persist: true);
                    return Task.CompletedTask;
                });
        };
        AutomationProperties.SetName(box, L("theme"));
        return box;
    }
}
