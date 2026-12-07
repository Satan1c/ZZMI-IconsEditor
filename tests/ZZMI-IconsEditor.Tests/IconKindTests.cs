using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class IconKindTests
{
    [Fact]
    public void Menu_derivations_stay_byte_identical_for_named_slots()
    {
        var slot = new Slot("alice.default", "7BF57B2B", "alice", "default", 32, 32, Gender: "female");

        Assert.Equal(IconKind.Menu, slot.Kind);
        Assert.Equal("alice.default", slot.Key);
        Assert.Equal("TextureOverride.Alice.Default", slot.Override);
        Assert.Equal("Resource.Alice.Default", slot.Resource);
        Assert.Equal("default.dds", slot.TextureFile);
        Assert.True(slot.HasArtworkSource is false); // DefaultFile is null in this bare slot
    }

    [Theory]
    [InlineData("circle", "alice.default.circle", "TextureOverride.Alice.Default.Circle", "Resource.Alice.Default.Circle", "default.circle.dds")]
    [InlineData("rectangle", "alice.default.rectangle", "TextureOverride.Alice.Default.Rectangle", "Resource.Alice.Default.Rectangle", "default.rectangle.dds")]
    public void Kind_slots_fold_the_kind_into_every_derivation(string roster, string key, string section, string resource, string texture)
    {
        // The roster string also keeps the public test signature away from the internal IconKind type.
        var kind = IconKindExtensions.FromRosterValue(roster);
        var slot = new Slot("alice.default", "4C8624E0", "alice", "default", 256, 256)
        {
            Gender = "female",
            Kind = kind
        };

        Assert.Equal(key, slot.Key);
        Assert.Equal(section, slot.Override);
        Assert.Equal(resource, slot.Resource);
        Assert.Equal(texture, slot.TextureFile);
    }

    [Fact]
    public void Kind_slots_have_no_legacy_name_and_no_artwork_source()
    {
        var kindSlot = new Slot("alice.default.circle", "4C8624E0", "alice", "default", 256, 256, Gender: "female")
        {
            Kind = IconKind.Circle
        };

        Assert.Null(kindSlot.LegacyName);
        Assert.False(kindSlot.HasArtworkSource);
    }

    [Fact]
    public void Flat_slots_keep_their_name_based_derivations()
    {
        var slot = new Slot("CI_Icon_001", "EA820CF1", "anby", "default", 64, 64);

        Assert.Equal("CI_Icon_001", slot.Key);
        Assert.Equal("TextureOverrideCI_Icon_001", slot.Override);
        Assert.Equal("CI_Icon_001.dds", slot.TextureFile);
        Assert.Equal("CI_Icon_001", slot.LegacyName);
    }

    [Fact]
    public void Roster_values_round_trip_and_reject_unknown_shapes()
    {
        Assert.Equal("circle", IconKind.Circle.Suffix());
        Assert.Equal("rectangle", IconKind.Rectangle.Suffix());
        Assert.Equal("Circle", IconKind.Circle.IniSegment());
        Assert.Equal("Rectangle", IconKind.Rectangle.IniSegment());
        Assert.Equal(IconKind.Circle, IconKindExtensions.FromRosterValue("circle"));
        Assert.Equal(IconKind.Rectangle, IconKindExtensions.FromRosterValue("rectangle"));
        Assert.Throws<ArgumentOutOfRangeException>(() => IconKindExtensions.FromRosterValue("hexagon"));
        Assert.False(IconKindExtensions.TryFromRosterValue("hexagon", out _));
        Assert.Equal("kindCircle", IconKind.Circle.LabelKey());
        Assert.Equal("kindRectangle", IconKind.Rectangle.LabelKey());
        Assert.Equal("kindMenu", IconKind.Menu.LabelKey());
    }
}
