using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Import;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

// Discovery, identity, INI and artwork behavior of the circle/rectangle slots derived from the
// embedded roster. The roster is real data (alice.default.circle = 4c8624e0, 256x256), so the tests
// assert through it.
public sealed class ShapeIconTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-shapes-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string WriteDefault(string relativePath, int size)
    {
        var path = Path.Combine(_directory, "editor", "defaults", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestImages.SolidPng(size, SKColors.Green));
        return path;
    }

    [Fact]
    public void A_joined_menu_slot_gains_circle_and_rectangle_slots_with_roster_identity()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);

        var workspace = ModWorkspace.Open(_directory);

        var circle = Assert.Single(workspace.Slots, slot => slot.Kind == IconKind.Circle);
        var rectangle = Assert.Single(workspace.Slots, slot => slot.Kind == IconKind.Rectangle);
        Assert.Equal("alice.default.circle", circle.Key);
        Assert.Equal("alice.default.circle", circle.Name);
        Assert.Equal("alice.default.rectangle", rectangle.Key);
        Assert.Equal("4C8624E0", circle.Hash);
        Assert.Equal((256, 256), (circle.Width, circle.Height));
        Assert.Equal("93EF2127", rectangle.Hash);
        Assert.Equal("alice", circle.AgentId);
        Assert.Equal("female", circle.Gender);
        Assert.Equal("default", circle.SkinId);
        Assert.Null(circle.LegacyName);
        Assert.Equal("alice.default", workspace.Slots.Single(slot => slot.Kind == IconKind.Menu).Key);
        Assert.Empty(workspace.MigrationIssues);
    }

    [Fact]
    public void The_ini_gains_kind_entries_once_their_textures_exist()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        var before = File.ReadAllText(Path.Combine(_directory, "Icons.ini"));
        Assert.DoesNotContain(".Circle]", before, StringComparison.Ordinal);

        // The 256x256 roster dimensions make the texture buildable; the ini is rebuilt on the next open.
        var png = TestImages.SolidPng(256, SKColors.Red);
        workspace.SaveArtwork(circle, png);
        ModWorkspace.Open(_directory);

        var ini = File.ReadAllText(Path.Combine(_directory, "Icons.ini"));
        Assert.Contains(
            "[TextureOverride.Alice.Default.Circle]\nhash = 4c8624e0\nthis = Resource.Alice.Default.Circle\n",
            ini, StringComparison.Ordinal);
        Assert.Contains("[Resource.Alice.Default.Circle]\nfilename = icons/default/female/alice/default/default.circle.dds",
            ini, StringComparison.Ordinal);
        Assert.Equal(DdsWriter.FromPng(png), File.ReadAllBytes(
            Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds")));
    }

    [Fact]
    public void Unconfigured_kind_slots_stay_out_of_the_ini_and_produce_no_issues()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);

        var workspace = ModWorkspace.Open(_directory);

        Assert.Empty(workspace.MigrationIssues);
        var ini = File.ReadAllText(Path.Combine(_directory, "Icons.ini"));
        Assert.DoesNotContain(".Circle]", ini, StringComparison.Ordinal);
        Assert.DoesNotContain(".Rectangle]", ini, StringComparison.Ordinal);
        Assert.Empty(workspace.GetIconChoices(workspace.Slots.Single(slot => slot.Kind == IconKind.Circle)));
    }

    [Fact]
    public void Roster_rows_for_unknown_characters_are_skipped_without_error()
    {
        WriteDefault("female/nobody/default/default.aaaaaaa1.png", 32);

        var workspace = ModWorkspace.Open(_directory);

        Assert.DoesNotContain(workspace.Slots, slot => slot.AgentId == "nobody" && slot.Kind != IconKind.Menu);
    }

    [Fact]
    public void Existing_menu_identity_survives_a_reopen_unchanged()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);
        WriteDefault("female/alice/skin1/skin1.be5c555f.png", 64);

        var workspace = ModWorkspace.Open(_directory);
        var ini = File.ReadAllText(Path.Combine(_directory, "Icons.ini"));

        Assert.Contains("[TextureOverride.Alice.Default]\nhash = 7bf57b2b\nthis = Resource.Alice.Default\n",
            ini, StringComparison.Ordinal);
        Assert.Contains("[TextureOverride.Alice.Skin1]\nhash = be5c555f\nthis = Resource.Alice.Skin1\n",
            ini, StringComparison.Ordinal);
        Assert.Contains("[Resource.Alice.Default]\nfilename = icons/default/female/alice/default/default.dds",
            ini, StringComparison.Ordinal);

        workspace.SetSlot(workspace.Slots.Single(slot => slot.Kind == IconKind.Menu && slot.SkinId == "skin1"), false);
        var reopened = ModWorkspace.Open(_directory);

        Assert.DoesNotContain("be5c555f", File.ReadAllText(Path.Combine(_directory, "Icons.ini")), StringComparison.Ordinal);
        Assert.False(reopened.GetSwitches().Slots["alice.skin1"]);
        Assert.True(reopened.GetSwitches().Slots["alice.default.circle"]); // kind keys default to enabled
        var circle = reopened.Slots.Single(slot => slot.Kind == IconKind.Circle && slot.SkinId == "default");
        Assert.Equal((256, 256), (circle.Width, circle.Height));
    }

    [Fact]
    public void Saving_then_deleting_the_only_artwork_returns_the_kind_slot_to_unconfigured()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        workspace.SaveArtwork(circle, TestImages.SolidPng(256, SKColors.Red));
        var choice = Assert.Single(workspace.GetIconChoices(circle));
        Assert.False(choice.IsBundled);

        workspace.DeleteArtwork(circle, choice.Id);

        Assert.Empty(workspace.GetIconChoices(circle));
        Assert.False(File.Exists(Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds")));
        Assert.Equal(32, Assert.Single(workspace.Slots, slot => slot.Kind == IconKind.Menu).Width);
    }

    [Fact]
    public void A_zip_texture_matching_a_kind_hash_attaches_to_the_kind_slot()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        // The zip carries the circle hash under a neutral section name; matching is by hash, not name.
        var ini = "[TextureOverride.Imported]\nhash = 4c8624e0\nthis = ResourceImported\n\n[ResourceImported]\nfilename = pack/alice.dds\n";
        var zip = Path.Combine(_directory, "import.zip");
        File.WriteAllBytes(zip, TestImages.Zip(("mod.ini", TestImages.Text(ini)), ("pack/alice.dds", TestImages.Dds(256))));

        var plan = ZipIconImport.Prepare(zip, workspace.Slots, new Localizer(_directory));
        var match = Assert.Single(plan.Matches);
        Assert.Equal(circle.Key, match.Slot.Key);
        Assert.Equal(IconKind.Circle, match.Slot.Kind);

        workspace.SaveArtworkBatch(new Dictionary<Slot, byte[]> { [match.Slot] = match.Png }, "Imported");

        // The batch stores the PNG under a GUID variant id, not the import name; assert through the catalog.
        var catalog = workspace.GetArtwork(match.Slot);
        Assert.Equal(catalog.Variants[0].Id, catalog.Active);
        Assert.True(File.Exists(Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds")));
    }

    [Fact]
    public void A_kind_slot_accepts_both_the_roster_size_and_twice_it()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        // Zip imports convert to the roster dims and the editor renders at 2x; both must save.
        workspace.SaveArtwork(circle, TestImages.SolidPng(256, SKColors.Red));
        var atRenderSize = workspace.SaveArtwork(circle, TestImages.SolidPng(512, SKColors.Blue), null, n => $"Custom {n}", asNew: true);

        Assert.Equal(2, atRenderSize.Variants.Count);
    }

    [Fact]
    public void A_kind_slot_still_rejects_a_size_between_the_roster_size_and_twice_it()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        var error = Assert.Throws<ModException>(() => workspace.SaveArtwork(circle, TestImages.SolidPng(320, SKColors.Red)));

        Assert.Equal("textureSize", error.MessageKey);
    }

    [Fact]
    public void A_menu_slot_rejects_the_render_size_even_when_a_kind_would_accept_it()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);

        // The menu slot's card art is the interop frame: no 2x acceptance there.
        var error = Assert.Throws<ModException>(() => workspace.SaveArtwork(menu, TestImages.SolidPng(64, SKColors.Red)));

        Assert.Equal("textureSize", error.MessageKey);
    }

    [Fact]
    public void A_2x_kind_texture_survives_a_reopen_without_being_flagged_stale()
    {
        WriteDefault("female/alice/default/default.7bf57b2b.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        var png = TestImages.SolidPng(512, SKColors.Red);
        workspace.SaveArtwork(circle, png);

        // The staleness check must compare the DDS against the PNG it encoded from (2x), not the
        // roster dims, or the reopen rebuild would re-encode at a different size forever.
        var reopened = ModWorkspace.Open(_directory);
        Assert.Empty(reopened.MigrationIssues);
        var ddsPath = Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds");
        Assert.Equal(DdsWriter.FromPng(png), File.ReadAllBytes(ddsPath));
    }
}
