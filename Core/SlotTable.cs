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
        var named = DefaultIcons.Discover(files).ToArray();
        var namedSlots = named.ToLookup(slot => slot.Name, StringComparer.OrdinalIgnoreCase);
        var numbered = LegacyDefaults.Discover(files, legacy, namedSlots).ToArray();
        var slots = named.Concat(numbered.Select(item => item.Slot)).OrderBy(slot => slot.Name, StringComparer.Ordinal).ToArray();

        if (slots.Length == 0)
            throw new InvalidDataException("No default portraits were found in the app folder.");

        var duplicate = slots.GroupBy(slot => slot.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new InvalidDataException($"Duplicate default icon slot: {duplicate.Key}");

        var agents = slots.GroupBy(slot => slot.AgentId, StringComparer.OrdinalIgnoreCase).Select(ToAgent).ToArray();
        return new SlotTable(agents, slots, [.. numbered.Where(item => item.IsFlat).Select(item => item.Slot)]);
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
