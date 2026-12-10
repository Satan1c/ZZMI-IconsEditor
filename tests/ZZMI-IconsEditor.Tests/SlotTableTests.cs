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
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.1_2_31_32.png", 32);
        TestImages.WriteDefault(_directory, "female/alice/skin1/skin1.menu.be5c555f.png", 64);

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

        var ini = File.ReadAllText(Path.Combine(_directory, "Menu.ini"));
        Assert.Contains("[TextureOverride.Alice.Default]\nhash = 7bf57b2b\nmatch_priority = 9999\nthis = Resource.Alice.Default\n", ini, StringComparison.Ordinal);
        Assert.Contains("[TextureOverride.Alice.Skin1]\nhash = be5c555f\nmatch_priority = 9999\nthis = Resource.Alice.Skin1\n", ini, StringComparison.Ordinal);
        var overrides = ini.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Where(section => section.StartsWith("[TextureOverride", StringComparison.Ordinal));
        Assert.All(overrides, section => Assert.Contains("\nmatch_priority = 9999\n", section, StringComparison.Ordinal));
        Assert.Contains("[Resource.Alice.Default]\nfilename = icons/default/female/alice/default/default.dds", ini, StringComparison.Ordinal);
        Assert.Contains("[Resource.Alice.Skin1]\nfilename = icons/default/female/alice/skin1/skin1.dds", ini, StringComparison.Ordinal);

        workspace.SetSlot(first, false);
        var reopened = ModWorkspace.Open(_directory);

        Assert.Equal(2, reopened.Slots.Count);
        Assert.False(reopened.GetSwitches().Slots[first.Key]);
        Assert.DoesNotContain("7bf57b2b", File.ReadAllText(Path.Combine(_directory, "Menu.ini")));
    }

    [Fact]
    public void Refresh_preserves_switches_for_removed_portraits_and_rebuilds_changed_defaults()
    {
        const string first = "female/anby/default/default.menu.ea820cf1.png";
        const string second = "female/anby/extra/extra.menu.abcdef02.png";
        var firstPath = TestImages.WriteDefault(_directory, first, 32);
        var secondPath = TestImages.WriteDefault(_directory, second, 32);
        var workspace = ModWorkspace.Open(_directory);
        workspace.SetSlot(workspace.Slots.Single(slot => slot.SkinId == "extra"), false);

        File.Delete(secondPath);
        Assert.Single(ModWorkspace.Open(_directory).Slots);

        TestImages.WriteDefault(_directory, second, 32);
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

    [Fact]
    public void Shared_hash_import_can_target_a_named_dds_path()
    {
        const string resource = "ResourceImported";
        const string filename = "icons/default/female/pyrois-female/default/default.dds";
        TestImages.WriteDefault(_directory, "male/pyrois-male/default/default.menu.8108a7b1.png", 32);
        TestImages.WriteDefault(_directory, "female/pyrois-female/default/default.menu.8108a7b1.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var zip = Path.Combine(_directory, "import.zip");
        var ini = $"[TextureOverride.Imported]\nhash = 8108a7b1\nthis = {resource}\n\n[{resource}]\nfilename = {filename}\n";
        File.WriteAllBytes(zip, TestImages.Zip(("mod.ini", TestImages.Text(ini)), (filename, TestImages.Dds(8))));

        var plan = ZipIconImport.Prepare(zip, workspace.Slots, new Localizer(_directory));

        Assert.Empty(plan.Issues);
        Assert.Equal(ModWorkspace.PyroisFemale, Assert.Single(plan.Matches).Slot.AgentId);
    }

    [Fact]
    public void An_older_ini_listing_known_hashes_is_superseded_by_the_shape_inis()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        var old = Path.Combine(_directory, "old.ini");
        File.WriteAllText(old, "[TextureOverrideOld]\nhash = 7BF57B2B\nthis = ResourceOld\n");
        var unrelated = Path.Combine(_directory, "unrelated.ini");
        File.WriteAllText(unrelated, "[TextureOverrideOther]\nhash = deadbeef\n");

        ModWorkspace.Open(_directory);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(unrelated));
        Assert.True(File.Exists(Path.Combine(_directory, "Menu.ini")));
        Assert.False(File.Exists(Path.Combine(_directory, "Circle.ini")));
        Assert.False(File.Exists(Path.Combine(_directory, "Rectangle.ini")));
    }

    [Fact]
    public void An_ini_mixing_known_and_foreign_hashes_is_kept()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        var mixed = Path.Combine(_directory, "mixed.ini");
        File.WriteAllText(mixed, "[TextureOverrideOurs]\nhash = 7bf57b2b\n\n[TextureOverrideTheirs]\nhash = deadbeef\n");

        ModWorkspace.Open(_directory);

        Assert.True(File.Exists(mixed));
    }

    [Fact]
    public void An_ini_without_any_hashes_is_kept()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        var plain = Path.Combine(_directory, "plain.ini");
        File.WriteAllText(plain, "[Constants]\nglobal $active = 1\n");

        ModWorkspace.Open(_directory);

        Assert.True(File.Exists(plain));
    }

    [Fact]
    public void An_ini_in_a_subfolder_listing_only_known_hashes_is_kept()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        var nested = Path.Combine(_directory, "sub", "nested.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(nested)!);
        File.WriteAllText(nested, "[TextureOverrideOld]\nhash = 7bf57b2b\n");

        ModWorkspace.Open(_directory);

        Assert.True(File.Exists(nested));
    }

    [Fact]
    public void Duplicate_slot_files_leave_the_existing_ini_intact()
    {
        TestImages.WriteDefault(_directory, "female/anby/default/default.menu.ea820cf1.png", 32);
        TestImages.WriteDefault(_directory, "female/anby/default/default.menu.ea820cf2.png", 32);
        var ini = Path.Combine(_directory, "Menu.ini");
        File.WriteAllText(ini, "original");

        Assert.Throws<ModException>(() => ModWorkspace.Open(_directory));
        Assert.Equal("original", File.ReadAllText(ini));
    }
}
