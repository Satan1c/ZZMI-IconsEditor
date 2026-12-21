namespace ZZMI.IconsEditor.Core;

// The thumbnail-strip choices: the bundled default first, then the custom variants.
internal sealed partial class ModWorkspace
{
    // Writes the slot's bundled default icon when it is missing or older than its source.
    // Call it before GetIconChoices to have the bundled choice's image on disk.
    internal void EnsureDefaultIcon(Slot slot)
    {
        using var access = _files.Acquire();
        var edit = LoadArtwork(KnownSlot(slot));

        try
        {
            PrepareDefaultRender(edit, GetDefaultTexture(edit.Slot));
        }
        catch (Exception error) when (IssueFilter.IsExpected(error))
        {
            // An unreadable bundled source must not hide the custom artwork choices.
        }

        _files.Write(edit.Updates);
    }

    // The bundled default comes first, then the custom variants in catalog order; it only reads.
    // Activate any choice with ActivateArtwork.
    internal IReadOnlyList<IconChoice> GetIconChoices(Slot slot)
    {
        using var access = _files.Acquire();
        var edit = LoadArtwork(KnownSlot(slot));
        var active = edit.Catalog.Active;

        var path = GetDefaultTexture(edit.Slot);
        var bundled = new IconChoice(Bundled, null, true, active == Bundled, path);
        var custom = edit.Catalog.Variants.Select(variant => CustomChoice(edit, variant, active)).ToArray();

        return [bundled, .. custom];
    }

    private IconChoice CustomChoice(ArtworkEdit edit, ArtworkVariant variant, string active)
    {
        var source = SourcePath(edit, variant);
        return new IconChoice(
            variant.Id, variant.Name, false, variant.Id == active, ArtworkPath(edit, variant.Id), source, source is null ? null : variant.Crop);
    }
}
