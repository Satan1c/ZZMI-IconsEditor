using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModWorkspace
{
    private const int CurrentSwitchSchema = 11;
    private const int LastSinglePyroisSchema = 3;
    private const string LegacyPyrois = "pyrois";
    private const int OverridePriority = 9999;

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

        var path = _files.PathInside(ModLayout.State);
        if (File.Exists(path))
            MergeSavedSwitches(state, ReadJson(path, ModJson.Default.SavedSwitches));

        NormalizePyrois(state);
        return state;
    }

    private static bool? SavedSlot(SavedSwitches saved, Slot slot) =>
        saved.Slots is not null && saved.Slots.TryGetValue(slot.Key, out var value) ? value : null;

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

        if (saved.Icons is { } icons)
            state.Icons = icons;

        foreach (var slot in Slots)
        {
            if (SavedSlot(saved, slot) is { } value)
                state.Slots[slot.Key] = value;
        }

        if (oldPyrois)
            MigratePyrois(state, saved);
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
        var files = StateFiles(state, issues).Concat(textures).ToDictionary();
        AddSupersededInis(files);

        _files.Write(files);
        MigrationIssues = issues;
        return state;
    }

    // Mirrors the original editor, which regenerates the inis whenever a mod is opened.
    private void SyncStateFiles()
    {
        var state = LoadSwitches();
        var textures = TextureFiles(state, out var issues);
        var changed = StateFiles(state, issues)
            .Where(file => !IsUnchanged(file.Key, file.Value!))
            .Concat(textures)
            .ToDictionary();
        AddSupersededInis(changed);

        _files.Write(changed);
        MigrationIssues = issues;
    }

    // Over the compare cap the existing file is "definitely changed": the comparison cannot be trusted,
    // and treating it as changed is safe — the journaled rewrite path replaces the oversized file.
    private static bool IsUnchanged(string path, byte[] bytes) =>
        File.Exists(path) && new FileInfo(path).Length <= BoundedRead.MaxDataFileBytes
            && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);

    private Dictionary<string, byte[]?> StateFiles(ModSwitches state, IReadOnlyList<SlotIssue> issues)
    {
        var enabled = EnabledSlots(state, issues);
        var files = new Dictionary<string, byte[]?> { [_files.PathInside(ModLayout.State)] = StateJson(state) };

        foreach (var kind in Enum.GetValues<IconKind>())
            files[_files.PathInside(kind.IniFile())] = BuildIni(enabled.Where(slot => slot.Kind == kind));

        return files;
    }

    // Earlier versions wrote a single ini for all shapes; left in place, it would load each override twice.
    // The file name is not trusted: it is recognised by listing one of our texture hashes.
    private void AddSupersededInis(Dictionary<string, byte[]?> files)
    {
        var current = Enum.GetValues<IconKind>().Select(kind => kind.IniFile()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hashes = Slots.Select(slot => slot.Hash).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(_files.Root, "*.ini"))
        {
            var name = Path.GetFileName(path);
            if (!current.Contains(name) && IsSuperseded(path, hashes))
                files[_files.PathInside(name)] = null;
        }
    }

    // Our inis are small, so a file over the cap is someone else's and stays;
    // so does one with any hash that is not ours, since it overrides textures we did not write.
    private static bool IsSuperseded(string path, HashSet<string> hashes)
    {
        if (new FileInfo(path).Length > BoundedRead.MaxDataFileBytes)
            return false;

        var text = Encoding.UTF8.GetString(BoundedRead.ReadAllBytes(path, BoundedRead.MaxDataFileBytes));
        var listed = HashLine().Matches(text).Select(match => match.Groups[1].Value).ToList();
        return listed.Count > 0 && listed.All(hashes.Contains);
    }

    [GeneratedRegex(@"^\s*hash\s*=\s*([0-9a-fA-F]{8})\s*$", RegexOptions.Multiline)]
    private static partial Regex HashLine();

    private byte[] StateJson(ModSwitches state)
    {
        var path = _files.PathInside(ModLayout.State);
        if (File.Exists(path) && ReadJson(path, ModJson.Default.SavedSwitches) is { SchemaVersion: CurrentSwitchSchema } saved)
        {
            // A removed portrait can return later, so keep switches outside the current roster on disk.
            state = state with
            {
                Characters = KeepDormantSwitches(state.Characters, saved.Characters),
                Slots = KeepDormantSwitches(state.Slots, saved.Slots)
            };
        }

        return [.. JsonSerializer.SerializeToUtf8Bytes(state, ModJson.Default.ModSwitches), (byte)'\n'];
    }

    private static Dictionary<string, bool> KeepDormantSwitches(
        Dictionary<string, bool> current, Dictionary<string, bool>? saved)
    {
        var result = new Dictionary<string, bool>(current, current.Comparer);
        foreach (var (key, value) in saved ?? [])
            result.TryAdd(key, value);

        return result;
    }

    private Slot[] EnabledSlots(ModSwitches state, IReadOnlyList<SlotIssue> issues)
    {
        // A slot whose texture could not be built is left out so the game keeps its own icon;
        // the saved switch stays on, and the slot returns once the texture exists. The textures of this
        // transaction are not on disk yet when the ini is built, so the check is the rebuild issues,
        // not File.Exists. An unconfigured kind slot (no bundled default, no artwork) never rebuilds, so it
        // is excluded by the same rule NeedsTexture uses.
        var missing = issues.Where(issue => !File.Exists(TexturePath(issue.Slot))).Select(issue => issue.Slot.Key).ToHashSet();
        var unconfigured = Slots.Where(IsUnconfiguredKindSlot).Select(slot => slot.Key).ToHashSet(StringComparer.Ordinal);
        return [.. Slots.Where(slot => state.IsEnabled(slot) && !missing.Contains(slot.Key) && !unconfigured.Contains(slot.Key))];
    }

    private static byte[] BuildIni(IEnumerable<Slot> slots)
    {
        var enabled = slots.ToArray();
        var ini = new StringBuilder();
        foreach (var slot in enabled)
        {
            AppendSection(ini,
                $"[{slot.Override}]\nhash = {slot.Hash.ToLowerInvariant()}\nmatch_priority = {OverridePriority}\nthis = {slot.Resource}\n");
        }

        foreach (var slot in enabled)
            AppendSection(ini, $"[{slot.Resource}]\nfilename = {ModLayout.IniFilename(slot)}\n");

        return Encoding.UTF8.GetBytes(ini.ToString());
    }

    private static void AppendSection(StringBuilder ini, FormattableString section)
    {
        if (ini.Length > 0)
            ini.Append('\n');

        ini.Append(section.ToString(CultureInfo.InvariantCulture));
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

    private static bool IsPyrois(string agentId) => agentId is PyroisMale or PyroisFemale;

    private static string OtherPyrois(string agentId) => agentId == PyroisMale ? PyroisFemale : PyroisMale;
}
