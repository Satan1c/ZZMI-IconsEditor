namespace ZZMI.IconsEditor.Core;

// The thumbnail-strip choices: the bundled default first, then the custom variants.
internal sealed partial class ModWorkspace
{
    // The bundled default comes first, then the custom variants in catalog order.
    // Variants imported from a legacy editor ("previous", "parked") are listed as normal choices:
    // they have real PNGs and are activated, renamed and deleted like any other. Activate any choice with ActivateArtwork.
    internal IReadOnlyList<IconChoice> GetIconChoices(Slot slot)
    {
        using var access = _files.Acquire();
        var edit = LoadArtwork(KnownSlot(slot));
        var active = edit.Catalog.Active;

        // A kind slot with no bundled default lists only its custom variants; the UI shows the
        // unconfigured caption while the list is empty.
        var bundled = edit.Slot.HasArtworkSource
            ? new IconChoice(Bundled, null, true, active == Bundled, GetDefaultTexture(edit.Slot))
            : null;
        var custom = edit.Catalog.Variants.Select(variant => CustomChoice(edit, variant, active)).ToArray();

        return bundled is null ? custom : [bundled, .. custom];
    }

    private IconChoice CustomChoice(ArtworkEdit edit, ArtworkVariant variant, string active)
    {
        var source = SourcePath(edit, variant);
        return new IconChoice(
            variant.Id, variant.Name, false, variant.Id == active, ArtworkPath(edit, variant.Id), source, source is null ? null : variant.Crop);
    }
}
