using System.IO.Compression;
using SkiaSharp;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Import;

internal static class ReleasePackImport
{
    private const string Sources = "sources/";
    private const string Manifest = Sources + "slots.json";
    private const string Mindscapes = Sources + "mindscape/";
    private const string Avatars = "profile-avatars/";
    private const string CustomFolder = "custom";
    private const string ModIniExtension = ".ini";
    private const long MaxPackBytes = 512L * ByteUnits.Megabyte;

    // Every accepted layout, longest first: the empty root matches anything, so it must come last.
    private static readonly string[] Roots = ["ZZMI-IconsEditor/editor/", "editor/", ""];

    private readonly record struct PackEntry(string Path, int Root, ZipArchiveEntry Entry);

    private readonly record struct PlannedFile(string Path, string[] Parts, bool Avatar, ZipArchiveEntry Entry);

    // Return null for mod ZIPs so they continue through the existing review flow.
    internal static int? TryInstall(string zipPath, string root, Localizer text, Action<IssueText>? notice = null)
    {
        using var stream = File.OpenRead(zipPath);
        if (stream.Length > MaxPackBytes)
            throw text.Invalid("zipTooLarge", ("limit", MaxPackBytes / ByteUnits.Megabyte));

        ArchiveFiles.EnsureEntryCount(stream, text);
        using var archive = ArchiveFiles.Open(stream, text);
        var entries = ReadEntries(archive);
        if (IsModZip(archive) || !entries.Any(item => IsArtworkPath(item.Path)))
            return null;

        if (archive.Entries.Count > ArchiveFiles.MaxEntries)
            throw text.Invalid("zipTooManyEntries", ("limit", ArchiveFiles.MaxEntries));

        EnsureSingleRoot(entries, text);
        var planned = PlanFiles(entries, text);

        // Nothing touches the disk before this point, so a rejected pack leaves no folder behind.
        var files = new ModFiles(root) { Notice = notice };
        using var staging = new PackStaging(files);
        var staged = new ModFiles(staging.Path);
        var copies = StageFiles(planned, staged, files, text);
        VerifySources(copies, staged, text);

        using var access = files.Acquire();
        PackStaging.Sweep(files);
        files.Write(StalePortraits.Removals(files, copies), copies);
        return copies.Values.Count(path => path != staged.PathInside(ModLayout.PortraitManifest));
    }

    private static PackEntry[] ReadEntries(ZipArchive archive) =>
        archive.Entries.Where(entry => !entry.FullName.EndsWith('/') && !entry.FullName.EndsWith('\\'))
            .Select(entry =>
            {
                var rootIndex = Array.FindIndex(Roots, prefix => entry.FullName.StartsWith(prefix, StringComparison.Ordinal));
                return new PackEntry(entry.FullName[Roots[rootIndex].Length..], rootIndex, entry);
            })
            .ToArray();

    // A mod always ships an ini, and a mod may well contain a folder named "sources", so the ini decides.
    private static bool IsModZip(ZipArchive archive) =>
        archive.Entries.Any(entry => entry.FullName.EndsWith(ModIniExtension, StringComparison.OrdinalIgnoreCase));

    private static bool IsArtworkPath(string path) =>
        path.StartsWith(Sources, StringComparison.Ordinal) || path.StartsWith(Avatars, StringComparison.Ordinal);

    private static void EnsureSingleRoot(PackEntry[] entries, Localizer text)
    {
        var mixed = entries.FirstOrDefault(item => item.Root != entries[0].Root);
        if (mixed.Entry is not null)
            throw text.Invalid("zipInvalidPath", ("path", mixed.Entry.FullName));
    }

    private static PlannedFile[] PlanFiles(PackEntry[] entries, Localizer text)
    {
        var planned = new List<PlannedFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;

        foreach (var (path, _, entry) in entries)
        {
            var parts = path.Split('/');
            RequireAllowed(path, entry.FullName, parts, text);
            total += CheckedSize(path, entry, total, text);
            if (!seen.Add(path))
                throw text.Invalid("zipDuplicatePath", ("path", entry.FullName));

            planned.Add(new(path, parts, IsAvatar(path, parts), entry));
        }

        return [.. planned];
    }

    private static Dictionary<string, string> StageFiles(PlannedFile[] planned, ModFiles staged, ModFiles files, Localizer text)
    {
        var copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (path, parts, avatar, entry) in planned)
        {
            var from = staged.PathInside([ModLayout.EditorDirectory, .. parts]);
            copies.Add(files.PathInside([ModLayout.EditorDirectory, .. parts]), from);

            Extract(entry, from, text);
            if (path != Manifest)
                ValidateImage(from, entry.FullName, avatar, text);
        }

        return copies;
    }

    private static void RequireAllowed(string path, string name, string[] parts, Localizer text)
    {
        if (path.StartsWith(Mindscapes, StringComparison.OrdinalIgnoreCase))
            throw text.Invalid("zipMindscapeRemoved", ("path", name));

        var png = path.EndsWith(".png", StringComparison.Ordinal);
        var original = path.StartsWith(Sources, StringComparison.Ordinal) && png &&
            !(parts.Length > 2 && parts[1].Equals(CustomFolder, StringComparison.OrdinalIgnoreCase));
        if (!(IsAvatar(path, parts) || original || path == Manifest) || parts.Any(part => !ValidSegment(part)))
            throw text.Invalid("zipInvalidPath", ("path", name));
    }

    private static bool IsAvatar(string path, string[] parts) =>
        path.StartsWith(Avatars, StringComparison.Ordinal) && parts.Length == 2 &&
        path.EndsWith(".webp", StringComparison.Ordinal);

    private static long CheckedSize(string path, ZipArchiveEntry entry, long total, Localizer text)
    {
        var limit = path == Manifest ? BoundedRead.MaxDataFileBytes : Crop.MaxImportBytes;
        if (entry.Length <= 0 || entry.Length > limit || total + entry.Length > MaxPackBytes)
            throw text.Invalid("zipInvalidSize", ("path", entry.FullName));

        return entry.Length;
    }

    // Source images are only meaningful through the manifest, and every one must be referenced by it.
    private static void VerifySources(Dictionary<string, string> copies, ModFiles staged, Localizer text)
    {
        var folder = staged.PathInside(ModLayout.Source()) + Path.DirectorySeparatorChar;
        var sources = copies.Values.Where(path => path.StartsWith(folder, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        if (sources.Count == 0)
            return;

        var manifest = staged.PathInside(ModLayout.PortraitManifest);
        if (!sources.Contains(manifest))
            throw text.Invalid("zipMissingFile", ("path", Manifest));

        var referenced = SlotTable.Discover(staged).Slots
            .Select(slot => PortraitPack.SourcePath(staged, slot.FullSource!))
            .Append(manifest)
            .ToHashSet(StringComparer.Ordinal);
        if (!referenced.SetEquals(sources))
            throw text.Invalid("zipReleaseManifestMismatch");
    }

    internal static bool ValidSegment(string part)
    {
        if (part.Length is 0 or > 128 || !char.IsAsciiLetterOrDigit(part[0]) || part.EndsWith('.') ||
            !part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            return false;

        var stem = part.Split('.', 2)[0].ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL") &&
            !(stem.Length == 4 && stem[3] is >= '0' and <= '9' &&
                (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)));
    }

    private static void Extract(ZipArchiveEntry entry, string path, Localizer text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var source = entry.Open();
        using var target = File.Create(path);
        Span<byte> buffer = stackalloc byte[16384];
        var remaining = entry.Length;
        while (remaining > 0)
        {
            var chunk = buffer[..(int)Math.Min(remaining, buffer.Length)];
            source.ReadExactly(chunk);
            target.Write(chunk);
            remaining -= chunk.Length;
        }

        if (source.ReadByte() != -1)
            throw text.Invalid("zipTrailingData", ("path", entry.FullName));
    }

    private static void ValidateImage(string path, string name, bool profile, Localizer text)
    {
        using var image = File.OpenRead(path);
        using var codec = SKCodec.Create(image);
        var format = profile ? SKEncodedImageFormat.Webp : SKEncodedImageFormat.Png;
        if (codec is null || codec.EncodedFormat != format)
            throw text.Invalid("zipReleaseImageInvalid", ("path", name));

        Crop.EnsureWithinPixelLimit(codec.Info.Width, codec.Info.Height);
        using var bitmap = SKBitmap.Decode(codec);
        if (bitmap is null)
            throw text.Invalid("zipReleaseImageInvalid", ("path", name));
    }
}
