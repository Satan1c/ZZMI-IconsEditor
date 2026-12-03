using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ZZMI.IconsEditor.Controls;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

internal sealed class LibraryView : Grid
{
    private const double CardWidth = 176;
    private const double CardHeight = 262;
    private const double CardSpacing = 14;

    private readonly IEditorHost host;
    private readonly TextBox search;
    private readonly ComboBox filter;
    private readonly PillSwitch category;
    private readonly TextBlock summary = new() { Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock empty = new() { Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };
    private readonly WrapPanel cards = new()
    {
        ItemSpacing = CardSpacing,
        LineSpacing = CardSpacing,
        HorizontalAlignment = HorizontalAlignment.Center,
    };
    private readonly Dictionary<string, CharacterCard> cardsById = [];
    private LibraryData? data;

    internal LibraryView(IEditorHost host, string query, int filterIndex)
    {
        this.host = host;
        RowDefinitions = new RowDefinitions("Auto,Auto,*");
        RowSpacing = 12;

        search = new TextBox { PlaceholderText = host.L("searchCharacters"), Text = query };
        ToolTip.SetTip(search, host.L("searchCharacters"));
        search.TextChanged += (_, _) => ShowCards();

        filter = new ComboBox
        {
            ItemsSource = new[] { host.L("allAgents"), host.L("multipleSkins"), host.L("female"), host.L("male") },
            SelectedIndex = filterIndex
        };
        AutomationProperties.SetName(filter, host.L("characterFilters"));
        filter.SelectionChanged += (_, _) => ShowCards();

        category = new PillSwitch(host.SwitchLabels);
        category.Click += async (_, _) => await host.SetCategory(PillSwitch.TurnsOn(category.State));

        XYFocus.SetNavigationModes(cards, XYFocusNavigationModes.Keyboard);

        Children.Add(summary);
        Children.Add(Toolbar());
        Children.Add(Body());
    }

    internal string Query => search.Text ?? "";

    internal int FilterIndex => Math.Max(filter.SelectedIndex, 0);

    internal void Update(LibraryData? value)
    {
        data = value;
        category.IsEnabled = value is not null;
        category.State = value?.CategoryOn == true ? SwitchState.On : SwitchState.Off;
        summary.Text = value?.Summary ?? "";
        ShowCards();
    }

    private Grid Toolbar()
    {
        var toggle = Ui.Row(new TextBlock { Text = host.L("enablePortraits"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, category);
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 12 };
        SetColumn(filter, 1);
        SetColumn(toggle, 2);
        bar.Children.Add(search);
        bar.Children.Add(filter);
        bar.Children.Add(toggle);
        SetRow(bar, 1);
        return bar;
    }

    private Grid Body()
    {
        var scroll = new ScrollViewer
        {
            Content = new Border { Child = cards, Padding = new Thickness(0, 0, 12, 0) },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var body = new Grid();
        body.Children.Add(scroll);
        body.Children.Add(empty);
        SetRow(body, 2);
        return body;
    }

    // Cards are kept per character and rebound in place, so a toggle does not reset the scroll position.
    private void ShowCards()
    {
        var next = data?.Characters.Where(Matches).OrderBy(entry => entry.Name).ToArray() ?? [];
        empty.Text = data is null ? host.L("portraitFilesHelp") : next.Length == 0 ? host.L("noCharacters") : "";
        empty.IsVisible = empty.Text != "";

        var shown = next.Select(Card).ToArray();
        if (!shown.SequenceEqual(cards.Children))
        {
            cards.Children.Clear();
            cards.Children.AddRange(shown);
        }
    }

    private CharacterCard Card(CharacterEntry entry)
    {
        if (!cardsById.TryGetValue(entry.Agent.Id, out var card))
            cardsById[entry.Agent.Id] = card = new CharacterCard(host) { Width = CardWidth, Height = CardHeight };

        card.Bind(entry);
        return card;
    }

    private bool Matches(CharacterEntry entry) =>
        CharacterFilter.Matches(entry.Agent, Query, FilterIndex, host.Text.InEveryLanguage);
}
