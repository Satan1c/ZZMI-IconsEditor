using Avalonia.Controls;

namespace ZZMI.IconsEditor.Thumbnails;

// Shows a cached thumbnail at once, or loads it and swaps it in; the owner's background is the placeholder.
internal sealed class ThumbnailImage : Image
{
    private string? shown;

    protected override Type StyleKeyOverride => typeof(Image);

    internal void Show(ThumbnailCache cache, string? path, int size)
    {
        shown = path;
        Source = null;
        if (path is null)
            return;

        if (cache.TryGet(path, size) is { } ready)
            Source = ready;
        else
            _ = Load(cache, path, size);
    }

    private async Task Load(ThumbnailCache cache, string path, int size)
    {
        var bitmap = await cache.LoadAsync(path, size);
        if (shown == path)
            Source = bitmap;
    }
}
