using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ZZMI.IconsEditor.Controls;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;
using ZZMI.IconsEditor.Thumbnails;
using ZZMI.IconsEditor.Views;

namespace ZZMI.IconsEditor;

// The window shell: shared state and the layout hosting the screens.
internal sealed partial class EditorWindow : Window, IEditorHost
{
    // The one status-bar separator: joins sticky failures, issue details and agent·slot labels.
    private const string StatusSeparator = " · ";

    private static readonly string[] ThemeIds = [Appearance.StreetId, Appearance.PlainId];

    private readonly Localizer text = new(AppPaths.DataRoot);
    private readonly Appearance theme = new(AppPaths.DataRoot);
    private readonly ThumbnailCache thumbnails = new();
    private readonly CropClipboard cropClipboard = new();
    private ModWorkspace? workspace;
    private ModSwitches? switches;
    private Agent? agent;
    private Slot? slot;
    private IconKind kind = IconKind.Menu;
    private EditorData? editorData;
    private LibraryView? library;
    private CharacterEditorView? editor;
    private Control topBar = new();
    private TextBlock status = new();
    private bool busy;
    private bool showProfileAvatars;
    private bool hasProfileAvatars;
    private bool diagonalCarouselEnabled = true;
    private bool statusIsError;
    private string message = "";

    public EditorWindow()
    {
        Classes.Add("editor-shell");
        Width = 1190;
        Height = 820;
        MinWidth = 820;
        MinHeight = 610;
        Build();

        KeyDown += async (_, e) =>
        {
            if (agent is not null && !busy && e.Key is Key.Escape or Key.Back && e.Source is not TextBox)
            {
                e.Handled = true;
                await ShowLibrary();
            }
        };
        Opened += async (_, _) =>
        {
            var failure = await Reload();
            ReportStartupIssues(failure);
        };
    }

    public ThumbnailCache Thumbnails => thumbnails;
    public Localizer Text => text;
    public PillLabels SwitchLabels => new(L("switchOn"), L("switchOff"), L("switchPartial"));

    public string L(string key) => text[key];

    private string L(string key, string fallback)
    {
        var value = text[key];
        return value == key ? fallback : value;
    }

    public string AgentName(Agent item) => L($"character.{item.Id}", PortraitLabels.FromId(item.Id));

    private string SlotName(Slot item) => PortraitLabels.SkinNames(item.SkinId, key => [L(key)]).First();

    private IEnumerable<Slot> SlotsFor(Agent item) => RequireWorkspace().Slots.Where(candidate => candidate.AgentId == item.Id);

    private IEnumerable<Slot> SlotsFor(Agent item, IconKind kind) =>
        RequireWorkspace().Slots.Where(candidate => candidate.AgentId == item.Id && candidate.Kind == kind);

    private void Build()
    {
        Title = L("windowTitle");
        library = new LibraryView(this, library?.Query ?? "", library?.FilterIndex ?? 0);
        editor = new CharacterEditorView(this) { Margin = new Thickness(0, 20, 0, 0) };
        AllowImageDrop(editor);
        topBar = BuildTopBar();
        library.Bind(null);

        status = new TextBlock { Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis };
        SetStatus(message, statusIsError);

        topBar.Margin = new Thickness(20, 20, 20, 0);
        var screens = new Grid { Margin = new Thickness(20, 0), Children = { library, editor } };
        var footer = BuildFooter();
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 14 };
        Grid.SetRow(screens, 1);
        Grid.SetRow(footer, 2);
        layout.Children.Add(topBar);
        layout.Children.Add(screens);
        layout.Children.Add(footer);
        layout.IsEnabled = !busy;
        Content = layout;
        ShowScreen();
    }

    private Border BuildFooter()
    {
        var version = new TextBlock
        {
            Classes = { "muted", "caption" },
            Text = $"v{typeof(EditorWindow).Assembly.GetName().Version!.ToString(3)}",
            VerticalAlignment = VerticalAlignment.Center
        };
        var icon = new PathIcon
        {
            Width = 14,
            Height = 14,
            Foreground = new SolidColorBrush(Color.Parse("#F96854")),
            Data = Geometry.Parse("M0 0H4V24H0Z M6 9A9 9 0 1 0 24 9A9 9 0 1 0 6 9Z")
        };
        var authorName = new TextBlock { Text = "Satan1c", VerticalAlignment = VerticalAlignment.Center, TextDecorations = [] };
        var author = new HyperlinkButton
        {
            NavigateUri = new Uri("https://www.patreon.com/c/Satan1cL"),
            Content = Ui.Row(icon, authorName),
            Padding = new Thickness(4, 2),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(author, "Satan1c");

        status.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(status, 1);
        Grid.SetColumn(author, 2);
        var contents = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 12,
            Children = { version, status, author }
        };
        return new Border { Classes = { "editor-footer" }, Child = contents };
    }

    // The editor replaces the library in place; the top bar only belongs to the library.
    private void ShowScreen()
    {
        library!.IsVisible = agent is null;
        topBar.IsVisible = agent is null;
        editor!.IsVisible = agent is not null;
        UpdateTopBar();
        if (agent is not null)
            editor.Focus();
    }

    private async Task RefreshScreen()
    {
        ShowScreen();
        if (agent is { } owner && slot is { } selected)
        {
            editorData = await LoadEditor(owner, selected);
            editor!.Bind(editorData);
            return;
        }

        editorData = null;
        library!.Bind(workspace is null ? null : await LoadLibrary());
    }
}
