using Avalonia.Controls;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Thumbnails;

// Shows a cached thumbnail at once, or loads it and swaps it in; the owner's background is the placeholder.
internal sealed class ThumbnailImage : Image
{
    private string? shown;

    protected override Type StyleKeyOverride => typeof(Image);

    internal void Show(ThumbnailCache cache, string? path, int size, IconKind kind)
    {
        shown = path;
        Source = null;
        if (path is null)
            return;

        if (cache.TryGet(path, size, kind) is { } ready)
            Source = ready;
        else
            _ = Load(cache, path, size, kind);
    }

    private async Task Load(ThumbnailCache cache, string path, int size, IconKind kind)
    {
        var bitmap = await cache.LoadAsync(path, size, kind);
        if (shown == path)
            Source = bitmap;
    }
}
