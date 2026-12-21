using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ZZMI.IconsEditor.Core;

// Edits the existing mod in place and preserves the formats used by Clean Icon Editor Lite.
internal sealed partial class ModWorkspace
{
    internal const string PyroisMale = "pyrois-male";
    internal const string PyroisFemale = "pyrois-female";
    private readonly Dictionary<string, Slot> _slots;
    private readonly ModFiles _files;

    private ModWorkspace(ModFiles files, SlotTable table)
    {
        _files = files;
        Agents = table.Agents;
        Slots = table.Slots;
        _slots = Slots.ToDictionary(slot => slot.Key, StringComparer.Ordinal);
    }

    internal string Root => _files.Root;
    internal IReadOnlyList<Agent> Agents { get; }
    internal IReadOnlyList<Slot> Slots { get; }

    // Slots whose texture could not be converted by the latest open or switch change; their files are left as they were.
    internal IReadOnlyList<SlotIssue> MigrationIssues { get; private set; } = [];

    internal static ModWorkspace Open(string root, SlotTable? table = null, Action<IssueText>? notice = null)
    {
        var files = new ModFiles(root) { Notice = notice };
        if (!ModLayout.IsMod(files.Root))
            throw ModMessages.NotAMod();

        using var access = files.Acquire();
        table ??= SlotTable.Discover(files);

        var workspace = new ModWorkspace(files, table);
        workspace.SyncStateFiles();

        return workspace;
    }

    // The editor-side PNG behind the live DDS: the active variant, or the bundled default.
    internal string GetLiveTexture(Slot slot)
    {
        using var access = _files.Acquire();
        var edit = LoadArtwork(KnownSlot(slot));
        return edit.Catalog.Active == Bundled ? GetDefaultTexture(slot) : ArtworkPath(edit, edit.Catalog.Active);
    }

    // TryGetLiveTexture holds no lock, so it may read mid-write; a per-card lock retry would freeze the window.
    internal string TryGetLiveTexture(Slot slot)
    {
        var edit = LoadArtwork(KnownSlot(slot));
        return edit.Catalog.Active == Bundled ? GetDefaultTexture(slot) : ArtworkPath(edit, edit.Catalog.Active);
    }

    internal string GetDefaultTexture(Slot slot)
    {
        var actual = KnownSlot(slot);
        return actual.Kind == IconKind.Menu && actual.FullSource is null
            ? GetDefaultSource(actual)
            : _files.PathInside(ModLayout.RenderedDefault(actual));
    }

    internal string GetDefaultSource(Slot slot)
    {
        var actual = KnownSlot(slot);
        return actual.FullSource is { } source
            ? PortraitPack.SourcePath(_files, source)
            : _files.PathInside(ModLayout.Default(actual));
    }

    internal bool HasProfileAvatars() => Agents.Any(agent => GetProfileAvatar(agent) is not null);

    internal string? GetProfileAvatar(Agent agent)
    {
        var path = _files.PathInside(ModLayout.ProfileAvatar(agent));
        return File.Exists(path) ? path : null;
    }

    internal string? GetFullImage(Agent agent)
    {
        if (!Agents.Any(candidate => candidate.Id == agent.Id))
            throw ModMessages.UnknownAgent();

        string[] parts = agent.Id switch
        {
            PyroisMale => ["pyrois.png"],
            PyroisFemale => ["variants", "pyrois", "female.png"],
            _ => [$"{agent.Id}.png"]
        };

        var path = _files.PathInside(ModLayout.Source(parts));
        return File.Exists(path) ? path : null;
    }

    private Slot KnownSlot(Slot slot) => _slots.TryGetValue(slot.Key, out var actual)
        ? actual
        : throw new ModException("unknownSlot", "Unknown texture slot.", ("slot", slot.Key));

    private static T ReadJson<T>(string path, JsonTypeInfo<T> type)
    {
        return JsonSerializer.Deserialize(BoundedRead.ReadAllBytes(path, BoundedRead.MaxDataFileBytes), type)
            ?? throw new ModException("fileEmptyJson", "Empty JSON: {path}", ("path", path));
    }
}
