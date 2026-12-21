using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Transformation;

namespace ZZMI.IconsEditor;

// A theme is three token files (colours, shape, fonts) published as one dictionary:
// styles read it dynamically, so switching themes is swapping that dictionary.
internal static class ThemeResources
{
    private const double ControlRadiusFactor = 0.7;
    private const double PillRadius = 999;

    // Matches the Street panel tile in ZZMI-Hub: a soft 3-pixel dot every 9 pixels.
    private const double DotTilePixels = 9;
    private const double DotPixels = 3;
    private const byte DotAlpha = 31;

    // Simple's palette keys follow the theme colours, so controls without their own style still fit in.
    private static readonly (string Token, string[] Keys)[] Palette =
    [
        ("Ground", ["ThemeBackground", "ThemeControlLow"]),
        ("Raised", ["ThemeControlMid", "ThemeControlMidHigh", "ThemeControlHigh", "ThemeControlVeryHigh",
            "ThemeControlHighlightLow", "ThemeControlHighlightMid", "ThemeControlHighlightHigh"]),
        ("Ink", ["ThemeBorderLow", "ThemeBorderMid", "ThemeBorderHigh"]),
        ("Text", ["ThemeForeground"]),
        ("Faint", ["ThemeForegroundLow"]),
        ("Selected", ["ThemeAccent", "ThemeAccent2", "ThemeAccent3", "ThemeAccent4"]),
        ("Action", ["Highlight", "Highlight2"]),
        ("OnAccent", ["HighlightForeground"]),
        ("Alert", ["Error"]),
        ("Surface", ["ErrorLow"])
    ];

    public static ResourceDictionary Build(string id)
    {
        var resources = new ResourceDictionary();
        AddColors(resources, id);
        AddPalette(resources);

        resources["Theme.EditorBackground"] = id == Appearance.StreetId
            ? DottedBackground((IBrush)resources["Theme.Ground"]!)
            : resources["Theme.Ground"];

        AddShape(resources, id);
        AddFonts(resources, id);
        return resources;
    }

    private static JsonDocument Open(string id, string file)
    {
        // Not a ModException: ThemeResources must not depend on Core,
        // and a missing embedded resource is a broken-build programmer-error path.
        using var stream = typeof(ThemeResources).Assembly.GetManifestResourceStream($"Themes.{id}.{file}.json")
            ?? throw new InvalidOperationException($"Embedded theme resource is missing: Themes.{id}.{file}.json");
        return JsonDocument.Parse(stream);
    }

    private static string Pascal(string name) => char.ToUpperInvariant(name[0]) + name[1..];

    private static DrawingBrush DottedBackground(IBrush ground)
    {
        var tile = new Rect(0, 0, DotTilePixels, DotTilePixels);
        var area = new RelativeRect(tile, RelativeUnit.Absolute);
        var dot = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb(DotAlpha, 255, 255, 255), 0),
                new GradientStop(Colors.Transparent, 1)
            }
        };

        return new DrawingBrush
        {
            Drawing = new DrawingGroup
            {
                Children =
                {
                    new GeometryDrawing { Brush = ground, Geometry = new RectangleGeometry(tile) },
                    new GeometryDrawing { Brush = dot, Geometry = new EllipseGeometry(new Rect(DotPixels, DotPixels, DotPixels, DotPixels)) }
                }
            },
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            SourceRect = area,
            DestinationRect = area
        };
    }

    // `Theme.<Name>Color` and the `Theme.<Name>` brush for each colour.
    private static void AddColors(ResourceDictionary resources, string id)
    {
        using var document = Open(id, "colors");
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var color = Color.Parse(entry.Value.GetString()!);
            resources[$"Theme.{Pascal(entry.Name)}Color"] = color;
            resources[$"Theme.{Pascal(entry.Name)}"] = new SolidColorBrush(color);
        }
    }

    // Both forms are set: not every control reads the brush.
    private static void AddPalette(ResourceDictionary resources)
    {
        foreach (var (token, keys) in Palette)
            foreach (var key in keys)
            {
                resources[$"{key}Color"] = resources[$"Theme.{token}Color"];
                resources[$"{key}Brush"] = resources[$"Theme.{token}"];
            }
    }

    private static void AddShape(ResourceDictionary resources, string id)
    {
        using var document = Open(id, "shape");
        var shape = document.RootElement;
        var outline = shape.GetProperty("outline").GetDouble();
        var radius = shape.GetProperty("radius").GetDouble();
        var shadow = shape.GetProperty("shadow").GetDouble();
        var lift = shape.GetProperty("lift").GetDouble();
        var press = shape.GetProperty("press").GetDouble();
        var ink = (Color)resources["Theme.InkColor"]!;

        resources["Theme.OutlineWidth"] = outline;
        resources["Theme.Outline"] = new Thickness(outline);
        resources["Theme.Radius"] = new CornerRadius(radius);
        resources["Theme.SmallRadius"] = new CornerRadius(radius * ControlRadiusFactor);
        resources["Theme.ControlRadius"] = new CornerRadius(
            shape.GetProperty("pills").GetBoolean() ? PillRadius : radius * ControlRadiusFactor);
        resources["Theme.ControlHeight"] = shape.GetProperty("controlHeight").GetDouble();
        resources["Theme.Shadow"] = Drop(shadow, ink);
        resources["Theme.ShadowLift"] = Drop(shadow == 0 ? 0 : shadow + lift, ink);
        resources["Theme.ShadowPressed"] = Drop(Math.Max(0, shadow - press), ink);
        resources["Theme.Motion.Lift"] = Translate(-lift);
        resources["Theme.Motion.Press"] = Translate(press);
        resources["Theme.Motion.TooltipDelay"] = (int)shape.GetProperty("tooltipDelay").GetDouble();
    }

    private static BoxShadows Drop(double offset, Color ink) =>
        offset == 0 ? default : new BoxShadows(new BoxShadow { OffsetY = offset, Color = ink });

    private static TransformOperations Translate(double y)
    {
        var builder = new TransformOperations.Builder(1);
        builder.AppendTranslate(0, y);
        return builder.Build();
    }

    private static void AddFonts(ResourceDictionary resources, string id)
    {
        using var document = Open(id, "fonts");
        var fonts = document.RootElement;

        resources["Theme.Font.Body"] = Family(id, fonts.GetProperty("bodyFamily"));
        resources["Theme.Weight.Body"] = (FontWeight)fonts.GetProperty("bodyWeight").GetInt32();
        resources["Theme.Weight.Button"] = (FontWeight)fonts.GetProperty("buttonWeight").GetInt32();
        resources["Theme.Font.Display"] = Family(id, fonts.GetProperty("displayFamily"));
        resources["Theme.Weight.Display"] = (FontWeight)fonts.GetProperty("displayWeight").GetInt32();
        resources["Theme.Style.Display"] = fonts.GetProperty("displayItalic").GetBoolean() ? FontStyle.Italic : FontStyle.Normal;
    }

    private static FontFamily Family(string id, JsonElement name) => name.ValueKind == JsonValueKind.Null
        ? FontFamily.Default
        : new FontFamily($"avares://ZZMI-IconsEditor/Themes/{id}/fonts#{name.GetString()}");
}
