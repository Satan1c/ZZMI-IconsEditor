namespace ZZMI.IconsEditor.Core;

// The game-texture shape a slot belongs to. Menu is the implicit default: its derivations must stay
// byte-identical to the pre-shape editor (INI sections, texture names, editor folders).
internal enum IconKind { Menu, Circle, Rectangle }

internal static class IconKindExtensions
{
    // The roster CSV stores the shape as the literal column value; anything else is a broken roster.
    internal static bool TryFromRosterValue(string value, out IconKind kind)
    {
        kind = value switch
        {
            "circle" => IconKind.Circle,
            "rectangle" => IconKind.Rectangle,
            _ => IconKind.Menu
        };

        return kind != IconKind.Menu;
    }

    internal static IconKind FromRosterValue(string value) =>
        TryFromRosterValue(value, out var kind) ? kind : throw new ArgumentOutOfRangeException(nameof(value));

    // The kind suffix in file/key positions and the roster column (lowercase, matching the texture file name).
    internal static string Suffix(this IconKind kind) => kind switch
    {
        IconKind.Circle => "circle",
        IconKind.Rectangle => "rectangle",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // The kind segment in INI section names, capitalized like the IniName segments around it.
    internal static string IniSegment(this IconKind kind) => kind switch
    {
        IconKind.Circle => "Circle",
        IconKind.Rectangle => "Rectangle",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // One ini per shape; section names carry the shape, so the files can share one namespace.
    internal static string IniFile(this IconKind kind) => kind switch
    {
        IconKind.Menu => ModLayout.MenuIniFile,
        IconKind.Circle => ModLayout.CircleIniFile,
        IconKind.Rectangle => ModLayout.RectangleIniFile,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    // The localization key of the shape's name; Menu is the implicit default.
    internal static string LabelKey(this IconKind kind) => kind switch
    {
        IconKind.Circle => "kindCircle",
        IconKind.Rectangle => "kindRectangle",
        _ => "kindMenu"
    };
}
