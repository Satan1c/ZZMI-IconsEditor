using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class SlotTableTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-slots-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_fresh_app_folder_discovers_portraits_and_generates_the_ini()
    {
        WriteDefault("female/new-agent/default/Custom_001.ABCDEF01.1_2_31_32.png", 32);
        WriteDefault("female/new-agent/extra/Custom_002.ABCDEF02.png", 64);

        var workspace = ModWorkspace.Open(_directory);

        var agent = Assert.Single(workspace.Agents);
        Assert.Equal("new-agent", agent.Id);
        Assert.Equal("female", agent.Gender);
        Assert.Equal(new[] { "default", "extra" }, agent.Skins.Select(skin => skin.Id).Order());

        var first = Assert.Single(workspace.Slots, slot => slot.Name == "Custom_001");
        Assert.Equal((32, 32, "ABCDEF01"), (first.Width, first.Height, first.Hash));
        Assert.Equal(new[] { 1, 2, 31, 32 }, first.DefaultSourceCrop);
        var textures = ModFixture.IniFiles(_directory);
        Assert.Equal(2, textures.Length);
        Assert.All(textures, path => Assert.True(File.Exists(path), path));

        var ini = File.ReadAllText(Path.Combine(_directory, "Select.ini"));
        Assert.Contains("hash = abcdef01\nthis = ResourceCustom_001\n", ini, StringComparison.Ordinal);

        workspace.SetSlot(first, false);
        var reopened = ModWorkspace.Open(_directory);

        Assert.Equal(2, reopened.Slots.Count);
        Assert.False(reopened.GetSwitches().Slots[first.Key]);
        Assert.DoesNotContain("abcdef01", File.ReadAllText(Path.Combine(_directory, "Select.ini")));
    }

    [Fact]
    public void Numbered_defaults_migrate_even_when_the_ini_has_no_enabled_slots()
    {
        var oldDefault = WriteDefault("CI_Select_001.png", 64);
        File.WriteAllText(Path.Combine(_directory, "Select.ini"), "namespace = CleanIconPack\n");
        File.WriteAllText(Path.Combine(_directory, "editor", "state.json"), """{"schema_version":11,"slots":{"CI_Select_001":false}}""");

        var workspace = ModWorkspace.Open(_directory);

        var slot = Assert.Single(workspace.Slots);
        Assert.Equal(("anby", "default", "EA820CF1"), (slot.AgentId, slot.SkinId, slot.Hash));
        Assert.False(workspace.GetSwitches().Slots[slot.Key]);
        Assert.False(File.Exists(oldDefault));
        Assert.True(File.Exists(workspace.GetDefaultTexture(slot)));

        var reopened = ModWorkspace.Open(_directory);
        Assert.Contains(reopened.Slots, item => item.Name == slot.Name);
        Assert.False(reopened.GetSwitches().Slots[slot.Key]);
    }

    [Fact]
    public void Refresh_preserves_switches_for_removed_portraits_and_rebuilds_changed_defaults()
    {
        const string first = "female/anby/default/CI_Select_001.EA820CF1.png";
        const string second = "female/anby/extra/CI_Select_002.ABCDEF02.png";
        var firstPath = WriteDefault(first, 32);
        var secondPath = WriteDefault(second, 32);
        var workspace = ModWorkspace.Open(_directory);
        workspace.SetSlot(workspace.Slots.Single(slot => slot.Name == "CI_Select_002"), false);

        File.Delete(secondPath);
        Assert.Single(ModWorkspace.Open(_directory).Slots);

        WriteDefault(second, 32);
        var replacement = TestImages.SolidPng(32, SKColors.Red);
        var dds = Path.Combine(_directory, "icons", "CI_Select_001.dds");
        File.SetLastWriteTimeUtc(dds, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.WriteAllBytes(firstPath, replacement);

        var reopened = ModWorkspace.Open(_directory);
        Assert.False(reopened.GetSwitches().Slots["CI_Select_002"]);
        Assert.Equal(
            DdsWriter.FromPng(replacement),
            File.ReadAllBytes(dds));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bundled_named_defaults_can_be_installed_over_numbered_defaults(bool legacy)
    {
        var named = WriteDefault("female/anby/default/CI_Select_001.EA820CF1.png", 32);
        var oldDefault = legacy
            ? Path.Combine(_directory, "TextureEditor", "defaults", "1Select", "assets", "CI_Select_001.png")
            : Path.Combine(_directory, "editor", "defaults", "CI_Select_001.png");
        Directory.CreateDirectory(Path.GetDirectoryName(oldDefault)!);
        File.WriteAllBytes(oldDefault, TestImages.SolidPng(64, SKColors.Red));

        var state = legacy ? Path.Combine(_directory, "mod_state.json") : Path.Combine(_directory, "editor", "state.json");
        File.WriteAllText(state, """{"schema_version":11,"slots":{"CI_Select_001":false}}""");

        var workspace = ModWorkspace.Open(_directory);

        var slot = Assert.Single(workspace.Slots);
        var actual = workspace.GetDefaultTexture(slot);
        Assert.EndsWith(Path.Combine("female", "anby", "default", Path.GetFileName(named)), actual, StringComparison.Ordinal);
        Assert.Equal(TestImages.SolidPng(32, SKColors.Green), File.ReadAllBytes(actual));
        Assert.Equal(32, slot.Width);
        Assert.False(workspace.GetSwitches().Slots[slot.Key]);
        Assert.True(File.Exists(oldDefault));
    }

    [Fact]
    public void Duplicate_slot_files_leave_the_existing_ini_intact()
    {
        WriteDefault("female/anby/default/CI_Select_001.EA820CF1.png", 32);
        WriteDefault("female/anby/extra/CI_Select_001.EA820CF2.png", 32);
        var ini = Path.Combine(_directory, "Select.ini");
        File.WriteAllText(ini, "original");

        Assert.Throws<InvalidDataException>(() => ModWorkspace.Open(_directory));
        Assert.Equal("original", File.ReadAllText(ini));
    }

    private string WriteDefault(string relativePath, int size)
    {
        var path = Path.Combine(_directory, "editor", "defaults", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.SolidPng(size, SKColors.Green));
        return path;
    }
}
