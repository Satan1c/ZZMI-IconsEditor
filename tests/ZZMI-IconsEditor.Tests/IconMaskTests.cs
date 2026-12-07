using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class IconMaskTests
{
    [Fact]
    public void The_circle_mask_is_a_1024_square_with_transparent_corners()
    {
        using var mask = IconMask.Load(IconKind.Circle);

        Assert.NotNull(mask);
        Assert.Equal(1024, mask!.Width);
        Assert.Equal(1024, mask.Height);
        Assert.Equal(255, mask.GetPixel(512, 512).Alpha);
        // Coordinates match the alpha samples pinned in Task 1.2's verify block: the 4x box
        // downsample leaves a few nonzero-alpha pixels in the outermost rows, so samples sit 8px in.
        Assert.Equal(0, mask.GetPixel(8, 8).Alpha);
        Assert.Equal(0, mask.GetPixel(1016, 1016).Alpha);
    }

    [Fact]
    public void The_rectangle_kind_has_no_mask_and_menu_keeps_the_slanted_one()
    {
        Assert.Null(IconMask.Load(IconKind.Rectangle));

        using var menu = IconMask.Load(IconKind.Menu);
        Assert.NotNull(menu);
        Assert.Equal(1024, menu!.Width);
        Assert.Equal(1024, menu.Height);
    }

    [Fact]
    public void The_menu_mask_still_cuts_the_same_corners_as_before()
    {
        using var mask = IconMask.Load(IconKind.Menu);

        // The slanted cut-out: center opaque; the bottom-left and top-right corners transparent.
        Assert.Equal(255, mask!.GetPixel(512, 512).Alpha);
        Assert.Equal(0, mask.GetPixel(2, 1021).Alpha);
        Assert.Equal(0, mask.GetPixel(1021, 2).Alpha);
    }
}
