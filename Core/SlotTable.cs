namespace ZZMI.IconsEditor.Core;

internal sealed class SlotTable
{
    internal SlotTable(IReadOnlyList<Agent> agents, IReadOnlyList<Slot> slots)
    {
        Agents = agents;
        Slots = slots;
    }

    internal IReadOnlyList<Agent> Agents { get; }
    internal IReadOnlyList<Slot> Slots { get; }

    internal static SlotTable Discover(ModFiles files)
    {
        var portraits = PortraitPack.Discover(files)
            .GroupBy(slot => slot.Key, StringComparer.OrdinalIgnoreCase)
            .Select(ResolveDefault)
            .ToDictionary(slot => slot.Key, StringComparer.OrdinalIgnoreCase);

        var slots = DefaultIcons.Discover(files)
            .Where(slot => !portraits.ContainsKey(slot.Key))
            .GroupBy(slot => slot.Key, StringComparer.OrdinalIgnoreCase)
            .Select(ResolveDefault)
            .Concat(portraits.Values)
            .OrderBy(slot => slot.Key, StringComparer.Ordinal).ToArray();

        if (slots.Length == 0)
            throw ModMessages.NotAMod();

        CheckDuplicates(slots.Select(slot => slot.Override));

        var agents = slots.GroupBy(slot => slot.AgentId, StringComparer.OrdinalIgnoreCase).Select(ToAgent).ToArray();
        return new SlotTable(agents, slots);
    }

    private static Slot ResolveDefault(IGrouping<string, Slot> group)
    {
        var slots = group.ToArray();
        return slots.Length == 1 ? slots[0] : throw ModMessages.DuplicateDefaultSlot(group.Key);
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
            throw ModMessages.ConflictingDefaultIcons(group.Key);

        return new Agent(group.Key, gender, [.. skins.Select(id => new Skin(id))]);
    }
}
