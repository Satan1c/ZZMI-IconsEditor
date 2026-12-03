using System.Buffers.Binary;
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
            var parts = relative.Split(Path.DirectorySeparatorChar);
            var fields = Path.GetFileNameWithoutExtension(parts[3]).Split('.');
            if (!TryParseSlot(fields, parts[0], parts[1], parts[2], out var slot))
                throw new InvalidDataException($"Invalid default icon path: {relative}");

            yield return SizeFromPng(slot with { DefaultFile = relative, Gender = parts[0] }, path);
        }
    }

    internal static Slot SizeFromPng(Slot slot, string path)
    {
        Span<byte> header = stackalloc byte[24];
        using var stream = File.OpenRead(path);
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) != header.Length
            || header[0] != 0x89 || !header[1..8].SequenceEqual("PNG\r\n\x1a\n"u8)
            || !header[8..16].SequenceEqual("\0\0\0\rIHDR"u8))
        {
            throw new InvalidDataException($"Invalid default PNG: {path}");
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(header[16..20]);
        var height = BinaryPrimitives.ReadInt32BigEndian(header[20..24]);
        if (width <= 0 || height <= 0 || (long)width * height > 64_000_000)
            throw new InvalidDataException($"Invalid default PNG size: {path}");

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
        if (fields.Length is < 2 or > 3 || gender is not ("female" or "male" or "unknown")
            || !IsKey(agent) || !IsKey(skin) || !IsKey(fields[0])
            || fields[1].Length != 8 || !fields[1].All(Uri.IsHexDigit))
        {
            return false;
        }

        var crop = fields.Length == 3 ? ParseCrop(fields[2]) : null;
        if (fields.Length == 3 && crop is null)
            return false;

        var agentId = agent.ToLowerInvariant();
        var skinId = NormalizeSkinId(skin);
        var alias = fields[0].Equals(skinId, StringComparison.OrdinalIgnoreCase)
            || fields[0].Equals(skin, StringComparison.OrdinalIgnoreCase) ? null : fields[0];
        slot = new Slot(alias ?? $"{agentId}.{skinId}", fields[1].ToUpperInvariant(), agentId, skinId, 0, 0, crop, LegacyAlias: alias);
        return true;
    }

    private static bool IsKey(string key) => key.Length > 0
        && char.IsAsciiLetterOrDigit(key[0])
        && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
}
