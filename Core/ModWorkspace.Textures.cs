using System.Collections.Concurrent;
using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModWorkspace
{
    private string TexturePath(Slot slot) => _files.PathInside(ModLayout.Texture(slot));

    internal bool HasGameTexture(Slot slot) => File.Exists(TexturePath(KnownSlot(slot)));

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
        var source = ActiveTexturePath(slot);
        if (source == GetDefaultTexture(slot) && NeedsDefaultRender(slot, source))
            return true;

        // Shape crops can differ from the roster dimensions, so check the actual PNG dimensions.
        var (width, height) = LiveTextureDimensions(slot, source);
        if (!File.Exists(path) || !DdsWriter.IsCurrent(path, width, height))
            return true;

        if (slot.DefaultFile is null)
            return false;

        return File.GetLastWriteTimeUtc(source) > File.GetLastWriteTimeUtc(path);
    }

    // The PNG dimensions the slot's live texture DDS was encoded from:
    // the active variant, or the bundled default.
    // The probe reads only the 24-byte header (the DefaultIcons model) so an oversized file never buffers.
    // A missing or header-less PNG falls back to the game reference dims, the previous behaviour.
    private static (int Width, int Height) LiveTextureDimensions(Slot slot, string path)
    {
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
        ArtworkEdit? edit = null;
        try
        {
            if (NeedsTexture(slot, enabled))
                edit = RebuildTexture(slot, format);

            if (slot is { Kind: IconKind.Menu, FullSource: not null })
            {
                var path = GetDefaultTexture(slot);
                if (edit?.Updates.ContainsKey(path) != true && NeedsDefaultRender(slot, path))
                {
                    edit ??= LoadArtwork(slot);
                    PrepareDefaultRender(edit, path);
                }
            }
        }
        catch (Exception error) when (IssueFilter.IsExpected(error))
        {
            // An unavailable bundled portrait must not omit a successfully rebuilt custom DDS from the ini.
            if (edit?.ActivePng is null)
                issues.Add(new(slot, IssueText.From(error)));
        }

        return edit;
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
