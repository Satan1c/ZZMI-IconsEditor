namespace ZZMI.IconsEditor.Core;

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

        var bundled = new IconChoice(Bundled, null, true, active == Bundled, GetDefaultTexture(edit.Slot));
        var custom = edit.Catalog.Variants.Select(variant => CustomChoice(edit, variant, active));

        return [bundled, .. custom];
    }

    private IconChoice CustomChoice(ArtworkEdit edit, ArtworkVariant variant, string active)
    {
        var source = SourcePath(edit, variant);
        return new IconChoice(
            variant.Id, variant.Name, false, variant.Id == active, ArtworkPath(edit, variant.Id), source, source is null ? null : variant.Crop);
    }
}
