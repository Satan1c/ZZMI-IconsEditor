using Xunit;

namespace ZZMI.IconsEditor.Tests;

public sealed class SwitchTests : IDisposable
{
    private const string Male = "pyrois-male";
    private const string Female = "pyrois-female";
    private readonly ModFixture _mod = new();

    public void Dispose() => _mod.Dispose();

    [Fact]
    public void Enabling_one_pyrois_character_disables_the_other()
    {
        var workspace = _mod.Open();

        var state = workspace.SetCharacter(Female, true);

        Assert.True(state.Characters[Female]);
        Assert.False(state.Characters[Male]);
        Assert.False(state.Slots[ModFixture.PyroisMaleSlot]);
        Assert.True(state.Slots[ModFixture.PyroisFemaleSlot]);
    }

    [Fact]
    public void Enabling_a_pyrois_slot_disables_the_other_pyrois()
    {
        var workspace = _mod.Open();
        workspace.SetCharacter(Female, true);

        var state = workspace.SetSlot(_mod.SlotOf(workspace, ModFixture.PyroisMaleSlot), true);

        Assert.True(state.Characters[Male]);
        Assert.False(state.Characters[Female]);
        Assert.False(state.Slots[ModFixture.PyroisFemaleSlot]);
    }

    [Fact]
    public void Select_ini_lists_only_the_active_pyrois()
    {
        var workspace = _mod.Open();

        workspace.SetCharacter(Female, true);

        var ini = File.ReadAllText(_mod.PathOf("Select.ini"));
        Assert.Contains("ResourceCI_Select_055_Female", ini, StringComparison.Ordinal);
        Assert.DoesNotContain("filename = icons/CI_Select_055.dds", ini, StringComparison.Ordinal);
    }

    [Fact]
    public void Switches_survive_reopening_the_mod()
    {
        _mod.Open().SetCharacter(Female, true);

        var state = _mod.Open().GetSwitches();

        Assert.True(state.Characters[Female]);
        Assert.False(state.Characters[Male]);
    }

    [Fact]
    public void Reopening_an_unchanged_mod_does_not_rewrite_its_state_files()
    {
        _mod.Open();
        var iniPath = _mod.PathOf("Select.ini");
        var statePath = _mod.PathOf("editor", "state.json");
        var sentinel = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(iniPath, sentinel);

        _mod.Open();
        File.SetLastWriteTimeUtc(statePath, sentinel);
        _mod.Open();

        Assert.Equal(sentinel, File.GetLastWriteTimeUtc(iniPath));
        Assert.Equal(sentinel, File.GetLastWriteTimeUtc(statePath));
    }

    [Fact]
    public void Reopening_regenerates_a_state_file_that_was_edited_by_hand()
    {
        _mod.Open();
        var iniPath = _mod.PathOf("Select.ini");
        var expected = File.ReadAllBytes(iniPath);
        File.WriteAllText(iniPath, "tampered");

        _mod.Open();

        Assert.Equal(expected, File.ReadAllBytes(iniPath));
    }
}
