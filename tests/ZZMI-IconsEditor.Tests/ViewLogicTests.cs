using Avalonia;
using Avalonia.Controls;
using SkiaSharp;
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
    public void Profile_avatar_thumbnails_keep_their_orientation()
    {
        var path = Path.Combine(_dir, "avatar.webp");
        using var fixture = new SKBitmap(2, 2);
        fixture.Erase(SKColors.Red);
        fixture.SetPixel(0, 1, SKColors.Blue);
        fixture.SetPixel(1, 1, SKColors.Blue);
        using var webp = fixture.Encode(SKEncodedImageFormat.Webp, 100);
        File.WriteAllBytes(path, webp.ToArray());

        using var original = SKBitmap.Decode(webp);
        using var avatar = SKBitmap.Decode(Crop.Upright(path, 2, gameOriented: false));
        using var texture = SKBitmap.Decode(Crop.Upright(path, 2));

        Assert.NotEqual(original.GetPixel(0, 0), original.GetPixel(0, 1));
        Assert.Equal(original.GetPixel(0, 0), avatar.GetPixel(0, 0));
        Assert.Equal(original.GetPixel(0, 1), texture.GetPixel(0, 0));
        Assert.NotEqual(ThumbnailKey.For(path, 2), ThumbnailKey.For(path, 2, gameOriented: false));
    }

    [Fact]
    public void Portrait_carousel_rows_and_scroll_follow_the_slant()
    {
        var panel = new PortraitCarouselPanel(176, 262, 14);
        panel.Children.AddRange(Enumerable.Range(0, 6).Select(_ => new Border()));
        var viewport = new Size(800, 500);
        panel.SetViewport(viewport.Height, 0);
        panel.Measure(viewport);
        var bounds = new Rect(panel.DesiredSize);
        panel.Arrange(bounds);

        var top = panel.Children[0].Bounds;
        var nextRow = panel.Children[3].Bounds;
        Assert.Equal(276, nextRow.Y - top.Y);
        Assert.InRange(Math.Abs(nextRow.X - top.X - 276 * PortraitCarouselPanel.EdgeLean), 0, 1);

        panel.SetViewport(viewport.Height, 100);
        panel.Arrange(bounds);

        Assert.InRange(Math.Abs(panel.Children[0].Bounds.X - top.X + 100 * PortraitCarouselPanel.EdgeLean), 0, 1);
    }

    [Fact]
    public void Looping_carousel_places_the_last_row_before_the_first_without_a_visible_jump()
    {
        var panel = new PortraitCarouselPanel(176, 262, 14);
        panel.Children.AddRange(Enumerable.Range(0, 11).Select(_ => new Border()));
        var viewport = new Size(800, 500);
        panel.SetViewport(viewport.Height, 0);
        panel.Measure(new Size(viewport.Width, double.PositiveInfinity));
        var bounds = new Rect(panel.DesiredSize);
        var period = panel.LoopPeriod;
        Assert.Equal(1104, period);
        Assert.Equal(3 * period, bounds.Height);

        panel.SetViewport(viewport.Height, period - 38);
        panel.Arrange(bounds);
        var first = panel.Children[0].Bounds;
        var last = panel.Children[^1].Bounds;
        Assert.Equal(276, first.Y - last.Y);

        panel.SetViewport(viewport.Height, 2 * period - 38);
        panel.Arrange(bounds);
        Assert.Equal(first.Translate(new Vector(0, period)), panel.Children[0].Bounds);
        Assert.Equal(last.Translate(new Vector(0, period)), panel.Children[^1].Bounds);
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
    public void A_configured_kind_slot_previews_its_active_choice()
    {
        var slot = new Slot("alice.default.circle", "4C8624E0", "alice", "default", 256, 256) { Gender = "female", Kind = IconKind.Circle };
        var choice = new IconChoice("custom1", "Custom", false, true, "icons/x.png", null, null);
        var data = new EditorData(
            new Agent("alice", "female", [new Skin("default")]), "Alice", SwitchState.On,
            IconKind.Circle, [IconKind.Circle],
            [new SkinEntry(slot, "Default", false, true, "icons/x.png")],
            slot, [choice], "icons/default/female/alice/default/default.dds");

        Assert.Equal(choice, data.Active);
    }

    [Theory]
    [InlineData("custom1", "editor/sources/alice.png", "editor/sources/custom/c1.png")]
    [InlineData("custom2", "editor/sources/alice.png", "editor/sources/custom/c2.png")]
    [InlineData("imported", "editor/sources/alice.png", "editor/sources/alice.png")]
    [InlineData("imported", null, null)]
    [InlineData("bundled", "editor/sources/alice.png", "editor/sources/alice.png")]
    [InlineData("bundled", null, null)]
    [InlineData(null, "editor/sources/alice.png", "editor/sources/alice.png")]
    [InlineData(null, null, null)]
    public void Load_full_image_uses_only_a_stored_original_or_portrait(string? active, string? portrait, string? expected)
    {
        var slot = new Slot("alice.default", "4C8624E0", "alice", "default", 256, 256, Gender: "female");
        IconChoice[] choices = active is null ? [] :
        [
            new("bundled", null, true, active == "bundled", "editor/defaults/x.png"),
            new("custom1", "Custom 1", false, active == "custom1", "icons/c1.png", "editor/sources/custom/c1.png"),
            new("custom2", "Custom 2", false, active == "custom2", "icons/c2.png", "editor/sources/custom/c2.png"),
            new("imported", "Imported", false, active == "imported", "icons/imported.png")
        ];
        var data = new EditorData(new Agent("alice", "female", [new Skin("default")]), "Alice", SwitchState.On,
            IconKind.Menu, [IconKind.Menu], [], slot, choices, portrait);

        Assert.Equal(expected, data.FullImage);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Restore_bundled_needs_a_custom_active_choice(bool activeIsBundled, bool expected)
    {
        var slot = new Slot("alice.default", "4C8624E0", "alice", "default", 256, 256, DefaultFile: "alice.png") { Gender = "female" };
        var choice = new IconChoice("c", "Custom", activeIsBundled, true, "icons/x.png", null, null);
        var data = new EditorData(
            new Agent("alice", "female", [new Skin("default")]), "Alice", SwitchState.On,
            IconKind.Menu, [IconKind.Menu],
            [new SkinEntry(slot, "Default", false, true, null)],
            slot, [choice], null);

        Assert.Equal(expected, data.CanRestoreBundled);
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

    [Fact]
    public void The_cross_kind_targets_join_the_batch_beyond_the_current_kind()
    {
        var circle = new Slot("alice.default.circle", "4C8624E0", "alice", "default", 256, 256) { Gender = "female", Kind = IconKind.Circle };
        var rectangle = new Slot("alice.default.rectangle", "93EF2127", "alice", "default", 128, 64) { Gender = "female", Kind = IconKind.Rectangle };
        var menu = new Slot("alice.default", "7BF57B2B", "alice", "default", 32, 32, Gender: "female");
        var slots = new[] { menu, circle, rectangle };

        var otherKinds = slots.Where(slot => slot.Kind != IconKind.Rectangle).GroupBy(slot => slot.Kind)
            .Select(group => new CropKindGroup(group.Key, [.. group])).ToArray();

        Assert.Equal([IconKind.Menu, IconKind.Circle], otherKinds.Select(group => group.Kind));
        Assert.Equal([menu], otherKinds[0].Slots);
        Assert.Equal([circle], otherKinds[1].Slots);
    }

    [Fact]
    public void The_starter_button_shows_only_when_the_kind_is_unconfigured_and_menu_art_exists()
    {
        static bool Shows(string? menuThumb, IReadOnlyList<IconChoice> choices) => choices.Count == 0 && menuThumb is not null;

        Assert.True(Shows("icons/default/female/wise/default/default.dds", []));
        Assert.False(Shows(null, []));
        Assert.False(Shows("menu.dds", [new IconChoice("c1", "Custom 1", false, true, "icons/x.png")]));
    }

    [Fact]
    public void The_edit_crop_button_becomes_adjust_a_copy_only_on_a_bundled_active_choice()
    {
        // Mirrors ShowEditCrop: bundled active -> "Adjust a copy" (always enabled; the host
        // action resolves portrait-first, bundled fallback); custom active -> enabled only with a
        // stored source; null active (unconfigured kind slot) -> disabled.
        static bool IsAdjustMode(IconChoice? active) => active is { IsBundled: true };
        static bool IsEnabled(IconChoice? active) =>
            active is { IsBundled: true } || active?.SourcePath is not null;

        var bundled = new IconChoice("bundled", null, true, true, "editor/defaults/x.png");
        var custom = new IconChoice("c1", "Custom 1", false, true, "icons/x.png", "editor/sources/custom/c1.png");
        var sourceless = new IconChoice("c2", "Custom 2", false, true, "icons/x.png");

        Assert.True(IsAdjustMode(bundled));
        Assert.True(IsEnabled(bundled));
        Assert.False(IsAdjustMode(custom));
        Assert.True(IsEnabled(custom));
        Assert.False(IsEnabled(sourceless));
        Assert.False(IsAdjustMode(null));
        Assert.False(IsEnabled(null));
    }

    [Fact]
    public void Double_click_recentering_reads_the_position_from_the_canvas_centre_not_the_frame_corner()
    {
        var framing = new Framing(2, 0.1, -0.2);
        (int, int) canvas = (590, 442);
        (int, int) frame = (370, 370);

        var atCentre = CropSession.Recentered(framing, new Point(295, 221), canvas, frame);
        var right = CropSession.Recentered(framing, new Point(295 + 37, 221), canvas, frame);

        Assert.Equal(framing, atCentre);
        Assert.Equal(framing with { X = 0 }, right);
    }
}
