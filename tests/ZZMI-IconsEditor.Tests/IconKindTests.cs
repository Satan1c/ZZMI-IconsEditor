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
        // The token string also keeps the public test signature away from the internal IconKind type.
        IconKindExtensions.TryFromToken(roster, out var kind);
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
    public void Kind_slots_have_no_artwork_source()
    {
        var kindSlot = new Slot("alice.default.circle", "4C8624E0", "alice", "default", 256, 256, Gender: "female")
        {
            Kind = IconKind.Circle
        };

        Assert.False(kindSlot.HasArtworkSource);
    }

    [Fact]
    public void Shape_tokens_round_trip_and_reject_unknown_shapes()
    {
        Assert.Equal("circle", IconKind.Circle.Suffix());
        Assert.Equal("rectangle", IconKind.Rectangle.Suffix());
        Assert.Equal("Circle", IconKind.Circle.IniSegment());
        Assert.Equal("Rectangle", IconKind.Rectangle.IniSegment());
        Assert.Equal("menu", IconKind.Menu.Token());
        Assert.True(IconKindExtensions.TryFromToken("menu", out var menu));
        Assert.Equal(IconKind.Menu, menu);
        Assert.True(IconKindExtensions.TryFromToken("circle", out var circle));
        Assert.Equal(IconKind.Circle, circle);
        Assert.True(IconKindExtensions.TryFromToken("rectangle", out var rectangle));
        Assert.Equal(IconKind.Rectangle, rectangle);
        Assert.False(IconKindExtensions.TryFromToken("hexagon", out _));
        Assert.False(IconKindExtensions.TryFromToken("Circle", out _));
        Assert.Equal("kindCircle", IconKind.Circle.LabelKey());
        Assert.Equal("kindRectangle", IconKind.Rectangle.LabelKey());
        Assert.Equal("kindMenu", IconKind.Menu.LabelKey());
    }
}
