using System.Globalization;

namespace ZZMI.IconsEditor.Core;

internal static class DefaultIcons
{
    internal static IEnumerable<Slot> Discover(ModFiles files)
    {
        var root = files.PathInside(ModLayout.Defaults);
        if (!Directory.Exists(root))
            yield break;

        foreach (var path in PngFiles(files, root, 3).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(root, path);
            yield return SizeFromPng(ParsePath(relative), path);
        }
    }

    internal static Slot ParsePath(string relative)
    {
        var parts = relative.Split(Path.DirectorySeparatorChar);
        if (parts.Length != 4 || !IsPng(parts[3]) ||
            !TryParseSlot(Path.GetFileNameWithoutExtension(parts[3]).Split('.'), parts[0], parts[1], parts[2], out var slot))
            throw new ModException("defaultIconPath", "Invalid default icon path: {path}", ("path", relative));

        return slot with { DefaultFile = relative, Gender = parts[0] };
    }

    internal static Slot SizeFromPng(Slot slot, string path)
    {
        if (!PngChunks.ReadHeaderFile(path, out var width, out var height))
            throw new ModException("defaultIconPng", "Invalid default PNG: {path}", ("path", path));

        if (width <= 0 || height <= 0 || (long)width * height > Crop.MaxPixels) // Same 64M-pixel cap as uploads.
            throw new ModException("defaultIconSize", "Invalid default PNG size: {path}", ("path", path));

        return slot with { Width = width, Height = height };
    }

    internal static int[]? ParseCrop(string value)
    {
        var parts = value.Split('_');
        if (parts.Length != 4)
            return null;

        var crop = new int[4];
        for (var index = 0; index < crop.Length; index++)
        {
            if (!int.TryParse(parts[index], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out crop[index]))
                return null;
        }

        return crop[2] > crop[0] && crop[3] > crop[1] ? crop : null;
    }

    private static IEnumerable<string> PngFiles(ModFiles files, string directory, int levels)
    {
        if (levels == 0)
            return Directory.EnumerateFiles(directory).Where(IsPng).Select(path => files.PathInside(path));

        return Directory.EnumerateDirectories(directory)
            .SelectMany(path => PngFiles(files, files.PathInside(path), levels - 1));
    }

    internal static bool IsPng(string path) => Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase);

    internal static string NormalizeSkinId(string skin)
    {
        var id = skin.ToLowerInvariant();
        return id.StartsWith("skin-", StringComparison.Ordinal) && id.Length > 5 && id[5..].All(char.IsAsciiDigit)
            ? $"skin{id[5..]}"
            : id;
    }

    private static bool TryParseSlot(string[] fields, string gender, string agent, string skin, out Slot slot)
    {
        slot = null!;
        if (fields.Length is < 3 or > 4 || gender is not ("female" or "male" or "unknown")
            || !IsKey(agent) || !IsKey(skin) || !IsKey(fields[0])
            || !IconKindExtensions.TryFromToken(fields[1], out var kind)
            || fields[2].Length != 8 || !fields[2].All(Uri.IsHexDigit))
        {
            return false;
        }

        var crop = fields.Length == 4 ? ParseCrop(fields[3]) : null;
        if (fields.Length == 4 && crop is null)
            return false;

        var agentId = agent.ToLowerInvariant();
        var skinId = NormalizeSkinId(skin);
        slot = new Slot(Slot.KeyOf(agentId, skinId, kind), fields[2].ToUpperInvariant(), agentId, skinId, 0, 0, crop)
        {
            Kind = kind
        };
        return true;
    }

    private static bool IsKey(string key) => key.Length > 0
        && char.IsAsciiLetterOrDigit(key[0])
        && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
}
