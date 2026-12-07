using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Import;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

public sealed class SlotTableTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-slots-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_fresh_app_folder_discovers_portraits_and_generates_the_ini()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.1_2_31_32.png", 32);
        WriteDefault("female/alice/skin1/skin1.be5c555f.png", 64);

        var workspace = ModWorkspace.Open(_directory);

        var agent = Assert.Single(workspace.Agents);
        Assert.Equal("alice", agent.Id);
        Assert.Equal("female", agent.Gender);
        Assert.Equal(new[] { "default", "skin1" }, agent.Skins.Select(skin => skin.Id).Order());

        var first = Assert.Single(workspace.Slots.Where(slot => slot.Kind == IconKind.Menu), slot => slot.SkinId == "default");
        Assert.Equal((32, 32), (first.Width, first.Height));
        Assert.Equal("alice.default", first.Key);
        Assert.Equal(new[] { 1, 2, 31, 32 }, first.DefaultSourceCrop);
        var textures = ModFixture.IniFiles(_directory);
        Assert.Equal(2, textures.Length);
        Assert.All(textures, path => Assert.True(File.Exists(path), path));

        var ini = File.ReadAllText(Path.Combine(_directory, "Icons.ini"));
        Assert.Contains("[TextureOverride.Alice.Default]\nhash = 7bf57b2b\nthis = Resource.Alice.Default\n", ini, StringComparison.Ordinal);
        Assert.Contains("[TextureOverride.Alice.Skin1]\nhash = be5c555f\nthis = Resource.Alice.Skin1\n", ini, StringComparison.Ordinal);
        Assert.Contains("[Resource.Alice.Default]\nfilename = icons/default/female/alice/default/default.dds", ini, StringComparison.Ordinal);
        Assert.Contains("[Resource.Alice.Skin1]\nfilename = icons/default/female/alice/skin1/skin1.dds", ini, StringComparison.Ordinal);

        workspace.SetSlot(first, false);
        var reopened = ModWorkspace.Open(_directory);

        Assert.Equal(6, reopened.Slots.Count);
        Assert.False(reopened.GetSwitches().Slots[first.Key]);
        Assert.DoesNotContain("7bf57b2b", File.ReadAllText(Path.Combine(_directory, "Icons.ini")));
    }

    [Fact]
    public void Numbered_defaults_migrate_even_when_the_ini_has_no_enabled_slots()
    {
        var oldDefault = WriteDefault("CI_Icon_001.png", 64);
        File.WriteAllText(Path.Combine(_directory, "Icons.ini"), "namespace = CleanIconPack\n");
        File.WriteAllText(Path.Combine(_directory, "editor", "state.json"), """{"schema_version":11,"slots":{"CI_Icon_001":false}}""");

        var workspace = ModWorkspace.Open(_directory);

        var slot = Assert.Single(workspace.Slots);
        Assert.Equal(("anby", "default"), (slot.AgentId, slot.SkinId));
        Assert.Equal("ea820cf1", slot.Hash, ignoreCase: true);
        Assert.False(workspace.GetSwitches().Slots[slot.Key]);
        Assert.False(File.Exists(oldDefault));
        Assert.True(File.Exists(workspace.GetDefaultTexture(slot)));

        var reopened = ModWorkspace.Open(_directory);
        Assert.Contains(reopened.Slots, item => item.Key == slot.Key);
        Assert.False(reopened.GetSwitches().Slots[slot.Key]);
    }

    [Fact]
    public void Refresh_preserves_switches_for_removed_portraits_and_rebuilds_changed_defaults()
    {
        const string first = "female/anby/default/default.ea820cf1.png";
        const string second = "female/anby/extra/extra.abcdef02.png";
        var firstPath = WriteDefault(first, 32);
        var secondPath = WriteDefault(second, 32);
        var workspace = ModWorkspace.Open(_directory);
        workspace.SetSlot(workspace.Slots.Single(slot => slot.SkinId == "extra"), false);

        File.Delete(secondPath);
        Assert.Equal(3, ModWorkspace.Open(_directory).Slots.Count);

        WriteDefault(second, 32);
        var replacement = TestImages.SolidPng(32, SKColors.Red);
        var dds = Path.Combine(_directory, "icons", "default", "female", "anby", "default", "default.dds");
        File.SetLastWriteTimeUtc(dds, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.WriteAllBytes(firstPath, replacement);

        var reopened = ModWorkspace.Open(_directory);
        Assert.False(reopened.GetSwitches().Slots["anby.extra"]);
        Assert.Equal(
            DdsWriter.FromPng(replacement),
            File.ReadAllBytes(dds));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bundled_named_defaults_can_be_installed_over_numbered_defaults(bool legacy)
    {
        var named = WriteDefault("female/anby/default/default.ea820cf1.png", 32);
        var oldDefault = legacy
            ? Path.Combine(_directory, "TextureEditor", "defaults", "1Icons", "assets", "CI_Icon_001.png")
            : Path.Combine(_directory, "editor", "defaults", "CI_Icon_001.png");
        Directory.CreateDirectory(Path.GetDirectoryName(oldDefault)!);
        File.WriteAllBytes(oldDefault, TestImages.SolidPng(64, SKColors.Red));

        var state = legacy ? Path.Combine(_directory, "mod_state.json") : Path.Combine(_directory, "editor", "state.json");
        File.WriteAllText(state, """{"schema_version":11,"slots":{"CI_Icon_001":false}}""");

        var workspace = ModWorkspace.Open(_directory);

        Assert.Equal(3, workspace.Slots.Count);
        var slot = workspace.Slots.Single(item => item.Key == "anby.default");
        var actual = workspace.GetDefaultTexture(slot);
        Assert.EndsWith(Path.Combine("female", "anby", "default", Path.GetFileName(named)), actual, StringComparison.Ordinal);
        Assert.Equal(TestImages.SolidPng(32, SKColors.Green), File.ReadAllBytes(actual));
        Assert.Equal(32, slot.Width);
        Assert.False(workspace.GetSwitches().Slots[slot.Key]);
        Assert.True(File.Exists(oldDefault));
    }

    [Fact]
    public void Named_output_keeps_switches_and_croppable_artwork_from_numbered_slots()
    {
        WriteDefault("female/anby/default/CI_Icon_001.EA820CF1.png", 32);
        var variantPath = Path.Combine(_directory, "editor", "variants", "CI_Icon_001");
        var sourceRelative = "editor/sources/custom/CI_Icon_001/custom1.png";
        var sourcePath = Path.Combine(_directory, sourceRelative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(variantPath);
        Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
        var edit = TestImages.SolidPng(32, SKColors.Red);
        File.WriteAllBytes(Path.Combine(variantPath, "custom1.png"), edit);
        File.WriteAllBytes(sourcePath, edit);
        File.WriteAllText(Path.Combine(variantPath, "catalog.json"),
            $$$"""
            {"active":"custom1","variants":[{"id":"custom1","name":"Custom","crop":{"source":"{{{sourceRelative}}}","zoom":1,"x":0,"y":0,"partial":false}}]}
            """);
        File.WriteAllText(Path.Combine(_directory, "editor", "state.json"),
            """{"schema_version":11,"slots":{"CI_Icon_001":false}}""");

        var workspace = ModWorkspace.Open(_directory);
        var slot = workspace.Slots.Single(item => item.Key == "anby.default");

        Assert.Equal("anby.default", slot.Key);
        Assert.False(workspace.GetSwitches().Slots[slot.Key]);
        var custom = Assert.Single(workspace.GetIconChoices(slot), choice => choice.IsActive);
        Assert.Equal("custom1", custom.Id);
        Assert.NotNull(custom.SourcePath);
        Assert.Equal(edit, File.ReadAllBytes(custom.SourcePath));
        Assert.NotNull(custom.Crop);

        workspace.SetSlot(slot, true);
        var dds = Path.Combine(_directory, "icons", "default", "female", "anby", "default", "default.dds");
        Assert.Equal(DdsWriter.FromPng(edit), File.ReadAllBytes(dds));
    }

    [Theory]
    [InlineData("ResourceCI_Icon_055_Female", "portrait.dds")]
    [InlineData("ResourceImported", "icons/default/female/pyrois-female/default/default.dds")]
    public void Shared_hash_import_can_target_old_resources_or_named_dds_paths(string resource, string filename)
    {
        WriteDefault("male/pyrois-male/default/default.8108a7b1.png", 32);
        WriteDefault("female/pyrois-female/default/default.8108a7b1.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var zip = Path.Combine(_directory, "import.zip");
        var ini = $"[TextureOverride.Imported]\nhash = 8108a7b1\nthis = {resource}\n\n[{resource}]\nfilename = {filename}\n";
        File.WriteAllBytes(zip, TestImages.Zip(("Icons.ini", TestImages.Text(ini)), (filename, TestImages.Dds(8))));

        var plan = ZipIconImport.Prepare(zip, workspace.Slots, new Localizer(_directory));

        Assert.Empty(plan.Issues);
        Assert.Equal(ModWorkspace.PyroisFemale, Assert.Single(plan.Matches).Slot.AgentId);
    }

    [Fact]
    public void Duplicate_slot_files_leave_the_existing_ini_intact()
    {
        WriteDefault("female/anby/default/default.ea820cf1.png", 32);
        WriteDefault("female/anby/default/default.ea820cf2.png", 32);
        var ini = Path.Combine(_directory, "Icons.ini");
        File.WriteAllText(ini, "original");

        Assert.Throws<ModException>(() => ModWorkspace.Open(_directory));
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
