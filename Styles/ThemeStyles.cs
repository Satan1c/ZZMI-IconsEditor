using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace ZZMI.IconsEditor;

// Compiled-in stylesheets: a code-behind class per file keeps loading AOT-safe, unlike a runtime StyleInclude.
// Later files win ties, so the order below is the order of precedence.
internal sealed class ThemeStyles : Styles
{
    public ThemeStyles()
    {
        AvaloniaXamlLoader.Load(this);
        Add(new ButtonStyles());
        Add(new InputStyles());
        Add(new ListStyles());
        Add(new ChromeStyles());
        Add(new CardStyles());
        Add(new SwitchStyles());
    }
}

internal sealed class ButtonStyles : Styles
{
    public ButtonStyles() => AvaloniaXamlLoader.Load(this);
}

internal sealed class InputStyles : Styles
{
    public InputStyles() => AvaloniaXamlLoader.Load(this);
}

internal sealed class ListStyles : Styles
{
    public ListStyles() => AvaloniaXamlLoader.Load(this);
}

internal sealed class ChromeStyles : Styles
{
    public ChromeStyles() => AvaloniaXamlLoader.Load(this);
}

internal sealed class CardStyles : Styles
{
    public CardStyles() => AvaloniaXamlLoader.Load(this);
}

internal sealed class SwitchStyles : Styles
{
    public SwitchStyles() => AvaloniaXamlLoader.Load(this);
}
