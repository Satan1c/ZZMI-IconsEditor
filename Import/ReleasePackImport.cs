using System.IO.Compression;
using SkiaSharp;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Import;

internal static class ReleasePackImport
{
    private const string AppFolder = "ZZMI-IconsEditor/";
    private const string Sources = "editor/sources/";
    private const string Manifest = Sources + "slots.json";
    private const string Mindscapes = Sources + "mindscape/";
    private const string Avatars = "editor/profile-avatars/";
    private const long MaxPackBytes = 512L * ByteUnits.Megabyte;

    // Return null for community icon ZIPs so they continue through the existing review flow.
    internal static int? TryInstall(string zipPath, string root, Localizer text)
    {
        using var stream = File.OpenRead(zipPath);
        if (stream.Length > MaxPackBytes)
            throw text.Invalid("zipTooLarge", ("limit", MaxPackBytes / ByteUnits.Megabyte));

        ArchiveFiles.EnsureEntryCount(stream, text);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entries = archive.Entries.Where(entry => !entry.FullName.EndsWith('/') && !entry.FullName.EndsWith('\\'))
            .Select(entry => (Path: StripAppFolder(entry.FullName), Entry: entry)).ToArray();

        var shared = entries.Any(item => item.Path == Manifest);
        var mindscape = entries.Any(item => item.Path.StartsWith(Mindscapes, StringComparison.Ordinal));
        var avatar = entries.Any(item => item.Path.StartsWith(Avatars, StringComparison.Ordinal));
        if (!shared && !mindscape && !avatar)
            return null;

        if (archive.Entries.Count > ArchiveFiles.MaxEntries)
            throw text.Invalid("zipTooManyEntries", ("limit", ArchiveFiles.MaxEntries));

        using var staging = new PackStaging();
        var staged = new ModFiles(staging.Path);
        var files = new ModFiles(root);
        var copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;

        foreach (var (path, entry) in entries)
        {
            var parts = path.Split('/');
            var png = path.EndsWith(".png", StringComparison.Ordinal);
            var profile = path.StartsWith(Avatars, StringComparison.Ordinal) && parts.Length == 3 &&
                path.EndsWith(".webp", StringComparison.Ordinal);
            var cinema = path.StartsWith(Mindscapes, StringComparison.Ordinal) && parts.Length == 4 && png;
            var original = path.StartsWith(Sources, StringComparison.Ordinal) && parts.Length >= 3 && png &&
                !parts[2].Equals("custom", StringComparison.OrdinalIgnoreCase) &&
                !parts[2].Equals("mindscape", StringComparison.OrdinalIgnoreCase);
            var allowed = shared ? path == Manifest || original : mindscape ? cinema : profile;
            if (!allowed || parts.Any(part => !ValidSegment(part)))
                throw text.Invalid("zipInvalidPath", ("path", entry.FullName));

            var limit = path == Manifest ? BoundedRead.MaxDataFileBytes : Crop.MaxImportBytes;
            if (entry.Length <= 0 || entry.Length > limit || (total += entry.Length) > MaxPackBytes)
                throw text.Invalid("zipInvalidSize", ("path", entry.FullName));

            var from = staged.PathInside(parts);
            if (!copies.TryAdd(files.PathInside(parts), from))
                throw text.Invalid("zipDuplicatePath", ("path", entry.FullName));

            Extract(entry, from, text);
            if (path != Manifest)
                ValidateImage(from, entry.FullName, profile, text);
        }

        if (shared)
        {
            var referenced = SlotTable.Discover(staged).Slots
                .Select(slot => PortraitPack.SourcePath(staged, slot.FullSource!))
                .Append(staged.PathInside(ModLayout.PortraitManifest))
                .ToHashSet(StringComparer.Ordinal);
            if (!referenced.SetEquals(copies.Values))
                throw text.Invalid("zipReleaseManifestMismatch");
        }

        using var access = files.Acquire();
        files.Write(new Dictionary<string, byte[]?>(), copies);
        return copies.Count - (shared ? 1 : 0);
    }

    private static string StripAppFolder(string path) =>
        path.StartsWith(AppFolder, StringComparison.Ordinal) ? path[AppFolder.Length..] : path;

    private static bool ValidSegment(string part)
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

    private sealed class PackStaging : IDisposable
    {
        internal string Path { get; } = Directory.CreateTempSubdirectory("zzmi-release-pack-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
