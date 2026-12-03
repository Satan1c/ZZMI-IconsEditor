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

    // Set when this open converted an older folder layout; UnknownFiles are the files it left where they were.
    internal bool Converted { get; private set; }
    internal IReadOnlyList<string> UnknownFiles { get; private set; } = [];

    internal static ModWorkspace Open(string root, SlotTable? table = null)
    {
        var files = new ModFiles(root);
        if (ModLayout.Detect(files.Root) == ModKind.None)
            throw new ModException("notAMod", "No default portraits were found in the app folder.");

        using var access = files.Acquire();
        var legacy = ModLayout.Detect(files.Root) == ModKind.Legacy;
        if (legacy)
            RecoverLegacyJournal(files);

        table ??= SlotTable.Discover(files, legacy);
        LegacyDefaults.MoveFlatFiles(files, table.FlatDefaults);

        var workspace = new ModWorkspace(files, table);

        if (legacy)
            workspace.ConvertLegacy();
        else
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

    internal string GetDefaultTexture(Slot slot)
    {
        var actual = KnownSlot(slot);
        return _files.PathInside(ModLayout.Default(actual));
    }

    internal string? GetFullImage(Agent agent)
    {
        if (!Agents.Any(candidate => candidate.Id == agent.Id))
            throw new ArgumentException("Unknown agent.", nameof(agent));

        var source = agent.Id switch
        {
            PyroisMale => _files.PathInside(ModLayout.Source("pyrois.png")),
            PyroisFemale => _files.PathInside(ModLayout.Source("variants", "pyrois", "female.png")),
            _ => _files.PathInside(ModLayout.Source($"{agent.Id}.png"))
        };

        return System.IO.File.Exists(source) ? source : null;
    }

    private Slot KnownSlot(Slot slot) => _slots.TryGetValue(slot.Key, out var actual)
        ? actual
        : throw new ArgumentException("Unknown texture slot.", nameof(slot));

    private static T ReadJson<T>(string path, JsonTypeInfo<T> type)
    {
        using var stream = System.IO.File.OpenRead(path);
        return JsonSerializer.Deserialize(stream, type) ?? throw new InvalidDataException($"Empty JSON: {path}");
    }
}
