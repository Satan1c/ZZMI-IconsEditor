using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Import;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

// Discovery, identity, INI and artwork behavior of the circle/rectangle slots discovered from
// <skin>.<shape>.<HASH>.png files (alice.default.circle = 4c8624e0, 256x256).
public sealed class ShapeIconTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-shapes-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Optional_shapes_are_previewable_without_exporting_until_enabled()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        Assert.True(File.Exists(Path.Combine(_directory, "Menu.ini")));
        Assert.False(File.Exists(Path.Combine(_directory, "Circle.ini")));
        Assert.False(File.Exists(Path.Combine(_directory, "Rectangle.ini")));
        Assert.False(workspace.HasGameTexture(circle));
        Assert.False(workspace.HasGameTexture(rectangle));
        Assert.False(Directory.Exists(Path.Combine(_directory, "editor", "rendered-defaults")));
        Assert.Equal(SwitchState.On, workspace.GetCharacterState(workspace.Agents.Single()));

        workspace.EnsureDefaultIcon(circle);
        var bundled = Assert.Single(workspace.GetIconChoices(circle));
        using var preview = SKBitmap.Decode(Crop.Upright(bundled.ImagePath, 512));
        Assert.Equal((512, 512), (preview.Width, preview.Height));
        Assert.Equal(0, preview.GetPixel(0, 0).Alpha);
        Assert.Equal(SKColors.Green, preview.GetPixel(256, 256));
        Assert.False(workspace.HasGameTexture(circle));

        workspace.SetCharacter("alice", false);
        workspace.SetCharacter("alice", true);
        Assert.False(workspace.HasGameTexture(circle));
        Assert.False(workspace.HasGameTexture(rectangle));

        workspace.SetSlot(circle, true);
        var reopened = ModWorkspace.Open(_directory);
        Assert.True(reopened.GetSwitches().IsEnabled(circle));
        Assert.True(File.Exists(Path.Combine(_directory, "Circle.ini")));
        Assert.Equal(DdsWriter.FromPng(File.ReadAllBytes(bundled.ImagePath)), File.ReadAllBytes(
            Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds")));
        Assert.False(reopened.HasGameTexture(rectangle));
        Assert.False(File.Exists(Path.Combine(_directory, "Rectangle.ini")));
    }

    [Fact]
    public void Legacy_state_with_no_shape_switches_does_not_enable_new_pyrois_shapes()
    {
        TestImages.WriteDefault(_directory, "male/pyrois-male/default/default.menu.8108a7b1.png", 32);
        TestImages.WriteDefault(_directory, "male/pyrois-male/default/default.rectangle.93ef2127.png", 128, 64);
        File.WriteAllText(Path.Combine(_directory, "editor", "state.json"), """{"schema_version":3}""");

        var workspace = ModWorkspace.Open(_directory);
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);
        var rectangle = workspace.Slots.Single(slot => slot.Kind == IconKind.Rectangle);

        Assert.True(workspace.GetSwitches().IsEnabled(menu));
        Assert.False(workspace.GetSwitches().IsEnabled(rectangle));
        Assert.False(workspace.HasGameTexture(rectangle));
        Assert.False(File.Exists(Path.Combine(_directory, "Rectangle.ini")));
    }

    [Theory]
    [InlineData(128)]
    [InlineData(164)]
    public void The_bundled_rectangle_keeps_its_framing_and_exports_the_current_cutout(int sourceWidth)
    {
        var path = TestImages.WriteDefault(_directory, "female/alice/default/default.rectangle.93ef2127.png", sourceWidth, 64);
        using var source = new SKBitmap(sourceWidth, 64);
        using var canvas = new SKCanvas(source);
        using var red = new SKPaint { Color = SKColors.Red };
        canvas.Clear(SKColors.Blue);
        canvas.DrawRect(0, 0, sourceWidth, 32, red);
        var original = Crop.Encode(source);
        File.WriteAllBytes(path, original);

        var workspace = ModWorkspace.Open(_directory);
        var slot = Assert.Single(workspace.Slots);
        var dds = Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.rectangle.dds");
        Directory.CreateDirectory(Path.GetDirectoryName(dds)!);
        File.WriteAllBytes(dds, DdsWriter.FromPng(original));

        workspace.SetSlot(slot, true);

        var bundled = Assert.Single(workspace.GetIconChoices(slot));
        using var preview = SKBitmap.Decode(Crop.Upright(bundled.ImagePath, 256));
        Assert.Equal((256, 128), (preview.Width, preview.Height));
        Assert.Equal(0, preview.GetPixel(25, 8).Alpha);
        Assert.Equal(SKColors.Blue, preview.GetPixel(128, 8));
        Assert.Equal(SKColors.Red, preview.GetPixel(40, 120));
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal(DdsWriter.FromPng(File.ReadAllBytes(bundled.ImagePath)), File.ReadAllBytes(dds));
    }

    [Fact]
    public void A_skin_with_all_three_files_has_a_slot_per_shape_with_the_file_identity()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);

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
        Assert.Equal("alice.default", workspace.Slots.Single(slot => slot.Kind == IconKind.Menu).Key);
        Assert.Empty(workspace.MigrationIssues);
    }

    [Fact]
    public void The_ini_lists_a_discovered_shape_and_a_saved_artwork_replaces_its_texture()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        workspace.SetSlot(circle, true);
        Assert.Contains("[TextureOverride.Alice.Default.Circle]", File.ReadAllText(Path.Combine(_directory, "Circle.ini")), StringComparison.Ordinal);

        var png = TestImages.SolidPng(256, SKColors.Red);
        workspace.SaveArtwork(circle, png);
        ModWorkspace.Open(_directory);

        var ini = File.ReadAllText(Path.Combine(_directory, "Circle.ini"));
        Assert.Contains(
            "[TextureOverride.Alice.Default.Circle]\nhash = 4c8624e0\nmatch_priority = 9999\nthis = Resource.Alice.Default.Circle\n",
            ini, StringComparison.Ordinal);
        Assert.Contains("[Resource.Alice.Default.Circle]\nfilename = icons/default/female/alice/default/default.circle.dds",
            ini, StringComparison.Ordinal);
        Assert.Equal(DdsWriter.FromPng(png), File.ReadAllBytes(
            Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds")));
    }

    [Fact]
    public void A_shape_slot_exists_only_when_its_file_exists_and_takes_its_size_from_the_png()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefault(_directory, "female/alice/default/default.circle.4c8624e0.png", 128, 128);

        var workspace = ModWorkspace.Open(_directory);

        var circle = Assert.Single(workspace.Slots, slot => slot.Kind == IconKind.Circle);
        Assert.Equal((128, 128), (circle.Width, circle.Height));
        Assert.Equal((256, 256), circle.RenderSize);
        Assert.DoesNotContain(workspace.Slots, slot => slot.Kind == IconKind.Rectangle);
        Assert.Empty(workspace.MigrationIssues);
    }

    [Theory]
    [InlineData("menu", "")]
    [InlineData("circle", "")]
    [InlineData("rectangle", "")]
    [InlineData("menu", ".1_2_31_32")]
    [InlineData("circle", ".1_2_31_32")]
    [InlineData("rectangle", ".1_2_31_32")]
    public void Every_shape_parses_with_and_without_the_crop_suffix(string shape, string crop)
    {
        TestImages.WriteDefault(_directory, $"female/alice/default/default.{shape}.7bf57b2b{crop}.png", 32);

        var workspace = ModWorkspace.Open(_directory);

        var slot = Assert.Single(workspace.Slots);
        Assert.Equal(shape, slot.Kind.Token());
        Assert.Equal("7BF57B2B", slot.Hash);
        Assert.Equal(crop.Length == 0 ? null : new[] { 1, 2, 31, 32 }, slot.DefaultSourceCrop);
    }

    [Fact]
    public void A_file_without_a_shape_token_is_rejected()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.7bf57b2b.png", 32);

        Assert.Throws<ModException>(() => ModWorkspace.Open(_directory));
    }

    [Fact]
    public void A_new_agent_folder_appears_after_a_refresh_without_code_or_data_changes()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        var workspace = ModWorkspace.Open(_directory);
        Assert.Single(workspace.Agents);

        TestImages.WriteDefault(_directory, "male/newcomer/skin1/skin1.menu.11111111.png", 32);
        TestImages.WriteDefault(_directory, "male/newcomer/skin1/skin1.circle.22222222.png", 64, 64);
        TestImages.WriteDefault(_directory, "male/newcomer/skin1/skin1.rectangle.33333333.png", 64, 32);
        var refreshed = ModWorkspace.Open(_directory);

        var agent = Assert.Single(refreshed.Agents, candidate => candidate.Id == "newcomer");
        Assert.Equal("male", agent.Gender);
        Assert.Equal(3, refreshed.Slots.Count(slot => slot.AgentId == "newcomer"));
        var rectangle = Assert.Single(refreshed.Slots, slot => slot.AgentId == "newcomer" && slot.Kind == IconKind.Rectangle);
        Assert.Equal((64, 32), (rectangle.Width, rectangle.Height));
        Assert.False(File.Exists(Path.Combine(_directory, "Circle.ini")));
        refreshed.SetSlot(refreshed.Slots.Single(slot => slot.Kind == IconKind.Circle), true);
        Assert.Contains("hash = 22222222", File.ReadAllText(Path.Combine(_directory, "Circle.ini")), StringComparison.Ordinal);
    }

    [Fact]
    public void Existing_menu_identity_survives_a_reopen_unchanged()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
        TestImages.WriteDefault(_directory, "female/alice/skin1/skin1.menu.be5c555f.png", 64);

        var workspace = ModWorkspace.Open(_directory);
        var ini = File.ReadAllText(Path.Combine(_directory, "Menu.ini"));

        Assert.Contains("[TextureOverride.Alice.Default]\nhash = 7bf57b2b\nmatch_priority = 9999\nthis = Resource.Alice.Default\n",
            ini, StringComparison.Ordinal);
        Assert.Contains("[TextureOverride.Alice.Skin1]\nhash = be5c555f\nmatch_priority = 9999\nthis = Resource.Alice.Skin1\n",
            ini, StringComparison.Ordinal);
        Assert.Contains("[Resource.Alice.Default]\nfilename = icons/default/female/alice/default/default.dds",
            ini, StringComparison.Ordinal);

        workspace.SetSlot(workspace.Slots.Single(slot => slot.Kind == IconKind.Menu && slot.SkinId == "skin1"), false);
        var reopened = ModWorkspace.Open(_directory);

        Assert.DoesNotContain("be5c555f", File.ReadAllText(Path.Combine(_directory, "Menu.ini")), StringComparison.Ordinal);
        Assert.False(reopened.GetSwitches().Slots["alice.skin1"]);
        Assert.False(reopened.GetSwitches().Slots["alice.default.circle"]);
        var circle = reopened.Slots.Single(slot => slot.Kind == IconKind.Circle && slot.SkinId == "default");
        Assert.Equal((256, 256), (circle.Width, circle.Height));
    }

    [Fact]
    public void Deleting_the_only_custom_artwork_returns_the_shape_slot_to_its_bundled_file()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        workspace.SaveArtwork(circle, TestImages.SolidPng(256, SKColors.Red));
        var choice = Assert.Single(workspace.GetIconChoices(circle), candidate => !candidate.IsBundled);

        workspace.DeleteArtwork(circle, choice.Id);

        Assert.Single(workspace.GetIconChoices(circle), candidate => candidate.IsBundled && candidate.IsActive);
        Assert.True(File.Exists(Path.Combine(_directory, "icons", "default", "female", "alice", "default", "default.circle.dds")));
        Assert.Equal(32, Assert.Single(workspace.Slots, slot => slot.Kind == IconKind.Menu).Width);
    }

    [Fact]
    public void A_zip_texture_matching_a_kind_hash_attaches_to_the_kind_slot()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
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
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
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
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
        var workspace = ModWorkspace.Open(_directory);
        var circle = workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);

        var error = Assert.Throws<ModException>(() => workspace.SaveArtwork(circle, TestImages.SolidPng(320, SKColors.Red)));

        Assert.Equal("textureSize", error.MessageKey);
    }

    [Fact]
    public void A_menu_slot_rejects_the_render_size_even_when_a_kind_would_accept_it()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
        var workspace = ModWorkspace.Open(_directory);
        var menu = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);

        // The menu slot's card art is the interop frame: no 2x acceptance there.
        var error = Assert.Throws<ModException>(() => workspace.SaveArtwork(menu, TestImages.SolidPng(64, SKColors.Red)));

        Assert.Equal("textureSize", error.MessageKey);
    }

    [Fact]
    public void A_2x_kind_texture_survives_a_reopen_without_being_flagged_stale()
    {
        TestImages.WriteDefault(_directory, "female/alice/default/default.menu.7bf57b2b.png", 32);
        TestImages.WriteDefaultIcons(_directory);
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
