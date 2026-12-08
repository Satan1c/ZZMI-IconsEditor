using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

// PreferredKindSource and the GetFullImage portrait resolution behind it decide what the seed and
// adjust paths render from: the agent's full portrait when one exists (editor/sources),
// otherwise nothing (callers fall back to the live menu texture).
public sealed class PreferredSourceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-source-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private Slot Circle(bool withPortrait)
    {
        var defaults = Path.Combine(_directory, "editor", "defaults", "female", "alice", "default", "default.menu.7bf57b2b.png");
        Directory.CreateDirectory(Path.GetDirectoryName(defaults)!);
        File.WriteAllBytes(defaults, TestImages.SolidPng(32, SKColors.Green));
        TestImages.WriteShapeDefaults(_directory);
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

    [Fact]
    public void A_mod_without_a_portrait_resolves_to_null()
    {
        Circle(withPortrait: false);
        var workspace = ModWorkspace.Open(_directory);

        Assert.Null(workspace.GetFullImage(workspace.Agents.Single(agent => agent.Id == "alice")));
    }
}
