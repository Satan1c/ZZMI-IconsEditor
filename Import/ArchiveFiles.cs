using System.Buffers.Binary;
using System.IO.Compression;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Import;

internal sealed class ArchiveFiles
{
    internal const int MaxEntries = 4096;

    private const int MaxPathLength = 1024;
    private const int EndRecordLength = 22;
    private const int EndRecordEntriesOffset = 10;
    private const int MaxCommentLength = ushort.MaxValue;
    private const ushort Zip64EntryMarker = ushort.MaxValue;

    private readonly Dictionary<string, ZipArchiveEntry?> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Localizer _text;

    internal ArchiveFiles(ZipArchive archive, List<IssueText> issues, Localizer text)
    {
        _text = text;
        if (archive.Entries.Count > MaxEntries)
            throw text.Invalid("zipTooManyEntries", ("limit", MaxEntries));

        foreach (var entry in archive.Entries.Where(entry => !IsDirectory(entry.FullName)))
        {
            if (Normalize("", entry.FullName) is not { } path)
            {
                issues.Add(ImportIssueText.Localized(text.Format("zipInvalidPath", ("path", entry.FullName))));
                continue;
            }

            if (!_entries.TryAdd(path, entry))
            {
                _entries[path] = null;
                issues.Add(ImportIssueText.Localized(text.Format("zipDuplicatePath", ("path", path))));
            }
        }
    }

    internal IEnumerable<(string Path, ZipArchiveEntry Entry)> IniFiles =>
        _entries.Where(item => item.Value is not null && Path.GetExtension(item.Key).Equals(".ini", StringComparison.OrdinalIgnoreCase))
            .Select(item => (item.Key, item.Value!))
            .OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase);

    // ZipArchive loads the whole central directory up front, so the entry count is checked from the end record first.
    internal static void EnsureEntryCount(Stream stream, Localizer text)
    {
        var tail = new byte[(int)Math.Min(stream.Length, EndRecordLength + MaxCommentLength)];
        stream.Seek(-tail.Length, SeekOrigin.End);
        stream.ReadExactly(tail);
        stream.Seek(0, SeekOrigin.Begin);

        var start = tail.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        if (start < 0 || start + EndRecordLength > tail.Length)
            return;

        var count = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(start + EndRecordEntriesOffset));
        if (count == Zip64EntryMarker)
            throw text.Invalid("zipUnsupportedEntryCount");

        if (count > MaxEntries)
            throw text.Invalid("zipTooManyEntries", ("limit", MaxEntries));
    }

    // ZipArchive reports a non-ZIP file with an unlocalized framework message.
    internal static ZipArchive Open(Stream stream, Localizer text)
    {
        try
        {
            return new ZipArchive(stream, ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            throw text.Invalid("zipNotArchive");
        }
    }

    internal string Resolve(string iniPath, string filename)
    {
        var path = Normalize(iniPath, filename);
        if (path is null || !_entries.TryGetValue(path, out var entry) || entry is null)
            throw _text.Invalid("zipMissingFile", ("path", filename));

        return Normalize("", entry.FullName)!;
    }

    internal byte[] Read(string path, int limit) => Read(_entries[path]!, limit);

    internal byte[] Read(ZipArchiveEntry entry, int limit)
    {
        if (entry.Length <= 0 || entry.Length > limit)
            throw _text.Invalid("zipInvalidSize", ("path", entry.FullName));

        // Bound the actual read as well as the length reported by the central directory.
        using var stream = entry.Open();
        var bytes = new byte[(int)entry.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
            throw _text.Invalid("zipTrailingData", ("path", entry.FullName));

        return bytes;
    }

    private static bool IsDirectory(string name) => name.EndsWith('/') || name.EndsWith('\\');

    private static string? Normalize(string fromFile, string path)
    {
        if (path.Length is 0 or > MaxPathLength || path[0] is '/' or '\\' || path.Contains(':') || path.Any(char.IsControl))
            return null;

        var segments = fromFile.Split('/').SkipLast(1).ToList();
        foreach (var segment in path.Replace('\\', '/').Split('/'))
        {
            if (segment is "" or ".")
                continue;

            if (segment == "..")
            {
                if (segments.Count == 0 || fromFile.Length == 0)
                    return null;

                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return segments.Count == 0 ? null : string.Join('/', segments);
    }
}
