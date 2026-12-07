using ZZMI.IconsEditor.Import;
using ZZMI.IconsEditor.Localization;
using Xunit;

namespace ZZMI.IconsEditor.Tests;

public sealed class ZipImportTests : IDisposable
{
    private const string AnbyHash = "EA820CF1";
    private readonly ModFixture _mod = new();
    private readonly string _zipPath;
    private readonly Localizer _text;

    public ZipImportTests()
    {
        _zipPath = Path.Combine(_mod.Root, "import.zip");
        _text = new Localizer(Path.Combine(_mod.Root, "settings"));
    }

    public void Dispose() => _mod.Dispose();

    [Fact]
    public void Shared_hash_is_imported_into_both_pyrois_slots()
    {
        var workspace = _mod.Open();
        var plan = Prepare(workspace, ("pack/mod.ini", Ini(ModFixture.PyroisHash, "Pyrois", "pyrois.dds")),
            ("pack/pyrois.dds", TestImages.Dds(8)));

        Assert.Empty(plan.Issues);
        Assert.Equal([ModFixture.PyroisMaleSlot, ModFixture.PyroisFemaleSlot], plan.Matches.Select(match => match.Slot.Name).Order(StringComparer.Ordinal).ToArray());

        workspace.SaveArtworkBatch(plan.Matches.ToDictionary(match => match.Slot, match => match.Png), "Imported");
        foreach (var match in plan.Matches)
            Assert.Equal(match.Png, File.ReadAllBytes(workspace.GetLiveTexture(match.Slot)));
    }

    [Fact]
    public void Applying_a_subset_imports_only_the_chosen_slots()
    {
        var workspace = _mod.Open();
        var plan = Prepare(workspace, ("mod.ini", TestImages.Text(IniText(AnbyHash, "Anby", "anby.dds") + IniText(ModFixture.PyroisHash, "Pyrois", "pyrois.dds"))),
            ("anby.dds", TestImages.Dds(8)), ("pyrois.dds", TestImages.Dds(8)));
        var chosen = plan.Matches.Where(match => match.Hash == AnbyHash).ToArray();
        var others = plan.Matches.Select(match => match.Slot).Except(chosen.Select(match => match.Slot)).ToArray();
        var before = others.Select(slot => File.ReadAllBytes(workspace.GetLiveTexture(slot))).ToArray();

        workspace.SaveArtworkBatch(chosen.ToDictionary(match => match.Slot, match => match.Png), "Imported");

        Assert.Single(chosen);
        Assert.Equal(2, others.Length);
        Assert.Equal(chosen[0].Png, File.ReadAllBytes(workspace.GetLiveTexture(chosen[0].Slot)));
        Assert.Equal(2, workspace.GetIconChoices(chosen[0].Slot).Count);
        Assert.All(others, slot => Assert.Single(workspace.GetIconChoices(slot)));
        Assert.Equal(before, others.Select(slot => File.ReadAllBytes(workspace.GetLiveTexture(slot))).ToArray());
    }

    [Fact]
    public void Shared_hash_with_one_slot_deselected_writes_only_the_other()
    {
        var workspace = _mod.Open();
        var plan = Prepare(workspace, ("pack/mod.ini", Ini(ModFixture.PyroisHash, "Pyrois", "pyrois.dds")),
            ("pack/pyrois.dds", TestImages.Dds(8)));
        var kept = plan.Matches.Single(match => match.Slot.Name == ModFixture.PyroisMaleSlot);
        var skipped = plan.Matches.Single(match => match.Slot.Name == ModFixture.PyroisFemaleSlot);
        var untouched = File.ReadAllBytes(workspace.GetLiveTexture(skipped.Slot));

        workspace.SaveArtworkBatch(new Dictionary<Core.Slot, byte[]> { [kept.Slot] = kept.Png }, "Imported");

        Assert.Equal(kept.Png, File.ReadAllBytes(workspace.GetLiveTexture(kept.Slot)));
        Assert.Equal(untouched, File.ReadAllBytes(workspace.GetLiveTexture(skipped.Slot)));
        Assert.Single(workspace.GetIconChoices(skipped.Slot));
    }

    [Fact]
    public void Imported_png_uses_the_original_chunk_order()
    {
        var plan = Prepare(_mod.Open(), ("mod.ini", Ini(AnbyHash, "Anby", "anby.dds")), ("anby.dds", TestImages.Dds(8)));

        Assert.Equal(["IHDR", "sRGB", "gAMA", "IDAT", "IEND"], TestImages.ChunkTypes(Assert.Single(plan.Matches).Png));
    }

    [Fact]
    public void Overrides_for_unknown_hashes_are_counted_as_unmatched()
    {
        var plan = Prepare(_mod.Open(), ("mod.ini", TestImages.Text(IniText("DEADBEEF", "Other", "other.dds") + IniText(AnbyHash, "Anby", "anby.dds"))),
            ("anby.dds", TestImages.Dds(8)), ("other.dds", TestImages.Dds(8)));

        Assert.Equal(1, plan.Unmatched);
        Assert.Single(plan.Matches);
    }

    [Fact]
    public void Textures_of_unmatched_overrides_are_never_decoded()
    {
        var corrupt = new byte[200];
        "DDS "u8.CopyTo(corrupt);

        var plan = Prepare(_mod.Open(), ("mod.ini", TestImages.Text(IniText("DEADBEEF", "Other", "other.dds") + IniText(AnbyHash, "Anby", "anby.dds"))),
            ("anby.dds", TestImages.Dds(8)), ("other.dds", corrupt));

        Assert.Empty(plan.Issues);
        Assert.Equal(1, plan.Unmatched);
        Assert.Single(plan.Matches);
    }

    [Fact]
    public void Disabled_folders_are_ignored_and_counted()
    {
        var plan = Prepare(_mod.Open(), ("DISABLED_pack/mod.ini", Ini(AnbyHash, "Anby", "anby.dds")),
            ("DISABLED_pack/anby.dds", TestImages.Dds(8)));

        Assert.Equal(1, plan.DisabledIniFiles);
        Assert.Empty(plan.Matches);
    }

    [Theory]
    [InlineData("../evil.ini")]
    [InlineData("/absolute.ini")]
    [InlineData("\\absolute.ini")]
    [InlineData("C:/drive.ini")]
    [InlineData("pack/../../escape.ini")]
    public void Entries_that_leave_the_archive_are_rejected(string name)
    {
        var plan = Prepare(_mod.Open(), (name, Ini(AnbyHash, "Anby", "anby.dds")), ("anby.dds", TestImages.Dds(8)));

        Assert.Empty(plan.Matches);
        Assert.Contains(plan.Issues, issue => issue.Message.Contains(name, StringComparison.Ordinal));
    }

    [Fact]
    public void Texture_path_that_climbs_out_of_the_archive_is_rejected()
    {
        var plan = Prepare(_mod.Open(), ("pack/mod.ini", Ini(AnbyHash, "Anby", "../../secret.dds")), ("secret.dds", TestImages.Dds(8)));

        Assert.Empty(plan.Matches);
        Assert.Single(plan.Issues);
    }

    [Fact]
    public void Corrupt_dds_is_reported_without_aborting_the_import()
    {
        var corrupt = new byte[200];
        "DDS "u8.CopyTo(corrupt);

        var plan = Prepare(_mod.Open(), ("mod.ini", Ini(AnbyHash, "Anby", "anby.dds")), ("anby.dds", corrupt));

        Assert.Empty(plan.Matches);
        Assert.Contains(plan.Issues, issue => issue.Message.Contains("anby.dds", StringComparison.Ordinal));
    }

    private ZipIconPlan Prepare(Core.ModWorkspace workspace, params (string Name, byte[] Content)[] entries)
    {
        File.WriteAllBytes(_zipPath, TestImages.Zip(entries));
        return ZipIconImport.Prepare(_zipPath, workspace.Slots, _text);
    }

    private static byte[] Ini(string hash, string name, string file) => TestImages.Text(IniText(hash, name, file));

    private static string IniText(string hash, string name, string file) =>
        $"[TextureOverride{name}]\nhash = {hash}\nthis = Resource{name}\n\n[Resource{name}]\nfilename = {file}\n\n";
}
