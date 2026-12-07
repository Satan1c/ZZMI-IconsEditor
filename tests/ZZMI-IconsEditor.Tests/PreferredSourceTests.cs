using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

// PreferredKindSource and the GetFullImage portrait resolution behind it decide what the seed and
// adjust paths render from: the agent's full portrait when one exists (the current layout's
// editor/sources, or the web editor's TextureEditor/sources while a legacy mod is unconverted),
// otherwise nothing (callers fall back to the live menu texture).
public sealed class PreferredSourceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-source-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private Slot Circle(bool withPortrait)
    {
        var defaults = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(defaults)!);
        File.WriteAllBytes(defaults, TestImages.SolidPng(32, SKColors.Green));
        if (withPortrait)
        {
            var portrait = Path.Combine(_directory, "editor", "sources", "alice.png");
            Directory.CreateDirectory(Path.GetDirectoryName(portrait)!);
            File.WriteAllBytes(portrait, TestImages.SolidPng(8, SKColors.Blue));
        }

        var workspace = ModWorkspace.Open(_directory);
        return workspace.Slots.Single(slot => slot.Kind == IconKind.Circle);
    }

    [Fact]
    public void A_kind_slot_prefers_the_full_portrait_when_it_exists()
    {
        var circle = Circle(withPortrait: true);
        var workspace = ModWorkspace.Open(_directory);

        // workspace.Root, not _directory: the app folder canonicalizes /var to /private/var through
        // the temp-dir symlink, and the stored path is built from the canonicalized root.
        Assert.Equal(
            Path.Combine(workspace.Root, "editor", "sources", "alice.png"),
            workspace.PreferredKindSource(circle));
    }

    [Fact]
    public void A_kind_slot_without_a_portrait_has_no_preferred_source()
    {
        var circle = Circle(withPortrait: false);
        var workspace = ModWorkspace.Open(_directory);

        Assert.Null(workspace.PreferredKindSource(circle));
    }

    [Fact]
    public void A_menu_slot_never_prefers_the_portrait()
    {
        Circle(withPortrait: true);
        var workspace = ModWorkspace.Open(_directory);
        var menuSlot = workspace.Slots.Single(slot => slot.Kind == IconKind.Menu);

        Assert.Null(workspace.PreferredKindSource(menuSlot));
    }

    // The folder shape the user reported: legacy markers still there, the conversion never ran (no
    // top-level Icons.ini, no icons), the portrait still in the web editor's sources folder.
    // ModWorkspace.Open converts such a folder on the spot, so a probe of the unconverted state is
    // built around a workspace opened with a table that leaves discovery empty: ConvertLegacy still
    // moves everything it can, so the legacy sources only survive when the conversion is interrupted
    // — the window the fallback covers.
    private void WriteLegacyMod(params string[] sourceFiles)
    {
        Directory.CreateDirectory(Path.Combine(_directory, "1Icons"));
        Directory.CreateDirectory(Path.Combine(_directory, "TextureEditor"));
        File.WriteAllText(Path.Combine(_directory, "1Icons", "Icons.ini"), "namespace = CleanIconPack\n");
        foreach (var file in sourceFiles)
        {
            var path = Path.Combine(_directory, "TextureEditor", "sources", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, TestImages.SolidPng(8, SKColors.Blue));
        }
    }

    // GetFullImage's agent guard rejects ids the roster does not know, so the probe table carries
    // exactly the agents each test looks up.
    private static ModWorkspace Probe(string directory, params string[] agentIds)
    {
        var agents = agentIds.Select(id => new Agent(id, "female", [new Skin("default")]));
        return ModWorkspace.Open(directory, new SlotTable([.. agents], []));
    }

    [Fact]
    public void An_interrupted_conversion_leaves_the_portrait_resolvable_in_the_legacy_folder()
    {
        // The regression this fixes: a UI probe that runs while a legacy mod is still unconverted must
        // see the portrait the web editor kept in its own sources folder instead of returning null.
        WriteLegacyMod("anby.png");
        Assert.Equal(ModKind.Legacy, ModLayout.Detect(_directory));

        // Simulate the interrupted window: the current-layout editor folder exists (so the legacy
        // probe is the fallback), but the conversion never moved the portrait.
        var workspace = Probe(_directory, "anby");
        Assert.True(workspace.Converted);
        var legacy = Path.Combine(workspace.Root, "TextureEditor", "sources", "anby.png");
        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        File.WriteAllBytes(legacy, TestImages.SolidPng(8, SKColors.Red));
        File.Delete(Path.Combine(workspace.Root, "editor", "sources", "anby.png"));

        Assert.Equal(legacy, workspace.GetFullImage(workspace.Agents.Single(agent => agent.Id == "anby")));
    }

    [Fact]
    public void The_converted_portrait_wins_over_a_leftover_legacy_one()
    {
        // The normal conversion path: Open moves the legacy portrait into editor/sources, and the
        // current-layout file is the one the probe must return even if a leftover reappears.
        WriteLegacyMod("alice.png");
        var workspace = Probe(_directory, "alice");

        Assert.True(workspace.Converted);
        Assert.False(File.Exists(Path.Combine(_directory, "TextureEditor", "sources", "alice.png")));
        var legacy = Path.Combine(workspace.Root, "TextureEditor", "sources", "alice.png");
        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        File.WriteAllBytes(legacy, TestImages.SolidPng(8, SKColors.Red));

        Assert.Equal(
            Path.Combine(workspace.Root, "editor", "sources", "alice.png"),
            workspace.GetFullImage(workspace.Agents.Single(agent => agent.Id == "alice")));
    }

    [Fact]
    public void A_mod_without_a_portrait_in_either_folder_resolves_to_null()
    {
        WriteLegacyMod();

        var workspace = Probe(_directory, "anby");

        Assert.Null(workspace.GetFullImage(workspace.Agents.Single(agent => agent.Id == "anby")));
    }

    [Fact]
    public void An_unconverted_legacy_mod_resolves_the_pyrois_female_variant_path()
    {
        WriteLegacyMod("variants", "pyrois", "female.png");

        var workspace = Probe(_directory, ModWorkspace.PyroisFemale);
        var legacy = Path.Combine(workspace.Root, "TextureEditor", "sources", "variants", "pyrois", "female.png");
        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        File.WriteAllBytes(legacy, TestImages.SolidPng(8, SKColors.Red));

        Assert.Equal(legacy, workspace.GetFullImage(
            workspace.Agents.Single(agent => agent.Id == ModWorkspace.PyroisFemale)));
    }

    [Fact]
    public void The_seed_of_an_unconverted_legacy_mod_renders_from_the_legacy_portrait()
    {
        // The Core-level half of EditorWindow.Artwork.cs SeedFromMenuArt: the source it renders from
        // must be the legacy portrait, not the cutted menu card. PreferredKindSource resolves the
        // agent through the workspace roster, so the roster carries alice and the circle slot joins it.
        // The interrupted-conversion window: the current-layout portrait is gone, the legacy one is
        // still where the web editor left it.
        WriteLegacyMod("alice.png");
        var circle = new Slot("alice.default.circle", "4C8624E0", "alice", "default", 256, 256,
            null, null, "female") { Kind = IconKind.Circle };

        var workspace = ModWorkspace.Open(_directory,
            new SlotTable([new Agent("alice", "female", [new Skin("default")])], [circle]));
        Assert.True(workspace.Converted);
        File.Delete(Path.Combine(workspace.Root, "editor", "sources", "alice.png"));
        var legacy = Path.Combine(workspace.Root, "TextureEditor", "sources", "alice.png");
        Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
        File.WriteAllBytes(legacy, TestImages.SolidPng(8, SKColors.Red));

        var source = workspace.PreferredKindSource(circle);

        Assert.Equal(legacy, source);
        Assert.Equal(TestImages.SolidPng(8, SKColors.Red), File.ReadAllBytes(source!));
    }
}