namespace ZZMI.IconsEditor.Core;

internal sealed class SlotTable
{
    internal SlotTable(IReadOnlyList<Agent> agents, IReadOnlyList<Slot> slots, IReadOnlyList<Slot>? flatDefaults = null)
    {
        Agents = agents;
        Slots = slots;
        FlatDefaults = flatDefaults ?? [];
    }

    internal IReadOnlyList<Agent> Agents { get; }
    internal IReadOnlyList<Slot> Slots { get; }
    internal IReadOnlyList<Slot> FlatDefaults { get; }

    internal static SlotTable Discover(ModFiles files, bool legacy)
    {
        var namedSlots = DefaultIcons.Discover(files)
            .GroupBy(slot => slot.Key, StringComparer.OrdinalIgnoreCase)
            .Select(ResolveDefault)
            .ToDictionary(slot => slot.Key, StringComparer.OrdinalIgnoreCase);
        var withKinds = AttachKindSlots(namedSlots);
        var numbered = LegacyDefaults.Discover(files, legacy, withKinds).ToArray();
        var slots = withKinds.Values.Concat(numbered.Select(item => item.Slot))
            .OrderBy(slot => slot.Key, StringComparer.Ordinal).ToArray();

        if (slots.Length == 0)
            throw ModMessages.NotAMod();

        CheckDuplicates(slots.Select(slot => slot.Override));
        CheckDuplicates(slots.Select(slot => slot.LegacyName).OfType<string>());

        var agents = slots.GroupBy(slot => slot.AgentId, StringComparer.OrdinalIgnoreCase).Select(ToAgent).ToArray();
        return new SlotTable(agents, slots, [.. numbered.Where(item => item.IsFlat).Select(item => item.Slot)]);
    }

    // Kind slots are derived from the embedded roster and join a discovered named slot by (agent, skin);
    // roster rows for unknown characters or skins are inert. Kind slots are never flat and never legacy-aliased,
    // and their distinct derivations keep the duplicate checks above passing.
    private static Dictionary<string, Slot> AttachKindSlots(Dictionary<string, Slot> named)
    {
        var result = new Dictionary<string, Slot>(named, StringComparer.OrdinalIgnoreCase);
        foreach (var row in ShapeDefaults.Load())
        {
            var menuKey = row.AgentId + "." + row.SkinId;
            if (!named.TryGetValue(menuKey, out var menu))
                continue;

            var kindKey = menu.Key + "." + row.Kind.Suffix();
            var duplicate = result.Values.FirstOrDefault(slot =>
                slot.AgentId == row.AgentId && slot.SkinId == row.SkinId && slot.Kind == row.Kind);
            if (duplicate is not null)
                throw new ModException("conflictingDefaultSlot", $"Conflicting default icon slot: {duplicate.Key}",
                    ("slot", duplicate.Key));

            result[kindKey] = new Slot(kindKey, row.Hash, row.AgentId, row.SkinId, row.Width, row.Height,
                null, null, menu.Gender)
            {
                Kind = row.Kind
            };
        }

        return result;
    }

    private static Slot ResolveDefault(IGrouping<string, Slot> group)
    {
        var slots = group.ToArray();
        if (slots.Length == 1)
            return LegacyDefaults.WithAlias(slots[0]);

        if (slots.Length == 2 && LegacyDefaults.SamePortrait(slots[0], slots[1]))
        {
            var named = Array.Find(slots, slot => slot.LegacyName is null);
            var previous = Array.Find(slots, slot => slot.LegacyName is not null);
            if (named is not null && previous is not null)
                return named with { LegacyAlias = previous.LegacyName };
        }

        throw ModMessages.DuplicateDefaultSlot(group.Key);
    }

    private static void CheckDuplicates(IEnumerable<string> names)
    {
        var duplicate = names.GroupBy(name => name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw ModMessages.DuplicateDefaultSlot(duplicate.Key);
    }

    // One slot per skin per kind: kind slots multiply every skin, so the uniqueness invariant counts within a kind.
    private static Agent ToAgent(IGrouping<string, Slot> group)
    {
        var gender = group.First().Gender!;
        var skins = group.Where(slot => slot.Kind == IconKind.Menu)
            .Select(slot => slot.SkinId).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToArray();

        if (group.Any(slot => slot.AgentId != group.Key || slot.Gender != gender)
            || group.Count(slot => slot.Kind == IconKind.Menu) != skins.Length)
            throw new ModException("conflictingDefaultIcons", $"Conflicting default icons for character: {group.Key}",
                ("agent", group.Key));

        return new Agent(group.Key, gender, [.. skins.Select(id => new Skin(id))]);
    }
}
