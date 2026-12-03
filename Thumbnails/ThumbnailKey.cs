namespace ZZMI.IconsEditor.Thumbnails;

// The timestamp makes a rewritten file miss the cache even when nobody invalidated it.
internal readonly record struct ThumbnailKey(string Path, int Size, long Stamp)
{
    internal static ThumbnailKey? For(string path, int size)
    {
        var file = new FileInfo(path);
        return file.Exists ? new ThumbnailKey(path, size, file.LastWriteTimeUtc.Ticks) : null;
    }
}
