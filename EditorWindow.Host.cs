using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;

namespace ZZMI.IconsEditor;

// Screen navigation, switches and the data the screens render.
internal sealed partial class EditorWindow
{
    public Task OpenCharacter(Agent item) => Run(() =>
    {
        if (workspace is not { } current || switches is not { } state)
            throw new ModException("notAMod", "The mod was not found. Reload and try again.");

        // A character without a selectable skin cannot be opened.
        var slots = SlotsFor(item).ToArray();
        agent = item;
        slot = slots.FirstOrDefault(candidate => state.Slots.GetValueOrDefault(candidate.Key, true))
            ?? throw new ModException("noSlots", "This character has no selectable icons.");
        return Task.CompletedTask;
    });

    public Task ShowLibrary() => Run(() =>
    {
        agent = null;
        slot = null;
        return Task.CompletedTask;
    });

    public Task SelectSlot(Slot item) => Run(() =>
    {
        slot = item;
        return Task.CompletedTask;
    });

    public Task SetCategory(bool enabled) => Run(() =>
        ApplySwitches(() => RequireWorkspace().SetIcons(enabled)));

    public Task SetCharacter(Agent item, bool enabled) => Run(() =>
        ApplySwitches(() => RequireWorkspace().SetCharacterEnabled(item, enabled)));

    // Core enforces exclusivity (Pyrois), so every switch is re-read after the change.
    public Task SetSlot(Slot item, bool enabled) => Run(() =>
        ApplySwitches(() => RequireWorkspace().SetSlot(item, enabled)));

    private async Task<LibraryData> LoadLibrary()
    {
        var current = RequireWorkspace();
        var state = RequireSwitches();
        var names = current.Agents.ToDictionary(item => item.Id, AgentName);

        var summary = text.Format("enabledPortraits", ("count", current.Slots.Count(state.IsEnabled)));
        var entries = await Task.Run(() => current.Agents
            .Where(item => current.Slots.Any(candidate => candidate.AgentId == item.Id))
            .Select(item => new CharacterEntry(item, names[item.Id], item.Skins.Count, current.CharacterState(state, item),
                CardImage(current, state, item)))
            .ToArray());

        return new LibraryData(summary, ModWorkspace.CategoryState(state) == SwitchState.On, entries);
    }

    // The first enabled skin, as the game shows it; otherwise the first one.
    private static string? CardImage(ModWorkspace current, ModSwitches state, Agent item)
    {
        var slots = current.Slots.Where(candidate => candidate.AgentId == item.Id).ToArray();
        var shown = slots.FirstOrDefault(candidate => state.Slots.GetValueOrDefault(candidate.Key, true)) ?? slots.FirstOrDefault();
        return shown is null ? null : current.GetLiveTexture(shown);
    }

    private async Task<EditorData> LoadEditor(Agent owner, Slot selected)
    {
        var current = RequireWorkspace();
        var state = RequireSwitches();
        var broken = current.MigrationIssues.Select(issue => issue.Slot.Key).ToHashSet();
        var names = SlotsFor(owner).ToDictionary(item => item.Key, SlotName);
        var name = AgentName(owner);

        return await Task.Run(() =>
        {
            var skins = current.Slots.Where(item => item.AgentId == owner.Id).Select(item => new SkinEntry(item, names[item.Key], broken.Contains(item.Key),
                state.Slots.GetValueOrDefault(item.Key, true), current.GetLiveTexture(item))).ToArray();
            return new EditorData(owner, name, current.CharacterState(state, owner), skins, selected,
                current.GetIconChoices(selected), current.GetFullImage(owner));
        });
    }

    // Host actions may run before the first open; a ModException keeps that failure inside the localization pipeline.
    private ModWorkspace RequireWorkspace() =>
        workspace ?? throw new ModException("notAMod", "The mod was not found. Reload and try again.");

    private ModSwitches RequireSwitches() =>
        switches ?? throw new ModException("notAMod", "The mod was not found. Reload and try again.");
}
