using System.Collections.Concurrent;
using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

// Rebuilding each enabled slot's DDS from its active artwork and converting legacy PNGs.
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
    // A kind slot starts unconfigured (no bundled default, no artwork); rebuilding it then has nothing to
    // read and would report a bogus failure for every roster row. Once artwork is saved it is configured
    // like any slot, so the staleness rebuild resumes. Keyed on the catalog state, not the slot's kind or
    // bundled source: fixture-built and menu slots alike keep the staleness rebuild.
    private bool NeedsTexture(Slot slot, bool enabled) =>
        File.Exists(LegacyTexturePath(slot)) || (enabled && !IsUnconfiguredKindSlot(slot) && IsTextureStale(slot));

    // No bundled default and no saved artwork: the unconfigured state a kind slot starts in and returns to
    // when its last artwork is deleted. It has no texture to build and nothing to list in the ini.
    private bool IsUnconfiguredKindSlot(Slot slot)
    {
        if (slot.HasArtworkSource)
            return false;

        var metadata = _files.PathInside(ArtworkDirectory(slot), ModLayout.CatalogFile);
        if (!File.Exists(metadata))
            return true;

        var catalog = ReadJson(metadata, ModCompactJson.Default.ArtworkCatalog);
        return catalog.Active == Bundled && catalog.Variants.Count == 0;
    }

    private bool IsTextureStale(Slot slot)
    {
        var path = TexturePath(slot);
        // A kind slot's live texture carries the 2x render size, not the game reference dims: read
        // the actual PNG dimensions the DDS was encoded from, so a 2x texture is never flagged stale.
        var (width, height) = LiveTextureDimensions(slot, slot.Width, slot.Height);
        if (!File.Exists(path) || !DdsWriter.IsCurrent(path, width, height))
            return true;

        if (slot.DefaultFile is null)
            return false;

        return File.GetLastWriteTimeUtc(ActiveTexturePath(slot)) > File.GetLastWriteTimeUtc(path);
    }

    // The PNG dimensions the slot's live texture DDS was encoded from: the active variant, or the
    // bundled default. The probe reads only the 24-byte header (the DefaultIcons model) so an
    // oversized file never buffers. A missing or header-less PNG falls back to the game reference
    // dims, the previous behaviour.
    private (int Width, int Height) LiveTextureDimensions(Slot slot, int fallbackWidth, int fallbackHeight)
    {
        var path = ActiveTexturePath(slot);
        if (!File.Exists(path) || !PngChunks.ReadHeaderFile(path, out var width, out var height))
            return (fallbackWidth, fallbackHeight);

        return (width, height);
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
        catch (Exception error) when (IssueFilter.IsExpected(error))
        {
            issues.Add(new(slot, IssueText.From(error)));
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
