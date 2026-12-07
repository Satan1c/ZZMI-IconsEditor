using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
    private const int MaxListedFiles = 5;

    private static readonly string[] ThemeIds = [Appearance.StreetId, Appearance.PlainId];

    private readonly Localizer text = new(AppPaths.DataRoot);
    private readonly Appearance theme = new(AppPaths.DataRoot);
    private readonly ThumbnailCache thumbnails = new();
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
    private bool statusIsError;
    private string message = "";

    public EditorWindow()
    {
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
        editor = new CharacterEditorView(this);
        AllowImageDrop(editor);
        topBar = BuildTopBar();
        library.Bind(null);

        status = new TextBlock { Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis };
        SetStatus(message, statusIsError);

        var screens = new Grid { Children = { library, editor } };
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 14, Margin = new Thickness(20) };
        Grid.SetRow(screens, 1);
        Grid.SetRow(status, 2);
        layout.Children.Add(topBar);
        layout.Children.Add(screens);
        layout.Children.Add(status);
        layout.IsEnabled = !busy;
        Content = layout;
        ShowScreen();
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
