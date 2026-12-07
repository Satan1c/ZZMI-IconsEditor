using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

// Saving, activating and resetting the artwork variants a slot offers.
internal sealed partial class ModWorkspace
{
    internal ArtworkCatalog GetArtwork(Slot slot)
    {
        using var access = _files.Acquire();
        return LoadArtwork(KnownSlot(slot)).Catalog;
    }

    internal ArtworkCatalog CreateArtwork(Slot slot, string name, string? expected = null) =>
        EditArtwork(slot, expected, edit =>
        {
            var bytes = ReadArtwork(edit, edit.Catalog.Active);
            var id = AddVariant(edit, NameOf(name));
            StoreAndActivate(edit, id, bytes);
        });

    internal ArtworkCatalog ActivateArtwork(Slot slot, string id, string? expected = null) =>
        EditArtwork(slot, expected, edit => Activate(edit, id, ReadArtwork(edit, id)));

    internal ArtworkCatalog SaveArtwork(Slot slot, byte[] png, string? expected = null) =>
        SaveArtwork(slot, png, expected, DefaultCustomName);

    // The caller names a new variant (for example "Custom 2" in its language) from a number that is free in this slot.
    // With asNew the active custom variant is kept and the texture is stored as one more variant.
    // An upload keeps its original image for re-cropping.
    internal ArtworkCatalog SaveArtwork(
        Slot slot, byte[] png, string? expected, Func<int, string> customName, bool asNew = false, CropUpload? upload = null) =>
        EditArtwork(slot, expected, edit =>
        {
            ValidateTexture(edit.Slot, png);
            var id = asNew || edit.Catalog.Active == Bundled ? AddVariant(edit, NextCustomName(edit.Catalog, customName)) : edit.Catalog.Active;
            StoreAndActivate(edit, id, png);
            ReplaceSource(edit, id, upload);
        });

    internal void SaveArtworkBatch(IReadOnlyDictionary<Slot, byte[]> textures, string name, CropUpload? upload = null)
    {
        using var access = _files.Acquire();
        var variantName = NameOf(name);
        var edits = new List<ArtworkEdit>();
        foreach (var (requested, png) in textures)
        {
            var slot = KnownSlot(requested);
            ValidateTexture(slot, png);
            var edit = LoadArtwork(slot);
            var id = AddVariant(edit, variantName);

            StoreAndActivate(edit, id, png);
            if (upload is not null)
                ReplaceSource(edit, id, upload);

            WriteCatalog(edit);
            edits.Add(edit);
        }

        _files.Write(EncodedUpdates(edits));
    }

    internal RestoreResult ResetArtwork(IEnumerable<Slot> slots)
    {
        using var access = _files.Acquire();
        var edits = new List<ArtworkEdit>();
        var failures = new List<RestoreFailure>();
        var restored = 0;

        foreach (var requested in slots.DistinctBy(slot => slot.Key))
        {
            var slot = KnownSlot(requested);
            try
            {
                var edit = LoadArtwork(slot);
                if (slot.HasArtworkSource)
                    Activate(edit, Bundled, DefaultBytes(slot));
                else
                    Unconfigure(edit);
                WriteCatalog(edit);
                edits.Add(edit);
                restored++;
            }
            catch (Exception error) when (IssueFilter.IsExpected(error))
            {
                failures.Add(new(IssueText.From(error)));
            }
        }

        _files.Write(EncodedUpdates(edits));
        return new(restored, failures);
    }

    private sealed record ArtworkEdit(Slot Slot, string Directory, Dictionary<string, byte[]?> Updates)
    {
        internal ArtworkCatalog Catalog { get; set; } = new(Bundled, []);
        internal bool HasCatalog { get; set; }
        internal byte[]? ActivePng { get; set; }
    }

    private ArtworkCatalog EditArtwork(Slot requested, string? expected, Action<ArtworkEdit> change)
    {
        using var access = _files.Acquire();
        var edit = LoadArtwork(KnownSlot(requested));
        if (expected is not null && expected != edit.Catalog.Active)
            throw new ModException("artworkChanged", "The active artwork changed. Refresh the selection and try again.");

        change(edit);
        WriteCatalog(edit);
        if (edit.ActivePng is not null)
            EncodeTexture(edit, ReadDdsFormat());

        _files.Write(edit.Updates);
        return edit.Catalog;
    }

    private ArtworkEdit LoadArtwork(Slot slot)
    {
        var directory = ArtworkDirectory(slot);
        var edit = new ArtworkEdit(slot, directory, new());

        var metadata = _files.PathInside(directory, ModLayout.CatalogFile);
        edit.HasCatalog = File.Exists(metadata);
        if (edit.HasCatalog)
        {
            edit.Catalog = ReadJson(metadata, ModCompactJson.Default.ArtworkCatalog);
            ValidateCatalog(edit.Catalog);
        }
        else
        {
            ImportLegacyArtwork(edit);
        }

        return edit;
    }

    private string ArtworkDirectory(Slot slot)
    {
        var named = _files.PathInside(ModLayout.Variants(slot));
        if (!slot.IsNamed || slot.LegacyName is not { } alias || File.Exists(_files.PathInside(named, ModLayout.CatalogFile)))
            return named;

        var numbered = _files.PathInside(ModLayout.PreviousVariants(alias));
        return File.Exists(_files.PathInside(numbered, ModLayout.CatalogFile)) ? numbered : named;
    }

    private byte[] ReadArtwork(ArtworkEdit edit, string id)
    {
        if (id == Bundled)
            return edit.Slot.HasArtworkSource
                ? DefaultBytes(edit.Slot)
                : throw ModMessages.BundledArtworkMissing();

        var variant = FindVariant(edit.Catalog, id);
        var path = ArtworkPath(edit, variant.Id);
        return edit.Updates.GetValueOrDefault(path) ?? BoundedRead.ReadAllBytes(path, Crop.MaxImportBytes);
    }

    private byte[] DefaultBytes(Slot slot)
    {
        var bytes = BoundedRead.ReadAllBytes(GetDefaultTexture(slot), Crop.MaxImportBytes);
        ValidateTexture(slot, bytes);
        return bytes;
    }

    private void StoreAndActivate(ArtworkEdit edit, string id, byte[] bytes)
    {
        edit.Updates[ArtworkPath(edit, id)] = bytes;
        Activate(edit, id, bytes);
    }

    private void Activate(ArtworkEdit edit, string id, byte[] bytes)
    {
        ValidateTexture(edit.Slot, bytes);
        edit.Catalog = edit.Catalog with { Active = id };
        edit.ActivePng = bytes;
    }

    // A kind slot has no bundled default, so resetting it removes every variant and returns it to the
    // unconfigured state the kind tabs show: Active = Bundled with an empty variant list, and the
    // encoded texture dropped so no live icon remains. Same shape as deleting the last artwork.
    private void Unconfigure(ArtworkEdit edit)
    {
        foreach (var variant in edit.Catalog.Variants)
            DropSource(edit, variant);

        foreach (var variant in edit.Catalog.Variants)
            edit.Updates[ArtworkPath(edit, variant.Id)] = null;

        edit.Catalog = edit.Catalog with { Active = Bundled, Variants = [] };
        edit.ActivePng = null;
        edit.Updates[TexturePath(edit.Slot)] = null;
    }

    // Block compression dominates a batch, so the edits are encoded in parallel before one journaled write.
    private Dictionary<string, byte[]?> EncodedUpdates(List<ArtworkEdit> edits)
    {
        var format = ReadDdsFormat();
        Parallel.ForEach(edits, edit => EncodeTexture(edit, format));

        var updates = new Dictionary<string, byte[]?>();
        foreach (var edit in edits)
            MergeUpdates(edit, updates);

        return updates;
    }

    private void EncodeTexture(ArtworkEdit edit, DdsFormat format)
    {
        if (edit.ActivePng is { } png)
            edit.Updates[TexturePath(edit.Slot)] = DdsWriter.FromPng(png, format);
    }

    private void WriteCatalog(ArtworkEdit edit)
    {
        if (!edit.HasCatalog && edit.Catalog.Variants.Count == 0)
            return;

        var path = _files.PathInside(edit.Directory, ModLayout.CatalogFile);
        edit.Updates[path] = JsonSerializer.SerializeToUtf8Bytes(edit.Catalog, ModCompactJson.Default.ArtworkCatalog);
    }

    private string ArtworkPath(ArtworkEdit edit, string id) => _files.PathInside(edit.Directory, $"{id}.png");

    private static void MergeUpdates(ArtworkEdit edit, Dictionary<string, byte[]?> updates)
    {
        foreach (var (path, bytes) in edit.Updates)
            updates.Add(path, bytes);
    }

    private static byte[]? ReadOptional(string? path) =>
        path is not null && File.Exists(path) ? BoundedRead.ReadAllBytes(path, Crop.MaxImportBytes) : null;

    private static void ValidateTexture(Slot slot, ReadOnlySpan<byte> png)
    {
        // Kind slots accept the 2x render size next to the game reference size (Slot.AcceptsTextureSize);
        // the sizes the game contract keys on, named as the reference sizes.
        if (!PngChunks.ReadHeader(png, out var width, out var height) || !slot.AcceptsTextureSize(width, height))
            throw new ModException("textureSize", "Texture {slot} must be a {width} × {height} PNG.",
                ("slot", slot.Key), ("width", slot.Width), ("height", slot.Height));
    }
}
