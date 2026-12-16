using Avalonia.Controls;

namespace ZZMI.IconsEditor.Thumbnails;

// Shows a cached thumbnail at once, or loads it and swaps it in; the owner's background is the placeholder.
internal sealed class ThumbnailImage : Image
{
    private (string? Path, int Size, bool GameOriented) shown;

    protected override Type StyleKeyOverride => typeof(Image);

    internal void Show(ThumbnailCache cache, string? path, int size, bool gameOriented = true)
    {
        shown = (path, size, gameOriented);
        Source = null;
        if (path is null)
            return;

        if (cache.TryGet(path, size, gameOriented) is { } ready)
            Source = ready;
        else
            _ = Load(cache, path, size, gameOriented);
    }

    private async Task Load(ThumbnailCache cache, string path, int size, bool gameOriented)
    {
        var bitmap = await cache.LoadAsync(path, size, gameOriented);
        if (shown == (path, size, gameOriented))
            Source = bitmap;
    }
}
