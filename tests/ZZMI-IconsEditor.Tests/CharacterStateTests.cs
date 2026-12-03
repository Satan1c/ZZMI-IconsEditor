using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class CharacterStateTests : IDisposable
{
    private readonly ModFixture _mod = new();
    private readonly ModWorkspace _workspace;

    public CharacterStateTests() => _workspace = _mod.Open();

    public void Dispose() => _mod.Dispose();

    private Agent Agent(string id) => _workspace.Agents.Single(agent => agent.Id == id);

    [Fact]
    public void A_character_with_one_slot_off_is_partial_and_switching_it_on_restores_all_slots()
    {
        var anby = Agent("anby");
        _workspace.SetSlot(_mod.SlotOf(_workspace, ModFixture.AnbySecondSlot), false);

        Assert.Equal(SwitchState.Partial, _workspace.GetCharacterState(anby));

        _workspace.SetCharacterEnabled(anby, true);

        Assert.Equal(SwitchState.On, _workspace.GetCharacterState(anby));
    }

    [Fact]
    public void A_disabled_character_is_off_even_when_its_slots_are_on()
    {
        var anby = Agent("anby");

        _workspace.SetCharacterEnabled(anby, false);

        Assert.Equal(SwitchState.Off, _workspace.GetCharacterState(anby));
        Assert.Equal(SwitchState.On, _workspace.GetCharacterState(Agent("ellen")));
    }

    [Fact]
    public void Switching_a_pyrois_character_on_switches_the_other_one_off()
    {
        _workspace.SetCharacterEnabled(Agent("pyrois-female"), true);

        Assert.Equal(SwitchState.On, _workspace.GetCharacterState(Agent("pyrois-female")));
        Assert.Equal(SwitchState.Off, _workspace.GetCharacterState(Agent("pyrois-male")));

        _workspace.SetCharacterEnabled(Agent("pyrois-male"), true);

        Assert.Equal(SwitchState.Off, _workspace.GetCharacterState(Agent("pyrois-female")));
    }

    [Fact]
    public void The_category_state_follows_its_switch()
    {
        var on = ModWorkspace.CategoryState(_workspace.GetSwitches());
        var off = ModWorkspace.CategoryState(_workspace.SetIcons(false));

        Assert.Equal((SwitchState.On, SwitchState.Off), (on, off));
    }
}
