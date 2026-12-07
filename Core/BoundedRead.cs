namespace ZZMI.IconsEditor.Core;

// The single owner of "length metadata before bulk read" for app-folder and settings files:
// an over-cap file refuses before any allocation, so a swapped or hostile file never buffers.
// The image-import ceiling is NOT re-declared here; image sites pass Crop.MaxImportBytes directly.
internal static class BoundedRead
{
    // The journal is compact JSON of path pairs; a realistic one is kilobytes.
    internal const long MaxJournalBytes = 16 * ByteUnits.Megabyte;

    // Workspace JSON/INI/state files are app-generated and kilobyte-scale.
    internal const long MaxDataFileBytes = 16 * ByteUnits.Megabyte;

    // The dds-format marker content is 3-4 bytes.
    internal const long MaxMarkerBytes = 1 * ByteUnits.Kilobyte;

    // The theme settings content is a theme id.
    internal const long MaxThemeBytes = 1 * ByteUnits.Kilobyte;

    internal static void EnsureWithin(string path, long length, long limitBytes)
    {
        if (length > limitBytes)
            throw ModMessages.FileTooLarge(path, limitBytes);
    }

    // No default cap: every call site names the constant it gates against, keeping the caps greppable.
    internal static byte[] ReadAllBytes(string path, long limitBytes)
    {
        EnsureWithin(path, new FileInfo(path).Length, limitBytes);
        return File.ReadAllBytes(path);
    }

    internal static string ReadAllText(string path, long limitBytes)
    {
        EnsureWithin(path, new FileInfo(path).Length, limitBytes);
        return File.ReadAllText(path);
    }
}
