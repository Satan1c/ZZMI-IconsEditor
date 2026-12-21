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
    private readonly WrapPanel gridCards = new()
    {
        ItemSpacing = CardSpacing,
        LineSpacing = CardSpacing,
        HorizontalAlignment = HorizontalAlignment.Center,
    };
    private readonly PortraitCarouselPanel carousel = new(CardWidth, CardHeight, CardSpacing);
    private readonly Border cardContainer = new() { Padding = new Thickness(0, 0, 12, 0) };
    private readonly ScrollViewer scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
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

        XYFocus.SetNavigationModes(gridCards, XYFocusNavigationModes.Keyboard);
        XYFocus.SetNavigationModes(carousel, XYFocusNavigationModes.Keyboard);

        Children.Add(summary);
        Children.Add(Toolbar());
        Children.Add(Body());
    }

    internal string Query => search.Text ?? "";

    internal int FilterIndex => Math.Max(filter.SelectedIndex, 0);

    internal void Bind(LibraryData? value)
    {
        data = value;
        ForgetRemovedCards();
        category.IsEnabled = value is not null;
        category.State = value?.CategoryOn == true ? SwitchState.On : SwitchState.Off;
        summary.Text = value?.Summary ?? "";
        ShowCards();
    }

    private Grid Toolbar()
    {
        var toggleLabel = new TextBlock
        {
            Text = host.L("enablePortraits"),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        var toggle = Ui.Row(toggleLabel, category);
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
        scroll.Content = cardContainer;
        scroll.ScrollChanged += (_, _) => UpdateCarouselScroll();
        var body = new Grid();
        body.Children.Add(scroll);
        body.Children.Add(empty);
        SetRow(body, 2);
        return body;
    }

    private void UpdateCarouselScroll()
    {
        if (cardContainer.Child != carousel)
            return;

        var (x, y) = scroll.Offset;
        var period = carousel.LoopPeriod;
        if (period > 0 && scroll.Extent.Height >= 3 * period)
        {
            // Use the middle cycle for scrolling. Moving by a period leaves each visible row in place.
            var wrapped = period + y % period;
            if (wrapped != y)
                scroll.Offset = new Vector(x, wrapped);
        }

        carousel.SetViewport(scroll.Viewport.Height, scroll.Offset.Y);
    }

    // Reuse cards when rebinding. Only a layout change resets the scroll position.
    private void ShowCards()
    {
        var next = data?.Characters.Where(Matches).OrderBy(entry => entry.Name).ToArray() ?? [];
        empty.Text = data is null ? host.L("portraitFilesHelp") : next.Length == 0 ? host.L("noCharacters") : "";
        empty.IsVisible = empty.Text != "";

        var useCarousel = data is { DiagonalCarousel: true } && data.Characters.All(entry => entry.GameOriented);
        Panel cards = useCarousel ? carousel : gridCards;
        if (cardContainer.Child != cards)
        {
            if (cardContainer.Child is Panel previous)
                previous.Children.Clear();

            cardContainer.Child = cards;
            scroll.VerticalScrollBarVisibility = useCarousel ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
            scroll.Offset = default;
        }

        var shown = next.Select(entry => Card(entry, useCarousel)).ToArray();
        if (!shown.SequenceEqual(cards.Children))
        {
            cards.Children.Clear();
            cards.Children.AddRange(shown);
        }
    }

    private void ForgetRemovedCards()
    {
        var present = data?.Characters.Select(entry => entry.Agent.Id).ToHashSet(StringComparer.Ordinal) ?? [];
        foreach (var id in cardsById.Keys.Where(id => !present.Contains(id)).ToArray())
            cardsById.Remove(id);
    }

    private CharacterCard Card(CharacterEntry entry, bool useCarousel)
    {
        if (!cardsById.TryGetValue(entry.Agent.Id, out var card))
            cardsById[entry.Agent.Id] = card = new CharacterCard(host) { Width = CardWidth, Height = CardHeight };

        card.Bind(entry, useCarousel);
        return card;
    }

    private bool Matches(CharacterEntry entry) =>
        CharacterFilter.Matches(entry.Agent, Query, FilterIndex, host.Text.InEveryLanguage);
}
