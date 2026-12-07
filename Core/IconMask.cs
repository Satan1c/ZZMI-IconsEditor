using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

// The game cut-outs applied when cropping: the slanted mask for menu portraits,
// an inscribed circle for circle icons, and nothing for rectangles (the full frame is kept).
// Each ships in the exe, because the same mask applies to every slot of its kind.
internal static class IconMask
{
    private const string MenuResource = "ZZMI.IconsEditor.Data.icon-mask.png";
    private const string CircleResource = "ZZMI.IconsEditor.Data.circle-mask.png";

    // Null for the rectangle kind: Crop.Render and CropPreview.Render treat a missing mask as the full frame.
    internal static SKBitmap? Load(IconKind kind) => kind switch
    {
        IconKind.Circle => Decode(CircleResource),
        IconKind.Rectangle => null,
        _ => Decode(MenuResource)
    };

    private static SKBitmap Decode(string resource)
    {
        using var stream = typeof(IconMask).Assembly.GetManifestResourceStream(resource)
            ?? throw new ModException("iconMaskMissing", "The embedded icon mask is missing.");
        return SKBitmap.Decode(stream)
            ?? throw new ModException("iconMaskDecodeFailed", "The embedded icon mask could not be decoded.");
    }
}
