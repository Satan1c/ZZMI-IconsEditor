namespace ZZMI.IconsEditor.Core;

// Variant catalog: names, ids and the import of a legacy editor's PNGs.
internal sealed partial class ModWorkspace
{
    internal const string Bundled = "bundled";
    internal const int MaxNameLength = 64;

    // Ids and stored names of the variants made from a legacy editor's live and parked PNGs.
    // They are ordinary catalog variants, so GetIconChoices lists them like any custom one;
    // the UI localizes their label only while the name is still the stored one.
    internal const string PreviousVariant = "previous";
    internal const string ParkedVariant = "parked";
    internal const string PreviousVariantName = "Existing edit";
    internal const string ParkedVariantName = "Saved edit";

    internal ArtworkCatalog RenameArtwork(Slot slot, string id, string name, string? expected = null) =>
        EditArtwork(slot, expected, edit =>
        {
            var variant = FindVariant(edit.Catalog, id);
            edit.Catalog.Variants[edit.Catalog.Variants.IndexOf(variant)] = variant with
            {
                Name = NameOf(name),
                Renamed = variant.Renamed || id == PreviousVariant
            };
        });

    internal ArtworkCatalog DeleteArtwork(Slot slot, string id, string? expected = null) =>
        EditArtwork(slot, expected, edit =>
        {
            var variant = FindVariant(edit.Catalog, id);
            edit.Catalog.Variants.Remove(variant);
            DropSource(edit, variant);

            // Persist an empty catalog after deleting the last legacy edit.
            edit.HasCatalog = true;
            edit.Updates[ArtworkPath(edit, id)] = null;
            if (edit.Catalog.Active == id)
            {
                // A kind slot has no bundled default to fall back to; deleting its last artwork returns it
                // to the unconfigured state. The catalog lands on Active = Bundled with no variants, because
                // ValidateCatalog rejects a catalog whose Active names a deleted variant, and the texture it
                // encoded is removed so the slot has no live icon until new artwork is saved.
                if (edit.Slot.HasArtworkSource)
                    Activate(edit, Bundled, DefaultBytes(edit.Slot));
                else
                {
                    edit.Catalog = edit.Catalog with { Active = Bundled };
                    edit.Updates[TexturePath(edit.Slot)] = null;
                }
            }
        });

    private void ImportLegacyArtwork(ArtworkEdit edit)
    {
        var slot = edit.Slot;

        // Kind slots have no bundled default: their first artwork is user-supplied, so there is nothing to import.
        var bundled = slot.HasArtworkSource ? DefaultBytes(slot) : [];

        var previous = ReadOptional(LegacyTexturePath(slot));
        var parked = ReadOptional(_files.PathInside(ModLayout.Parked(slot)));
        if (parked is null && slot.IsNamed && slot.LegacyName is { } alias)
            parked = ReadOptional(_files.PathInside(ModLayout.PreviousParked(alias)));

        if (ImportLegacyVariant(edit, previous, bundled, PreviousVariant, PreviousVariantName))
            edit.Catalog = edit.Catalog with { Active = PreviousVariant };

        if (parked is not null && (previous is null || !parked.AsSpan().SequenceEqual(previous)))
            ImportLegacyVariant(edit, parked, bundled, ParkedVariant, ParkedVariantName);
    }

    private bool ImportLegacyVariant(ArtworkEdit edit, byte[]? bytes, byte[] bundled, string id, string name)
    {
        if (bytes is null || bytes.AsSpan().SequenceEqual(bundled))
            return false;

        edit.Catalog.Variants.Add(new(id, name));
        edit.Updates[ArtworkPath(edit, id)] = bytes;
        return true;
    }

    private static void ValidateCatalog(ArtworkCatalog catalog)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (catalog.Variants.Any(variant =>
                variant is null || variant.Id == Bundled || !ValidArtworkId(variant.Id) || !ids.Add(variant.Id)) ||
            (catalog.Active != Bundled && !ids.Contains(catalog.Active)))
            throw new ModException("artworkCatalogInvalid", "The artwork catalog has invalid or duplicate variant IDs.");
    }

    private static ArtworkVariant FindVariant(ArtworkCatalog catalog, string id) =>
        catalog.Variants.FirstOrDefault(variant => variant.Id == id)
        ?? throw new ModException("unknownVariant", "Unknown artwork variant.", ("id", id));

    private static string AddVariant(ArtworkEdit edit, string name)
    {
        var id = Guid.NewGuid().ToString("N");
        edit.Catalog.Variants.Add(new(id, name));
        return id;
    }

    private static string DefaultCustomName(int number) => $"Custom {number}";

    private static string NextCustomName(ArtworkCatalog catalog, Func<int, string> customName)
    {
        var names = catalog.Variants.Select(variant => variant.Name).ToHashSet(StringComparer.Ordinal);
        var number = 1;
        while (names.Contains(customName(number)))
            number++;

        return customName(number);
    }

    private static string NameOf(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length is > 0 and <= MaxNameLength
            ? trimmed
            : throw new ModException(
                "artworkNameLength", $"Artwork names must contain 1 to {MaxNameLength} characters.", ("limit", MaxNameLength));
    }

    private static bool ValidArtworkId(string id) => id.Length > 0 && id.All(char.IsAsciiLetterOrDigit);
}
