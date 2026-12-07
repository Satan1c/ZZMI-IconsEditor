namespace ZZMI.IconsEditor.Core;

// The game-texture shape a slot belongs to. Menu is the implicit default: its derivations must stay
// byte-identical to the pre-shape editor (INI sections, texture names, editor folders).
internal enum IconKind { Menu, Circle, Rectangle }

internal static class IconKindExtensions
{
    // The roster CSV stores the shape as the literal column value; anything else is a broken roster.
    internal static string RosterValue(this IconKind kind) => kind switch
    {
        IconKind.Circle => "circle",
        IconKind.Rectangle => "rectangle",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    internal static IconKind FromRosterValue(string value) => value switch
    {
        "circle" => IconKind.Circle,
        "rectangle" => IconKind.Rectangle,
        _ => throw new ArgumentOutOfRangeException(nameof(value))
    };

    // The kind suffix in file/key positions (lowercase, matching the roster and the texture file name).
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
}
