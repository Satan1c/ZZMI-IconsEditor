using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

// The switches: which slots are on, and the ini and state files they regenerate.
internal sealed partial class ModWorkspace
{
    private const int CurrentSwitchSchema = 11;
    private const int LastSinglePyroisSchema = 3;
    private const string LegacyPyrois = "pyrois";

    internal ModSwitches GetSwitches()
    {
        using var access = _files.Acquire();
        return LoadSwitches();
    }

    internal ModSwitches SetIcons(bool enabled) => UpdateSwitches(state => state.Icons = enabled);

    internal ModSwitches SetCharacter(string agentId, bool enabled) => UpdateSwitches(state =>
    {
        if (!state.Characters.ContainsKey(agentId))
            throw ModMessages.UnknownAgent();

        state.Characters[agentId] = enabled;
        if (IsPyrois(agentId) && enabled)
            DisablePyrois(state, OtherPyrois(agentId));

        if (enabled || IsPyrois(agentId))
            SetAgentSlots(state, agentId, enabled);
    });

    internal ModSwitches SetSlot(Slot slot, bool enabled) => UpdateSwitches(state =>
    {
        var actual = KnownSlot(slot);
        state.Slots[actual.Key] = enabled;

        if (!enabled)
            return;

        state.Characters[actual.AgentId] = true;
        if (IsPyrois(actual.AgentId))
            DisablePyrois(state, OtherPyrois(actual.AgentId));
    });

    private ModSwitches LoadSwitches()
    {
        var state = new ModSwitches(
            CurrentSwitchSchema,
            Agents.ToDictionary(agent => agent.Id, _ => true, StringComparer.OrdinalIgnoreCase),
            true,
            Slots.ToDictionary(slot => slot.Key, _ => true, StringComparer.OrdinalIgnoreCase));

        var path = SavedStatePath();
        if (File.Exists(path))
            MergeSavedSwitches(state, ReadJson(path, ModJson.Default.SavedSwitches));

        NormalizePyrois(state);
        return state;
    }

    // A legacy mod keeps its state in mod_state.json until its conversion writes the new file.
    private string SavedStatePath()
    {
        var current = _files.PathInside(ModLayout.State);
        return File.Exists(current) ? current : _files.PathInside(LegacyLayout.StateFile);
    }

    private static bool? SavedSlot(SavedSwitches saved, Slot slot)
    {
        var slots = saved.Slots;
        if (slots is null)
            return null;

        if (slots.TryGetValue(slot.Key, out var value))
            return value;

        if (slot.LegacyName is { } alias &&
            (slots.TryGetValue(alias, out value) || slots.TryGetValue(LegacyLayout.SlotKey(alias), out value)))
        {
            return value;
        }

        return null;
    }

    private void MergeSavedSwitches(ModSwitches state, SavedSwitches saved)
    {
        if (saved.SchemaVersion is < 1 or > CurrentSwitchSchema)
            throw new ModException("switchSchemaUnsupported", "Unsupported switch state schema: {schemaVersion}",
                ("schemaVersion", saved.SchemaVersion));

        var oldPyrois = saved.SchemaVersion <= LastSinglePyroisSchema;
        if (saved.Characters is not null)
        {
            foreach (var (id, value) in saved.Characters)
            {
                if (oldPyrois && id == LegacyPyrois)
                    continue;

                if (oldPyrois && IsPyrois(id))
                    throw new ModException("unknownSwitchAgent", "Unknown agent in the switch state: {id}", ("id", id));

                if (state.Characters.ContainsKey(id))
                    state.Characters[id] = value;
            }
        }

        MergeIcons(state, saved);

        foreach (var slot in Slots)
        {
            if (SavedSlot(saved, slot) is { } value)
                state.Slots[slot.Key] = value;
        }

        if (oldPyrois)
            MigratePyrois(state, saved);
    }

    private static void MergeIcons(ModSwitches state, SavedSwitches saved)
    {
        if (saved.Icons is { } icons)
            state.Icons = icons;

        foreach (var (category, value) in saved.Categories ?? [])
        {
            if (IsRemovedCategory(category))
                continue;

            if (category != LegacyLayout.Category)
                throw new ModException("unknownSwitchCategory", "Unknown category in the switch state: {category}",
                    ("category", category));

            state.Icons = value;
        }
    }

    private void MigratePyrois(ModSwitches state, SavedSwitches saved)
    {
        DisablePyrois(state, PyroisMale);
        DisablePyrois(state, PyroisFemale);
        if (saved.Characters?.GetValueOrDefault(LegacyPyrois, true) == false)
            return;

        var preferred = saved.DefaultVariants?.GetValueOrDefault(LegacyPyrois) == "female" ? PyroisFemale : PyroisMale;
        if (!state.Characters.ContainsKey(preferred))
            return;

        state.Characters[preferred] = true;
        foreach (var slot in Slots.Where(slot => slot.AgentId == preferred))
            state.Slots[slot.Key] = SavedSlot(saved, slot) ?? true;
    }

    private void NormalizePyrois(ModSwitches state)
    {
        foreach (var id in new[] { PyroisMale, PyroisFemale })
        {
            if (!state.Characters.GetValueOrDefault(id))
                SetAgentSlots(state, id, false);
        }

        if (!state.Characters.GetValueOrDefault(PyroisMale) || !state.Characters.GetValueOrDefault(PyroisFemale))
            return;

        var maleSelected = Slots.Any(slot => slot.AgentId == PyroisMale && state.Slots[slot.Key]);
        var femaleSelected = Slots.Any(slot => slot.AgentId == PyroisFemale && state.Slots[slot.Key]);
        DisablePyrois(state, femaleSelected && !maleSelected ? PyroisMale : PyroisFemale);
    }

    private ModSwitches UpdateSwitches(Action<ModSwitches> change)
    {
        using var access = _files.Acquire();
        var state = LoadSwitches();
        change(state);
        NormalizePyrois(state);

        var textures = TextureFiles(state, out var issues);
        _files.Write(StateFiles(state, issues).Concat(textures).ToDictionary());
        MigrationIssues = issues;
        return state;
    }

    // Mirrors the original editor, which regenerates the ini whenever a mod is opened.
    // The leftovers of a conversion go in the same transaction, except PNGs of slots that could not be converted.
    private void SyncStateFiles(IEnumerable<string>? leftovers = null)
    {
        var state = LoadSwitches();
        var textures = TextureFiles(state, out var issues);
        var changed = StateFiles(state, issues)
            .Where(file => !IsUnchanged(file.Key, file.Value!))
            .Concat(textures)
            .ToDictionary();

        var kept = issues.Select(issue => LegacyTexturePath(issue.Slot)).ToHashSet();
        foreach (var path in (leftovers ?? []).Where(path => !kept.Contains(path)))
            changed[path] = null;

        _files.Write(changed);
        MigrationIssues = issues;
    }

    // Over the compare cap the existing file is "definitely changed": the comparison cannot be trusted,
    // and treating it as changed is safe — the journaled rewrite path replaces the oversized file.
    private static bool IsUnchanged(string path, byte[] bytes) =>
        File.Exists(path) && new FileInfo(path).Length <= BoundedRead.MaxDataFileBytes
            && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);

    private Dictionary<string, byte[]?> StateFiles(ModSwitches state, IReadOnlyList<SlotIssue> issues) => new()
    {
        [_files.PathInside(ModLayout.Ini)] = BuildIni(state, issues),
        [_files.PathInside(ModLayout.State)] = StateJson(state)
    };

    private byte[] StateJson(ModSwitches state)
    {
        var path = _files.PathInside(ModLayout.State);
        if (File.Exists(path) && ReadJson(path, ModJson.Default.SavedSwitches) is { SchemaVersion: CurrentSwitchSchema } saved)
        {
            // A removed portrait can return later, so keep switches outside the current roster on disk.
            state = state with
            {
                Characters = KeepDormantSwitches(state.Characters, saved.Characters),
                Slots = KeepDormantSwitches(state.Slots, saved.Slots, MigratedSlotKeys())
            };
        }

        return [.. JsonSerializer.SerializeToUtf8Bytes(state, ModJson.Default.ModSwitches), (byte)'\n'];
    }

    private static Dictionary<string, bool> KeepDormantSwitches(
        Dictionary<string, bool> current, Dictionary<string, bool>? saved, HashSet<string>? migrated = null)
    {
        var result = new Dictionary<string, bool>(current, current.Comparer);
        foreach (var (key, value) in saved ?? [])
        {
            if (migrated?.Contains(key) != true)
                result.TryAdd(key, value);
        }

        return result;
    }

    private HashSet<string> MigratedSlotKeys()
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var slot in Slots)
        {
            if (slot.IsNamed && slot.LegacyName is { } alias)
            {
                keys.Add(alias);
                keys.Add(LegacyLayout.SlotKey(alias));
            }
        }

        return keys;
    }

    private byte[] BuildIni(ModSwitches state, IReadOnlyList<SlotIssue> issues)
    {
        // A slot whose texture could not be built is left out so the game keeps its own icon; the saved
        // switch stays on, and the slot returns once the texture exists. The textures of this transaction
        // are not on disk yet when the ini is built, so the check is the rebuild issues, not File.Exists.
        // An unconfigured kind slot (no bundled default, no artwork) never rebuilds, so it is excluded by
        // the same rule NeedsTexture uses.
        var missing = issues.Where(issue => !File.Exists(TexturePath(issue.Slot))).Select(issue => issue.Slot.Key).ToHashSet();
        var unconfigured = Slots.Where(IsUnconfiguredKindSlot).Select(slot => slot.Key).ToHashSet(StringComparer.Ordinal);
        var enabled = Slots.Where(slot => state.IsEnabled(slot) && !missing.Contains(slot.Key) && !unconfigured.Contains(slot.Key)).ToArray();
        var ini = new StringBuilder("namespace = CleanIconPack\n");
        foreach (var slot in enabled)
        {
            ini.Append(CultureInfo.InvariantCulture,
                $"\n[{slot.Override}]\nhash = {slot.Hash.ToLowerInvariant()}\nthis = {slot.Resource}\n");
        }

        foreach (var slot in enabled)
            ini.Append(CultureInfo.InvariantCulture, $"\n[{slot.Resource}]\nfilename = {ModLayout.IniFilename(slot)}\n");

        return Encoding.UTF8.GetBytes(ini.ToString());
    }

    private void DisablePyrois(ModSwitches state, string agentId)
    {
        if (!state.Characters.ContainsKey(agentId))
            return;

        state.Characters[agentId] = false;
        SetAgentSlots(state, agentId, false);
    }

    private void SetAgentSlots(ModSwitches state, string agentId, bool enabled)
    {
        foreach (var slot in Slots.Where(slot => slot.AgentId == agentId))
            state.Slots[slot.Key] = enabled;
    }

    private static bool IsRemovedCategory(string category) => category is "2Tab" or "3Round";

    private static bool IsPyrois(string agentId) => agentId is PyroisMale or PyroisFemale;

    private static string OtherPyrois(string agentId) => agentId == PyroisMale ? PyroisFemale : PyroisMale;
}
