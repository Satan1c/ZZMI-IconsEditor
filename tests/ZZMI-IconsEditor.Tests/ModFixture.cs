using System.Text.Json;
using System.Text.RegularExpressions;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

/// <summary>A throwaway copy of the checked-in mod fixture, deleted on dispose.</summary>
internal sealed class ModFixture : IDisposable
{
    internal const string AnbySlot = "CI_Icon_001";
    internal const string AnbySecondSlot = "CI_Icon_002";
    internal const string PyroisMaleSlot = "CI_Icon_055";
    internal const string PyroisFemaleSlot = "CI_Icon_055_Female";
    internal const string PyroisHash = "8108A7B1";
    internal const int TextureSize = 64;

    private static readonly string FixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures");

    // Five 64 px slots keep encoding fast in tests of the original layout.
    internal static SlotTable Table { get; } = ReadTable();

    internal ModFixture()
    {
        Root = Directory.CreateTempSubdirectory("zzmi-fixture-").FullName;
        CopyDirectory(FixtureRoot, Root);
    }

    internal string Root { get; }

    internal ModWorkspace Open() => ModWorkspace.Open(Root, Table);

    internal string PathOf(params string[] parts) => Path.Combine([Root, .. parts]);

    internal Slot SlotOf(ModWorkspace workspace, string name) => workspace.Slots.Single(slot => slot.Name == name);

    public void Dispose() => Directory.Delete(Root, recursive: true);

    internal static string TestData(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", name);

    // The files Icons.ini names, resolved the way 3DMigoto does: relative to the ini.
    internal static string[] IniFiles(string root) =>
        [.. Regex.Matches(File.ReadAllText(Path.Combine(root, "Icons.ini")), @"^filename = (.+)$", RegexOptions.Multiline)
            .Select(match => Path.Combine(root, match.Groups[1].Value.Trim()))];

    private static SlotTable ReadTable()
    {
        using var stream = File.OpenRead(TestData("slots.json"));
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var data = JsonSerializer.Deserialize<FixtureTable>(stream, options)!;
        var agents = data.Agents.Select(row => new Agent(row.Id, row.Gender, row.Skins.Select(id => new Skin(id)).ToList()));
        var slots = data.Slots.Select(row => new Slot(row.File, row.Hash, row.Agent, row.Skin, row.Width, row.Height, row.Crop,
            BundledDefault(row.File))).ToArray();

        return new SlotTable(agents.ToArray(), slots.ToArray());
    }

    // Discovery fills DefaultFile for every bundled portrait; the fixture table must match or the
    // HasArtworkSource guards treat the injected slots as unconfigured. ModLayout.Default prefixes
    // the editor/defaults directory, so DefaultFile is the file name relative to it, extension included.
    private static string? BundledDefault(string file) =>
        File.Exists(Path.Combine(FixtureRoot, "editor", "defaults", file + ".png")) ? file + ".png" : null;

    private sealed record FixtureTable(AgentRow[] Agents, SlotRow[] Slots);
    private sealed record AgentRow(string Id, string Gender, string[] Skins);
    private sealed record SlotRow(string File, string Hash, string Agent, string Skin, int Width, int Height, int[] Crop);

    // Bundled portraits ship with the mod, older than any texture the editor generates from them; the
    // staleness rebuild compares a bundled PNG's timestamp against the DDS, so the copy must not look newer
    // than a DDS the test pinned to an old sentinel. A fixed epoch date keeps that ordering stable.
    private static readonly DateTime BundledEpoch = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static void CopyDirectory(string source, string destination)
    {
        foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            File.Copy(file, target);
            if (IsBundledDefault(source, file))
                File.SetLastWriteTimeUtc(target, BundledEpoch);
        }
    }

    private static bool IsBundledDefault(string source, string file) =>
        Path.GetRelativePath(source, file).StartsWith(Path.Combine("editor", "defaults") + Path.DirectorySeparatorChar,
            StringComparison.Ordinal);
}
