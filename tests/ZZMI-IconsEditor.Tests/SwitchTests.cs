using Xunit;

namespace ZZMI.IconsEditor.Tests;

public sealed class SwitchTests : IDisposable
{
    private const string Male = "pyrois-male";
    private const string Female = "pyrois-female";
    private readonly ModFixture _mod = new();

    public void Dispose() => _mod.Dispose();

    [Fact]
    public void Female_pyrois_is_enabled_by_default_and_an_explicit_male_choice_persists()
    {
        var workspace = _mod.Open();
        var state = workspace.GetSwitches();

        Assert.True(state.IsEnabled(_mod.SlotOf(workspace, ModFixture.PyroisFemaleSlot)));
        Assert.False(state.IsEnabled(_mod.SlotOf(workspace, ModFixture.PyroisMaleSlot)));

        workspace.SetCharacter(Male, true);
        var reopened = _mod.Open();
        state = reopened.GetSwitches();

        Assert.True(state.IsEnabled(_mod.SlotOf(reopened, ModFixture.PyroisMaleSlot)));
        Assert.False(state.IsEnabled(_mod.SlotOf(reopened, ModFixture.PyroisFemaleSlot)));
    }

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
    public void Menu_ini_lists_only_the_active_pyrois()
    {
        var workspace = _mod.Open();

        workspace.SetCharacter(Female, true);

        var ini = File.ReadAllText(_mod.PathOf("Menu.ini"));
        Assert.Contains("Resource.Pyrois-Female.Default", ini, StringComparison.Ordinal);
        Assert.DoesNotContain("filename = icons/default/male/pyrois-male/default/default.dds", ini, StringComparison.Ordinal);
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
        var iniPath = _mod.PathOf("Menu.ini");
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
        var iniPath = _mod.PathOf("Menu.ini");
        var expected = File.ReadAllBytes(iniPath);
        File.WriteAllText(iniPath, "tampered");

        _mod.Open();

        Assert.Equal(expected, File.ReadAllBytes(iniPath));
    }

    [Fact]
    public void An_oversized_state_file_is_treated_as_changed_and_rewritten()
    {
        var expected = ClobberTheStateFileWithAnOversizedFiller();

        _mod.Open();

        Assert.Equal(expected, File.ReadAllBytes(_mod.PathOf("Menu.ini")));
    }

    [Fact]
    public void An_oversized_file_is_treated_as_changed_not_thrown()
    {
        ClobberTheStateFileWithAnOversizedFiller();

        Assert.Null(Record.Exception(() => _mod.Open()));
    }

    // IsUnchanged is private and its compare cap is a named production constant with no shrink seam,
    // so the only honest way to reach the degradation branch is a genuinely oversized file; the
    // 16 MB+1 filler is transient and the fixture directory deletes on dispose.
    private byte[] ClobberTheStateFileWithAnOversizedFiller()
    {
        _mod.Open();

        var iniPath = _mod.PathOf("Menu.ini");
        var regenerated = File.ReadAllBytes(iniPath);
        File.WriteAllBytes(iniPath, new byte[16 * 1024 * 1024 + 1]);

        return regenerated;
    }
}
