using System.Diagnostics;
using System.Text.Json;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Import;

// Finds the portraits an incoming pack supersedes, so installing a smaller set does not strand the old images.
internal static class StalePortraits
{
    private static readonly string[] ReservedFolders = ["custom", "mindscape"];

    // Only files the installed manifest names are candidates: whatever else sits in editor/sources is the user's.
    internal static Dictionary<string, byte[]?> Removals(ModFiles files, IReadOnlyDictionary<string, string> copies)
    {
        var removals = new Dictionary<string, byte[]?>();
        if (!copies.ContainsKey(files.PathInside(ModLayout.PortraitManifest)))
            return removals;

        try
        {
            var inUse = CustomIconSources(files);
            foreach (var path in InstalledSources(files))
            {
                if (!copies.ContainsKey(path) && !inUse.Contains(path) && File.Exists(path))
                    removals.Add(path, null);
            }
        }
        catch (Exception failure) when (failure is ModException or JsonException or IOException or UnauthorizedAccessException)
        {
            // Not knowing what the old pack or the custom icons use means nothing can be proven stale,
            // and the new pack must still install; the old images simply stay.
            Trace.TraceWarning($"Could not tell which installed portraits are stale: {failure.Message}");
            return [];
        }

        return removals;
    }

    // The reserved folders are judged on the resolved path: Windows trims a trailing dot, so "custom./x.png" lands in custom/.
    // Segments the importer would refuse never came from it, so such a manifest was hand-placed.
    private static IEnumerable<string> InstalledSources(ModFiles files)
    {
        var sources = files.PathInside(ModLayout.Source());
        return PortraitPack.Discover(files)
            .Select(slot => slot.FullSource!)
            .Where(source => source.Split('/').All(ReleasePackImport.ValidSegment))
            .Distinct(StringComparer.Ordinal)
            .Select(source => PortraitPack.SourcePath(files, source))
            .Where(path => !IsReserved(sources, path))
            .ToList();
    }

    private static bool IsReserved(string sources, string path)
    {
        var first = Path.GetRelativePath(sources, path).Split(Path.DirectorySeparatorChar)[0];
        return ReservedFolders.Contains(first, StringComparer.OrdinalIgnoreCase);
    }

    // A custom icon keeps the path of the image it was cropped from; one that points at a portrait keeps it alive.
    private static HashSet<string> CustomIconSources(ModFiles files)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var variants = files.PathInside(ModLayout.AllVariants);
        if (!Directory.Exists(variants))
            return used;

        foreach (var catalog in Directory.EnumerateFiles(variants, ModLayout.CatalogFile, SearchOption.AllDirectories))
        {
            var bytes = BoundedRead.ReadAllBytes(catalog, BoundedRead.MaxDataFileBytes);
            var recorded = JsonSerializer.Deserialize(bytes, ModCompactJson.Default.ArtworkCatalog)?.Variants ?? [];
            foreach (var source in recorded.Select(variant => variant.Crop?.Source).OfType<string>())
                AddSource(files, used, source);
        }

        return used;
    }

    private static void AddSource(ModFiles files, HashSet<string> used, string source)
    {
        // Unlike a path outside the app, this one is unreadable data: skipping it would hide a source that may still be in use.
        if (source.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            throw new ModException("defaultIconPath", "Invalid default icon path: {path}", ("path", source));

        try
        {
            used.Add(files.PathInside(source.Split('/')));
        }
        catch (ModException)
        {
            // A recorded path outside the app folder cannot name a portrait.
        }
    }
}
