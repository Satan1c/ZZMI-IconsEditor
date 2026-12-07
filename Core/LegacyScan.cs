namespace ZZMI.IconsEditor.Core;

// Sorts every file outside the new layout of a legacy mod: to move, to delete, or unknown (left alone).
internal sealed class LegacyScan
{
    private static readonly string[] NewTopLevel = [ModLayout.IconsDirectory, ModLayout.EditorDirectory];

    private readonly ModFiles _files;
    private readonly LegacyMap _map;

    private LegacyScan(ModFiles files, LegacyMap map)
    {
        _files = files;
        _map = map;
    }

    // Destination to source, streamed so large images are never held in memory.
    internal Dictionary<string, string> Copies { get; } = [];

    // Rewritten catalogs, and null (delete) for every moved source.
    internal Dictionary<string, byte[]?> Updates { get; } = [];

    internal List<string> Leftovers { get; } = [];

    internal List<string> Unknown { get; } = [];

    // What a finished conversion still leaves in the folder.
    internal IEnumerable<string> Remaining =>
        Unknown.Concat(Leftovers.Select(path => Path.GetRelativePath(_files.Root, path).Replace(Path.DirectorySeparatorChar, '/')));

    internal static LegacyScan Of(ModFiles files, LegacyMap map)
    {
        var scan = new LegacyScan(files, map);
        foreach (var path in LegacyFiles(files.Root))
            scan.Classify(path);

        return scan;
    }

    private static IEnumerable<string> LegacyFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(path => path != ModLayout.IniFile && !NewTopLevel.Any(top => path.StartsWith($"{top}/", StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal);

    private void Classify(string path)
    {
        if (_map.Destination(path) is { } destination)
            Move(path, destination);
        else if (_map.IsLeftover(path))
            Leftovers.Add(_files.PathInside(path));
        else
            Unknown.Add(path);
    }

    private void Move(string path, string destination)
    {
        var source = _files.PathInside(path);
        var target = _files.PathInside(destination);
        if (File.Exists(target))
            throw new ModException("migrationConflict", "Cannot migrate {path} because {destination} already exists.",
                ("path", path), ("destination", destination));

        if (Path.GetFileName(path) == ModLayout.CatalogFile)
        {
            BoundedRead.EnsureWithin(source, new FileInfo(source).Length, BoundedRead.MaxDataFileBytes);
            Updates[target] = _map.RewriteCatalog(File.ReadAllBytes(source));
        }
        else
            Copies[target] = source;

        Updates[source] = null;
    }
}
