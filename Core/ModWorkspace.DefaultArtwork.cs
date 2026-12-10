using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModWorkspace
{
    private bool NeedsDefaultRender(Slot slot, string path)
    {
        if (slot.Kind == IconKind.Menu && slot.FullSource is null)
            return false;

        var source = GetDefaultSource(slot);
        var (width, height) = slot.RenderSize;
        if (!File.Exists(source) || !File.Exists(path))
            return true;

        var renderedAt = File.GetLastWriteTimeUtc(path);
        return File.GetLastWriteTimeUtc(source) > renderedAt ||
            (slot.FullSource is not null && File.GetLastWriteTimeUtc(_files.PathInside(ModLayout.PortraitManifest)) > renderedAt) ||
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
        var preCropped = slot.FullSource is null;
        using var source = Crop.LoadUpright(GetDefaultSource(slot), gameOriented: preCropped, import: true);
        using var mask = IconMask.Load(slot);
        if (preCropped)
        {
            // Preserve the whole canvas, including the padding of legacy wide rectangles.
            edit.Updates[path] = Crop.Render(source, mask, width, height, SKRect.Create(width, height), gameOrientation: true);
            return;
        }

        var framing = Framing.FromCrop(source, slot).Fit(source.Width, source.Height, width, height, partial: false);
        edit.Updates[path] = Crop.Render(source, mask, width, height, framing, gameOrientation: true);
    }
}
