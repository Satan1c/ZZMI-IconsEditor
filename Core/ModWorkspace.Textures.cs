using System.Collections.Concurrent;
using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModWorkspace
{
    private string TexturePath(Slot slot) => _files.PathInside(ModLayout.Texture(slot));

    private string? LegacyTexturePath(Slot slot) =>
        slot.LegacyName is { } alias ? _files.PathInside(LegacyLayout.Png(alias)) : null;

    // Creates missing DDS files and replaces the PNGs earlier editors left in the assets folder.
    // A slot that cannot be rebuilt is reported and keeps its files, so one bad texture never blocks the rest.
    private Dictionary<string, byte[]?> TextureFiles(ModSwitches state, out IReadOnlyList<SlotIssue> issues)
    {
        var failed = new ConcurrentBag<SlotIssue>();
        var format = ReadDdsFormat();
        var rebuilt = Slots.AsParallel()
            .Select(slot => TryRebuildTexture(slot, state.IsEnabled(slot), format, failed))
            .OfType<ArtworkEdit>().ToArray();

        var updates = new Dictionary<string, byte[]?>();
        foreach (var edit in rebuilt)
            MergeUpdates(edit, updates);

        issues = [.. failed.OrderBy(issue => issue.Slot.Key, StringComparer.Ordinal)];
        return updates;
    }

    // A disabled slot is not in the ini, so it only matters while an old PNG still has to be converted.
    private bool NeedsTexture(Slot slot, bool enabled) =>
        System.IO.File.Exists(LegacyTexturePath(slot)) || (enabled && IsTextureStale(slot));

    private bool IsTextureStale(Slot slot)
    {
        var path = TexturePath(slot);
        if (!File.Exists(path) || !DdsWriter.IsCurrent(path, slot.Width, slot.Height))
            return true;

        if (slot.DefaultFile is null)
            return false;

        return File.GetLastWriteTimeUtc(ActiveTexturePath(slot)) > File.GetLastWriteTimeUtc(path);
    }

    private string ActiveTexturePath(Slot slot)
    {
        var metadata = _files.PathInside(ArtworkDirectory(slot), ModLayout.CatalogFile);
        if (File.Exists(metadata))
        {
            var edit = LoadArtwork(slot);
            if (edit.Catalog.Active != Bundled)
                return ArtworkPath(edit, edit.Catalog.Active);
        }

        return GetDefaultTexture(slot);
    }

    private ArtworkEdit? TryRebuildTexture(
        Slot slot, bool enabled, DdsFormat format, ConcurrentBag<SlotIssue> issues)
    {
        try
        {
            return NeedsTexture(slot, enabled) ? RebuildTexture(slot, format) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ModException or JsonException)
        {
            issues.Add(new(slot, error.Message));
            return null;
        }
    }

    // A legacy PNG means the original editor wrote the slot after any DDS, so it wins over the active variant.
    // That editor saves the variant PNG with the live one, so the catalog already agrees with it.
    private ArtworkEdit RebuildTexture(Slot slot, DdsFormat format)
    {
        var edit = LoadArtwork(slot);
        WriteCatalog(edit);

        var legacyPath = LegacyTexturePath(slot);
        var legacy = ReadOptional(legacyPath);
        var png = legacy ?? ReadArtwork(edit, edit.Catalog.Active);
        ValidateTexture(slot, png);
        edit.ActivePng = png;
        EncodeTexture(edit, format);

        if (legacy is not null && legacyPath is not null)
            edit.Updates[legacyPath] = null;

        return edit;
    }
}
