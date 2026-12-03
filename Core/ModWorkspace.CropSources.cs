namespace ZZMI.IconsEditor.Core;

// Originals of uploaded images, kept so a custom icon can be re-cropped later.
// editor/sources already holds each agent's full image (<agent>.png, variants/...), so uploads live in custom/.
internal sealed partial class ModWorkspace
{
    internal ArtworkCatalog RecropArtwork(Slot slot, string id, byte[] png, Framing framing, bool partial, string? expected = null) =>
        EditArtwork(slot, expected, edit =>
        {
            ValidateTexture(edit.Slot, png);
            var variant = FindVariant(edit.Catalog, id);
            if (SourcePath(edit, variant) is null || variant.Crop is not { } crop)
                throw new ModException("cropSourceMissing", "This artwork has no stored source image to re-crop.");

            SetCrop(edit, variant, crop with { Zoom = framing.Zoom, X = framing.X, Y = framing.Y, Partial = partial });
            edit.Updates[ArtworkPath(edit, id)] = png;
            if (edit.Catalog.Active == id)
                edit.ActivePng = png;
        });

    // A null upload clears the crop: the variant's texture no longer comes from its stored original.
    private void ReplaceSource(ArtworkEdit edit, string id, CropUpload? upload)
    {
        var variant = FindVariant(edit.Catalog, id);
        DropSource(edit, variant);
        if (upload is null)
        {
            SetCrop(edit, variant, null);
            return;
        }

        var path = _files.PathInside(SourceDirectory(edit.Slot), id + Crop.SourceExtension(upload.Original));
        edit.Updates[path] = upload.Original;
        var crop = new CropParams(RelativePath(path), upload.Framing.Zoom, upload.Framing.X, upload.Framing.Y, upload.Partial);
        SetCrop(edit, variant, crop);
    }

    private void DropSource(ArtworkEdit edit, ArtworkVariant variant)
    {
        if (SourcePath(edit, variant) is { } path)
            edit.Updates[path] = null;
    }

    // The catalog is user-editable, so a recorded path only counts when it is this variant's own file in this slot's folder.
    private string? SourcePath(ArtworkEdit edit, ArtworkVariant variant)
    {
        if (variant.Crop is not { } crop)
            return null;

        var path = _files.PathInside(crop.Source.Split('/'));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (Path.GetFileNameWithoutExtension(path) != variant.Id || !File.Exists(path))
            return null;

        var directory = Path.GetDirectoryName(path);
        var slot = edit.Slot;
        if (string.Equals(directory, SourceDirectory(slot), comparison))
            return path;

        if (slot.IsNamed && slot.LegacyName is { } alias &&
            string.Equals(directory, _files.PathInside(ModLayout.PreviousCustomSources(alias)), comparison))
        {
            return path;
        }

        return null;
    }

    private string SourceDirectory(Slot slot) => _files.PathInside(ModLayout.CustomSources(slot));

    private string RelativePath(string path) => Path.GetRelativePath(_files.Root, path).Replace(Path.DirectorySeparatorChar, '/');

    private static void SetCrop(ArtworkEdit edit, ArtworkVariant variant, CropParams? crop) =>
        edit.Catalog.Variants[edit.Catalog.Variants.IndexOf(variant)] = variant with { Crop = crop };
}
