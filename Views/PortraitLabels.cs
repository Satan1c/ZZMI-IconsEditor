namespace ZZMI.IconsEditor.Views;

internal static class PortraitLabels
{
    internal static string FromId(string id) =>
        string.Join(' ', id.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    internal static IEnumerable<string> SkinNames(string id, Func<string, IEnumerable<string>> namesOf)
    {
        if (id.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var name in namesOf("defaultSkin"))
                yield return name;
        }
        else if (SkinNumber(id) is { } number)
        {
            foreach (var template in namesOf("numberedSkin"))
                yield return template.Replace("{number}", number, StringComparison.Ordinal);

            yield return $"Skin {number}";
            yield break;
        }

        yield return FromId(id);
    }

    private static string? SkinNumber(string id)
    {
        if (!id.StartsWith("skin", StringComparison.OrdinalIgnoreCase))
            return null;

        var number = id[4..];
        if (number.StartsWith('-'))
            number = number[1..];

        return number.Length > 0 && number.All(char.IsAsciiDigit) ? number : null;
    }
}
