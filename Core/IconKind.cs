namespace ZZMI.IconsEditor.Core;

// The game-texture shape a slot belongs to. Menu is the implicit default: its derivations must stay
// byte-identical to the pre-shape editor (INI sections, texture names, editor folders).
internal enum IconKind { Menu, Circle, Rectangle }

internal static class IconKindExtensions
{
    // The shape token of a default icon file name (<skin>.<token>.<HASH>.png); lowercase and required.
    internal static string Token(this IconKind kind) => kind switch
    {
        IconKind.Menu => "menu",
        IconKind.Circle => "circle",
        IconKind.Rectangle => "rectangle",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    internal static bool TryFromToken(string value, out IconKind kind)
    {
        foreach (var candidate in Enum.GetValues<IconKind>())
        {
            if (candidate.Token() != value)
                continue;

            kind = candidate;
            return true;
        }

        kind = IconKind.Menu;
        return false;
    }

    // The game stores rectangle icons upright and menu and circle icons vertically flipped.
    internal static bool IsStoredFlipped(this IconKind kind) => kind != IconKind.Rectangle;

    // The kind suffix in key and texture file positions; Menu is the unsuffixed default.
    internal static string Suffix(this IconKind kind) =>
        kind == IconKind.Menu ? throw new ArgumentOutOfRangeException(nameof(kind)) : kind.Token();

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
