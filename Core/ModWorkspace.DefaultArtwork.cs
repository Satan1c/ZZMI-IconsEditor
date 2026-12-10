using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModWorkspace
{
    private bool NeedsDefaultRender(Slot slot, string path)
    {
        if (slot.Kind == IconKind.Menu)
            return false;

        var source = GetDefaultSource(slot);
        var (width, height) = slot.RenderSize;
        return !File.Exists(source) || !File.Exists(path) ||
            File.GetLastWriteTimeUtc(source) > File.GetLastWriteTimeUtc(path) ||
            !PngChunks.ReadHeaderFile(path, out var renderedWidth, out var renderedHeight) ||
            (renderedWidth, renderedHeight) != (width, height);
    }

    private byte[] DefaultBytes(ArtworkEdit edit)
    {
        var slot = edit.Slot;
        var path = GetDefaultTexture(slot);
        PrepareDefaultRender(edit, path);

        var bytes = edit.Updates.GetValueOrDefault(path) ?? BoundedRead.ReadAllBytes(path, Crop.MaxImportBytes);
        ValidateTexture(slot, bytes);
        return bytes;
    }

    private void PrepareDefaultRender(ArtworkEdit edit, string path)
    {
        var slot = edit.Slot;
        if (!NeedsDefaultRender(slot, path))
            return;

        var (width, height) = slot.RenderSize;
        Crop.EnsureWithinPixelLimit(width, height);
        using var source = Crop.LoadUpright(GetDefaultSource(slot), gameOriented: true, import: true);
        using var mask = IconMask.Load(slot);
        // The source is already framed. Scale the whole canvas, including the padding of legacy wide rectangles.
        edit.Updates[path] = Crop.Render(source, mask, width, height, SKRect.Create(width, height), gameOrientation: true);
    }
}
