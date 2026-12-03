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
        var numbered = LegacyDefaults.Discover(files, legacy, namedSlots).ToArray();
        var slots = namedSlots.Values.Concat(numbered.Select(item => item.Slot))
            .OrderBy(slot => slot.Key, StringComparer.Ordinal).ToArray();

        if (slots.Length == 0)
            throw new InvalidDataException("No default portraits were found in the app folder.");

        CheckDuplicates(slots.Select(slot => slot.Override));
        CheckDuplicates(slots.Select(slot => slot.LegacyName).OfType<string>());

        var agents = slots.GroupBy(slot => slot.AgentId, StringComparer.OrdinalIgnoreCase).Select(ToAgent).ToArray();
        return new SlotTable(agents, slots, [.. numbered.Where(item => item.IsFlat).Select(item => item.Slot)]);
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

        throw new InvalidDataException($"Duplicate default icon slot: {group.Key}");
    }

    private static void CheckDuplicates(IEnumerable<string> names)
    {
        var duplicate = names.GroupBy(name => name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new InvalidDataException($"Duplicate default icon slot: {duplicate.Key}");
    }

    private static Agent ToAgent(IGrouping<string, Slot> group)
    {
        var gender = group.First().Gender!;
        var skins = group.Select(slot => slot.SkinId).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToArray();

        if (group.Any(slot => slot.AgentId != group.Key || slot.Gender != gender) || group.Count() != skins.Length)
            throw new InvalidDataException($"Conflicting default icons for character: {group.Key}");

        return new Agent(group.Key, gender, [.. skins.Select(id => new Skin(id))]);
    }
}
