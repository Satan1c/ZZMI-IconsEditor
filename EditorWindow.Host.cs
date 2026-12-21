using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;

namespace ZZMI.IconsEditor;

// Screen navigation, switches and the data the screens render.
internal sealed partial class EditorWindow
{
    public Task OpenCharacter(Agent item) => Run(() =>
    {
        if (workspace is not { } current || switches is not { } state)
            throw ModMessages.NotAMod();

        var menuSlots = current.Slots.Where(candidate => candidate.AgentId == item.Id && candidate.Kind == IconKind.Menu).ToArray();
        kind = KindsOf(current, item).First();
        agent = item;
        slot = menuSlots.FirstOrDefault(candidate => state.Slots.GetValueOrDefault(candidate.Key, true))
            ?? menuSlots.FirstOrDefault()
            ?? throw ModMessages.NoSlots();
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

    public Task SelectKind(Agent item, IconKind selected) => Run(() =>
    {
        kind = selected;
        slot = SlotsFor(item, selected).FirstOrDefault(candidate => switches?.Slots.GetValueOrDefault(candidate.Key, true) ?? true)
            ?? SlotsFor(item, selected).FirstOrDefault();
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
            .Select(item =>
            {
                var avatar = showProfileAvatars ? current.GetProfileAvatar(item) : null;
                return new CharacterEntry(item, names[item.Id], item.Skins.Count, current.CharacterState(state, item),
                    avatar ?? CardImage(current, state, item), GameOriented: avatar is null);
            })
            .ToArray());

        return new LibraryData(summary, ModWorkspace.CategoryState(state) == SwitchState.On, entries, diagonalCarouselEnabled);
    }

    // The first enabled menu skin, as the game shows it; otherwise the first menu one.
    private static string? CardImage(ModWorkspace current, ModSwitches state, Agent item)
    {
        var slots = current.Slots.Where(candidate => candidate.AgentId == item.Id && candidate.Kind == IconKind.Menu).ToArray();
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
        var kinds = KindsOf(current, owner);

        return await Task.Run(() =>
        {
            var skins = current.Slots
                .Where(item => item.AgentId == owner.Id && item.Kind == selected.Kind)
                .Select(item => SkinPreview(current, state, item, names[item.Key], broken.Contains(item.Key)))
                .ToArray();
            current.EnsureDefaultIcon(selected);
            var choices = current.GetIconChoices(selected);
            var active = choices.FirstOrDefault(choice => choice.IsActive);
            return new EditorData(owner, name, current.CharacterState(state, owner), selected.Kind, kinds, skins, selected,
                choices, current.GetFullImage(selected, owner), ReadImageSize(active?.ImagePath),
                skins.Single(skin => skin.Slot.Key == selected.Key).ThumbPath is null);
        });
    }

    private static SkinEntry SkinPreview(ModWorkspace current, ModSwitches state, Slot slot, string name, bool broken)
    {
        var enabled = state.Slots.GetValueOrDefault(slot.Key, true);
        var removed = slot.Kind != IconKind.Menu && !enabled && !current.HasGameTexture(slot);
        return new SkinEntry(slot, name, broken, enabled, removed ? null : current.TryGetLiveTexture(slot));
    }

    private static (int Width, int Height)? ReadImageSize(string? path)
    {
        if (path is null)
            return null;

        try
        {
            return PngChunks.ReadHeaderFile(path, out var width, out var height) ? (width, height) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // An unreadable thumbnail still has the roster dimensions available for the caption.
            return null;
        }
    }

    // Kinds the character actually has slots for, menu first.
    private static IReadOnlyList<IconKind> KindsOf(ModWorkspace current, Agent owner)
    {
        static int Rank(IconKind kind) => kind switch { IconKind.Menu => 0, IconKind.Circle => 1, _ => 2 };

        return [.. current.Slots.Where(slot => slot.AgentId == owner.Id).Select(slot => slot.Kind).Distinct().OrderBy(Rank)];
    }

    // Host actions may run before the first open; a ModException keeps that failure inside the localization pipeline.
    private ModWorkspace RequireWorkspace() =>
        workspace ?? throw ModMessages.NotAMod();

    private ModSwitches RequireSwitches() =>
        switches ?? throw ModMessages.NotAMod();
}
