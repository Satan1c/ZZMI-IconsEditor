using System.Collections.Concurrent;
using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModWorkspace
{
    private string TexturePath(Slot slot) => _files.PathInside(ModLayout.Texture(slot));

    // Creates missing or stale DDS files.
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

    // A disabled slot is not in an ini, so its texture is not rebuilt.
    private bool NeedsTexture(Slot slot, bool enabled) => enabled && IsTextureStale(slot);

    private bool IsTextureStale(Slot slot)
    {
        var path = TexturePath(slot);
        // A kind slot's live texture carries the 2x render size, not the game reference dims:
        // read the actual PNG dimensions the DDS was encoded from, so a 2x texture is never flagged stale.
        var (width, height) = LiveTextureDimensions(slot);
        if (!File.Exists(path) || !DdsWriter.IsCurrent(path, width, height))
            return true;

        if (slot.DefaultFile is null)
            return false;

        return File.GetLastWriteTimeUtc(ActiveTexturePath(slot)) > File.GetLastWriteTimeUtc(path);
    }

    // The PNG dimensions the slot's live texture DDS was encoded from:
    // the active variant, or the bundled default.
    // The probe reads only the 24-byte header (the DefaultIcons model) so an oversized file never buffers.
    // A missing or header-less PNG falls back to the game reference dims, the previous behaviour.
    private (int Width, int Height) LiveTextureDimensions(Slot slot)
    {
        var path = ActiveTexturePath(slot);
        if (!File.Exists(path) || !PngChunks.ReadHeaderFile(path, out var width, out var height))
            return (slot.Width, slot.Height);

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

    private ArtworkEdit RebuildTexture(Slot slot, DdsFormat format)
    {
        var edit = LoadArtwork(slot);
        WriteCatalog(edit);

        var png = ReadArtwork(edit, edit.Catalog.Active);
        ValidateTexture(slot, png);
        edit.ActivePng = png;
        EncodeTexture(edit, format);

        return edit;
    }
}
