using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

internal sealed record PortraitSlot(string Source, int Width, int Height);

internal static class PortraitPack
{
    internal static IEnumerable<Slot> Discover(ModFiles files)
    {
        var manifest = files.PathInside(ModLayout.PortraitManifest);
        if (!File.Exists(manifest))
            yield break;

        var bytes = BoundedRead.ReadAllBytes(manifest, BoundedRead.MaxDataFileBytes);
        var slots = JsonSerializer.Deserialize(bytes, ModJson.Default.DictionaryStringPortraitSlot)
            ?? throw new ModException("fileEmptyJson", "Empty JSON: {path}", ("path", manifest));

        foreach (var (key, entry) in slots)
        {
            var slot = DefaultIcons.ParsePath(key.Replace('/', Path.DirectorySeparatorChar));
            if (entry is null || entry.Width <= 0 || entry.Height <= 0 ||
                (long)entry.Width * entry.Height > Crop.MaxPixels)
                throw new ModException("defaultIconSize", "Invalid default PNG size: {path}", ("path", key));

            SourcePath(files, entry.Source);
            yield return slot with { FullSource = entry.Source, Width = entry.Width, Height = entry.Height };
        }
    }

    internal static string SourcePath(ModFiles files, string source)
    {
        var parts = source.Split('/');
        if (!DefaultIcons.IsPng(source) || parts[0].Equals("custom", StringComparison.OrdinalIgnoreCase) ||
            parts.Any(part => part is "" or "." or ".." || part.Contains('\\') || part.Contains(':') ||
                part.IndexOfAny(Path.GetInvalidPathChars()) >= 0))
            throw new ModException("defaultIconPath", "Invalid default icon path: {path}", ("path", source));

        return files.PathInside(ModLayout.Source(parts));
    }
}
