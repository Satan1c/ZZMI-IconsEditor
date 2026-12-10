namespace ZZMI.IconsEditor.Core;

// The on, off and partial states the switches report per character and category.
internal sealed partial class ModWorkspace
{
    internal SwitchState GetCharacterState(Agent agent) => CharacterState(GetSwitches(), agent);

    // Optional shapes have their own switches and do not affect the character's menu switch.
    internal SwitchState CharacterState(ModSwitches state, Agent agent)
    {
        if (!state.Characters[KnownAgent(agent).Id])
            return SwitchState.Off;

        return Slots.Any(slot => slot.AgentId == agent.Id && slot.Kind == IconKind.Menu && !state.Slots[slot.Key])
            ? SwitchState.Partial : SwitchState.On;
    }

    // Categories have no partial state in the original editor.
    internal static SwitchState CategoryState(ModSwitches state) => state.Icons ? SwitchState.On : SwitchState.Off;

    internal ModSwitches SetCharacterEnabled(Agent agent, bool on) => SetCharacter(KnownAgent(agent).Id, on);

    private Agent KnownAgent(Agent agent) =>
        Agents.FirstOrDefault(candidate => candidate.Id == agent.Id)
        ?? throw ModMessages.UnknownAgent();
}
