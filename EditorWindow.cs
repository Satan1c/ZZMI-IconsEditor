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

internal sealed partial class EditorWindow : Window, IEditorHost
{
    private const string FailureSeparator = " · ";
    private const int MaxListedFiles = 5;

    private static readonly string[] ThemeIds = [Appearance.StreetId, Appearance.PlainId];

    private readonly Localizer text = new(AppPaths.DataRoot);
    private readonly Appearance theme = new(AppPaths.DataRoot);
    private readonly ThumbnailCache thumbnails = new();
    private ModWorkspace? workspace;
    private ModSwitches? switches;
    private Agent? agent;
    private Slot? slot;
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

    public string AgentName(Agent item) => L($"character.{item.Id}", item.Id);

    public string SkinName(Agent owner, Skin item) => L($"skin.{owner.Id}.{item.Id}", item.Id);

    private string SlotName(Slot item)
    {
        var owner = workspace!.Agents.FirstOrDefault(candidate => candidate.Id == item.AgentId);
        var skin = owner?.Skins.FirstOrDefault(candidate => candidate.Id == item.SkinId);
        return owner is not null && skin is not null ? SkinName(owner, skin) : item.Name;
    }

    private IEnumerable<Slot> SlotsFor(Agent item) => workspace!.Slots.Where(candidate => candidate.AgentId == item.Id);

    private void Build()
    {
        Title = L("windowTitle");
        library = new LibraryView(this, library?.Query ?? "", library?.FilterIndex ?? 0);
        editor = new CharacterEditorView(this);
        AllowImageDrop(editor);
        topBar = BuildTopBar();
        library.Update(null);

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
            editor!.Show(editorData);
            return;
        }

        editorData = null;
        library!.Update(workspace is null ? null : await LoadLibrary());
    }
}
