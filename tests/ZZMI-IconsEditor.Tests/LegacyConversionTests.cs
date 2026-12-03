using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class LegacyConversionTests : IDisposable
{
    private static readonly string[] SlotNames =
        [ModFixture.AnbySlot, ModFixture.AnbySecondSlot, "CI_Select_008", ModFixture.PyroisMaleSlot, ModFixture.PyroisFemaleSlot];

    // A disabled slot is not in the ini, so without a legacy PNG it gets no icon until it is enabled.
    private static readonly string[] DisabledSlots = [ModFixture.AnbySecondSlot, ModFixture.PyroisMaleSlot];

    private static readonly string[] CustomIconFiles =
    [
        $"editor/variants/{ModFixture.AnbySlot}/catalog.json",
        $"editor/variants/{ModFixture.AnbySlot}/{LegacyFixture.CustomId}.png",
        $"editor/sources/custom/{ModFixture.AnbySlot}/{LegacyFixture.CustomId}.jpg"
    ];

    private readonly List<LegacyFixture> _mods = [];

    public void Dispose() => _mods.ForEach(mod => mod.Dispose());

    [Fact]
    public void An_original_mod_is_converted_in_place_to_the_new_layout()
    {
        var mod = Legacy();

        var workspace = mod.Open();

        Assert.True(workspace.Converted);
        Assert.Empty(workspace.UnknownFiles);
        Assert.Empty(workspace.MigrationIssues);
        Assert.Equal(NewLayout(), LegacyFixture.Tree(mod.Root));
        Assert.All(new[] { "1Select", "TextureEditor", "UserManuals" }, folder => Assert.False(Directory.Exists(mod.PathOf(folder))));
    }

    [Fact]
    public void A_mod_written_by_the_previous_app_version_is_converted_with_its_custom_icon()
    {
        var mod = Legacy(previousApp: true);

        var workspace = mod.Open();

        Assert.Empty(workspace.MigrationIssues.Select(issue => issue.Reason));
        Assert.Empty(workspace.UnknownFiles);
        Assert.Equal(NewLayout(customIcon: true), LegacyFixture.Tree(mod.Root));

        var slot = workspace.Slots.Single(candidate => candidate.Name == ModFixture.AnbySlot);
        var choice = workspace.GetIconChoices(slot).Single(item => item.Id == LegacyFixture.CustomId);
        Assert.True(choice.IsActive);
        Assert.EndsWith(Path.Combine("editor", "sources", "custom", ModFixture.AnbySlot, "custom1.jpg"), choice.SourcePath, StringComparison.Ordinal);
        Assert.Equal($"editor/sources/custom/{ModFixture.AnbySlot}/custom1.jpg", choice.Crop!.Source);
        Assert.Equal(DdsWriter.FromPng(TestImages.SolidPng(ModFixture.TextureSize, SKColors.Green)), File.ReadAllBytes(mod.PathOf("icons", $"{ModFixture.AnbySlot}.dds")));
    }

    [Fact]
    public void Switch_states_carry_over_and_decide_what_the_ini_lists()
    {
        var mod = Legacy();

        var workspace = mod.Open();

        var state = workspace.GetSwitches();
        Assert.False(state.Slots[ModFixture.AnbySecondSlot]);
        Assert.True(state.Characters[ModWorkspace.PyroisFemale]);
        Assert.False(state.Characters[ModWorkspace.PyroisMale]);
        var ini = File.ReadAllText(mod.PathOf("Select.ini"));
        Assert.Contains("icons/CI_Select_055_Female.dds", ini, StringComparison.Ordinal);
        Assert.DoesNotContain("CI_Select_002", ini, StringComparison.Ordinal);
        Assert.DoesNotContain("filename = icons/CI_Select_055.dds", ini, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_file_the_generated_ini_names_exists(bool previousApp)
    {
        var mod = Legacy(previousApp);

        mod.Open();

        var files = ModFixture.IniFiles(mod.Root);
        Assert.NotEmpty(files);
        Assert.All(files, file => Assert.True(File.Exists(file), file));
        Assert.All(files, file => Assert.StartsWith(mod.PathOf("icons") + Path.DirectorySeparatorChar, file, StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_files_are_left_alone_and_reported()
    {
        var mod = Legacy();
        mod.Write(LegacyFixture.Notes, "mine");
        mod.Write("1Select/mine.ini", "[Key]");
        mod.Write("TextureEditor/extra/data.bin", [9]);

        var workspace = mod.Open();

        Assert.Equal(["1Select/mine.ini", "TextureEditor/extra/data.bin", LegacyFixture.Notes], workspace.UnknownFiles);
        Assert.Equal("mine", File.ReadAllText(mod.PathOf(LegacyFixture.Notes)));
        Assert.Equal("[Key]", File.ReadAllText(mod.PathOf("1Select", "mine.ini")));
        Assert.Equal([9], File.ReadAllBytes(mod.PathOf("TextureEditor", "extra", "data.bin")));
        Assert.False(File.Exists(mod.PathOf("manifest.json")));
        Assert.False(File.Exists(mod.PathOf("1Select", "Select.ini")));
        Assert.Empty(Directory.GetFiles(mod.PathOf("TextureEditor"), "*", SearchOption.TopDirectoryOnly));
    }

    [Fact]
    public void A_converted_mod_opens_as_a_current_mod()
    {
        var mod = Legacy();
        mod.Open();

        var again = mod.Open();

        Assert.False(again.Converted);
        Assert.Equal(NewLayout(), LegacyFixture.Tree(mod.Root));
    }

    [Fact]
    public void A_crash_between_the_two_steps_finishes_on_the_next_open()
    {
        var interrupted = Legacy();
        var files = new ModFiles(interrupted.Root);
        var scan = LegacyScan.Of(files, new LegacyMap(ModFixture.Table.Slots, _ => false));
        files.Write(scan.Updates, scan.Copies);
        Assert.False(File.Exists(interrupted.PathOf("Select.ini")));

        interrupted.Open();

        Assert.Equal(NewLayout(), LegacyFixture.Tree(interrupted.Root));
    }

    [Fact]
    public void A_crash_inside_the_first_step_is_rolled_back_before_converting()
    {
        var mod = Legacy();
        var moved = "TextureEditor/defaults/1Select/assets/CI_Select_001.png";
        var backup = "editor/.transaction-work/backup-0";
        mod.Write(backup, LegacyFixture.Default(ModFixture.AnbySlot));
        mod.Write($"editor/defaults/{ModFixture.AnbySlot}.png", "half-written");
        File.Delete(mod.PathOf(moved.Split('/')));
        mod.WriteJournal("editor", (moved, backup), ($"editor/defaults/{ModFixture.AnbySlot}.png", null));

        mod.Open();

        Assert.Equal(NewLayout(), LegacyFixture.Tree(mod.Root));
        Assert.Equal(LegacyFixture.Default(ModFixture.AnbySlot), File.ReadAllBytes(mod.PathOf("editor", "defaults", $"{ModFixture.AnbySlot}.png")));
    }

    [Fact]
    public void A_pending_journal_of_the_old_editor_is_recovered_first()
    {
        var mod = Legacy();
        var live = $"1Select/assets/{ModFixture.AnbySlot}.png";
        var edited = TestImages.SolidPng(ModFixture.TextureSize, SKColors.Yellow);
        mod.Write("TextureEditor/.transaction-work/backup-0", edited);
        mod.Write(live, "half-written");
        mod.WriteJournal("TextureEditor", (live, "TextureEditor/.transaction-work/backup-0"));

        var workspace = mod.Open();

        var slot = workspace.Slots.Single(candidate => candidate.Name == ModFixture.AnbySlot);
        Assert.Equal(edited, File.ReadAllBytes(workspace.GetLiveTexture(slot)));
        Assert.Empty(workspace.UnknownFiles);
        Assert.False(Directory.Exists(mod.PathOf("TextureEditor")));
    }

    [Fact]
    public void An_edit_that_only_existed_as_the_live_png_is_kept_as_a_variant()
    {
        var mod = Legacy();
        var edited = TestImages.SolidPng(ModFixture.TextureSize, SKColors.Yellow);
        mod.Write($"1Select/assets/{ModFixture.AnbySlot}.png", edited);

        var workspace = mod.Open();

        var slot = workspace.Slots.Single(candidate => candidate.Name == ModFixture.AnbySlot);
        Assert.Equal(edited, File.ReadAllBytes(workspace.GetLiveTexture(slot)));
        Assert.Contains(workspace.GetIconChoices(slot), choice => choice.Id == ModWorkspace.PreviousVariant);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_slot_that_cannot_be_converted_is_reported_and_keeps_its_file(bool corrupt)
    {
        var mod = Legacy();
        var broken = corrupt ? "not a png"u8.ToArray() : TestImages.SolidPng(ModFixture.TextureSize / 2, SKColors.Red);
        var path = $"1Select/assets/{ModFixture.AnbySlot}.png";
        mod.Write(path, broken);

        var workspace = mod.Open();

        var issue = Assert.Single(workspace.MigrationIssues);
        Assert.Equal(ModFixture.AnbySlot, issue.Slot.Name);
        Assert.Equal(broken, File.ReadAllBytes(mod.PathOf(path.Split('/'))));
        Assert.Equal([path], workspace.UnknownFiles);
        Assert.False(File.Exists(mod.PathOf("icons", $"{ModFixture.AnbySlot}.dds")));
        Assert.True(File.Exists(mod.PathOf("icons", "CI_Select_008.dds")));
        Assert.DoesNotContain(ModFixture.AnbySlot, File.ReadAllText(mod.PathOf("Select.ini")), StringComparison.Ordinal);
        Assert.True(workspace.GetSwitches().Slots[ModFixture.AnbySlot]);
    }

    [Fact]
    public void Only_a_folder_with_a_known_marker_is_a_mod()
    {
        using var empty = new LegacyFixture();
        var root = Directory.CreateTempSubdirectory("zzmi-empty-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "Select.ini"), "");

            Assert.Equal(ModKind.None, ModLayout.Detect(root));
            var error = Assert.Throws<ModException>(() => ModWorkspace.Open(root, ModFixture.Table));
            Assert.Equal("notAMod", error.MessageKey);

            Directory.CreateDirectory(Path.Combine(root, "editor"));
            Assert.Equal(ModKind.Current, ModLayout.Detect(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        Assert.Equal(ModKind.Legacy, ModLayout.Detect(empty.Root));
    }

    private LegacyFixture Legacy(bool previousApp = false)
    {
        var mod = new LegacyFixture(previousApp);
        _mods.Add(mod);
        return mod;
    }

    private static string[] NewLayout(bool customIcon = false) =>
        [.. new[] { "Select.ini", "editor/.lock", "editor/sources/anby.png", "editor/state.json" }
            .Concat(SlotNames.Select(name => $"editor/defaults/{name}.png"))
            .Concat(SlotNames.Where(name => !customIcon || !DisabledSlots.Contains(name)).Select(name => $"icons/{name}.dds"))
            .Concat(customIcon ? CustomIconFiles : [])
            .Order(StringComparer.Ordinal)];
}
