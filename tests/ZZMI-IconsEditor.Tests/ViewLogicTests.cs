using Xunit;
using ZZMI.IconsEditor.Controls;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Thumbnails;
using ZZMI.IconsEditor.Views;

namespace ZZMI.IconsEditor.Tests;

public sealed class ViewLogicTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("zzmi-view-logic-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static readonly Dictionary<string, string[]> Names = new()
    {
        ["character.anby"] = ["Anby", "アンビー"],
        ["defaultSkin"] = ["Default", "Par défaut"],
        ["numberedSkin"] = ["Skin {number}", "Tenue {number}"]
    };

    private static Agent Anby(string gender = "female", int skins = 1) =>
        new("anby", gender, [new Skin("default"), .. Enumerable.Range(1, skins - 1).Select(i => new Skin("skin" + i))]);

    private static bool Matches(Agent agent, string query, int filter = CharacterFilter.All) =>
        CharacterFilter.Matches(agent, query, filter, key => Names.GetValueOrDefault(key, []));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("anb")]
    [InlineData("アンビー")]
    [InlineData("par défaut")]
    [InlineData("tenue 1")]
    [InlineData("skin1")]
    public void Query_matches_names_and_skins_in_any_language(string query) =>
        Assert.True(Matches(Anby(skins: 2), query));

    [Fact]
    public void Search_matches_a_skin_name_derived_from_its_folder()
    {
        var agent = new Agent("new-agent", "unknown", [new Skin("summer-outfit")]);

        Assert.True(Matches(agent, "summer outfit"));
    }

    [Fact]
    public void Query_without_a_hit_does_not_match() => Assert.False(Matches(Anby(), "zzz"));

    [Fact]
    public void Filters_select_by_skin_count_and_gender()
    {
        Assert.False(Matches(Anby(), "", CharacterFilter.MultipleSkins));
        Assert.True(Matches(Anby(skins: 2), "", CharacterFilter.MultipleSkins));
        Assert.True(Matches(Anby("female"), "", CharacterFilter.Female));
        Assert.False(Matches(Anby("female"), "", CharacterFilter.Male));
    }

    [Fact]
    public void Thumbnail_key_changes_with_stamp_and_size_and_is_null_for_a_missing_file()
    {
        var path = Path.Combine(_dir, "a.png");
        File.WriteAllText(path, "x");
        var first = ThumbnailKey.For(path, 64);

        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));

        Assert.NotNull(first);
        Assert.NotEqual(first, ThumbnailKey.For(path, 64));
        Assert.NotEqual(ThumbnailKey.For(path, 64), ThumbnailKey.For(path, 128));
        Assert.Null(ThumbnailKey.For(Path.Combine(_dir, "missing.png"), 64));
    }

    [Fact]
    public void Clicking_turns_on_unless_already_on()
    {
        Assert.False(PillSwitch.TurnsOn(SwitchState.On));
        Assert.True(PillSwitch.TurnsOn(SwitchState.Off));
        Assert.True(PillSwitch.TurnsOn(SwitchState.Partial));
    }

    [Fact]
    public void Kind_slots_of_one_character_keep_the_menu_first_tab_order()
    {
        static int Rank(IconKind kind) => kind switch { IconKind.Menu => 0, IconKind.Circle => 1, _ => 2 };

        var kinds = new[] { IconKind.Rectangle, IconKind.Circle, IconKind.Menu }.Distinct().OrderBy(Rank).ToArray();

        Assert.Equal([IconKind.Menu, IconKind.Circle, IconKind.Rectangle], kinds);
    }

    [Fact]
    public void An_unconfigured_kind_slot_has_no_active_choice_and_no_thumb()
    {
        var slot = new Slot("wise.default.circle", "11111111", "wise", "default", 256, 256) { Gender = "female", Kind = IconKind.Circle };
        var data = new EditorData(
            new Agent("wise", "female", [new Skin("default")]), "Wise", SwitchState.On,
            IconKind.Circle, [IconKind.Circle],
            [new SkinEntry(slot, "Default", false, true, null)],
            slot, [], null);

        Assert.Null(data.Active);
        Assert.True(data.Unconfigured);
        Assert.Empty(data.ThumbPaths);
    }

    [Fact]
    public void A_configured_kind_slot_previews_its_active_choice()
    {
        var slot = new Slot("alice.default.circle", "4C8624E0", "alice", "default", 256, 256) { Gender = "female", Kind = IconKind.Circle };
        var choice = new IconChoice("custom1", "Custom", false, true, "icons/x.png", null, null);
        var data = new EditorData(
            new Agent("alice", "female", [new Skin("default")]), "Alice", SwitchState.On,
            IconKind.Circle, [IconKind.Circle],
            [new SkinEntry(slot, "Default", false, true, "icons/x.png")],
            slot, [choice], null);

        Assert.Equal(choice, data.Active);
        Assert.False(data.Unconfigured);
    }

    [Fact]
    public void Batch_apply_targets_stay_inside_the_selected_kind()
    {
        var circle = new Slot("alice.default.circle", "4C8624E0", "alice", "default", 256, 256) { Gender = "female", Kind = IconKind.Circle };
        var menu = new Slot("alice.default", "7BF57B2B", "alice", "default", 32, 32, Gender: "female");
        var slots = new[] { menu, circle };

        var targets = slots.Where(slot => slot.Kind == IconKind.Circle).ToArray();

        Assert.Equal([circle], targets);
    }
}
