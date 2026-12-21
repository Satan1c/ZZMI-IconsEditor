using Avalonia.Media.Imaging;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Thumbnails;

// Decoding and downscaling run off the UI thread; the Bitmap is built where the caller awaits, on the UI thread.
// Every member must be called from the UI thread.
internal sealed class ThumbnailCache
{
    private const int Capacity = 512;

    private readonly OrderedDictionary<ThumbnailKey, Bitmap> ready = [];
    private readonly Dictionary<ThumbnailKey, Task<Bitmap?>> loading = [];

    internal Bitmap? TryGet(string path, int size, bool gameOriented = true) =>
        ThumbnailKey.For(path, size, gameOriented) is { } key && ready.TryGetValue(key, out var bitmap) ? bitmap : null;

    internal Task<Bitmap?> LoadAsync(string path, int size, bool gameOriented = true)
    {
        if (ThumbnailKey.For(path, size, gameOriented) is not { } key)
            return Task.FromResult<Bitmap?>(null);

        if (ready.TryGetValue(key, out var bitmap))
            return Task.FromResult<Bitmap?>(bitmap);

        if (!loading.TryGetValue(key, out var pending))
            loading[key] = pending = Decode(key);

        return pending;
    }

    // Bitmaps are never disposed, here or on eviction: a ThumbnailImage may still show one, and the cache cannot see that.
    // The GC releases a bitmap with its last reference.
    internal void Invalidate(IEnumerable<string> paths)
    {
        var stale = paths.ToHashSet(StringComparer.Ordinal);
        foreach (var key in ready.Keys.Where(key => stale.Contains(key.Path)).ToArray())
            ready.Remove(key);
    }

    private async Task<Bitmap?> Decode(ThumbnailKey key)
    {
        try
        {
            var png = await Task.Run(() => Crop.Upright(key.Path, key.Size, key.GameOriented));
            using var stream = new MemoryStream(png);
            var bitmap = new Bitmap(stream);
            Store(key, bitmap);
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ModException)
        {
            // A thumbnail only decorates: the placeholder stays, and the operation that needs the file reports the real error.
            return null;
        }
        finally
        {
            loading.Remove(key);
        }
    }

    private void Store(ThumbnailKey key, Bitmap bitmap)
    {
        if (ready.Count >= Capacity)
            ready.RemoveAt(0);

        ready[key] = bitmap;
    }
}
