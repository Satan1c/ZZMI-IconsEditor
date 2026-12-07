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
}
