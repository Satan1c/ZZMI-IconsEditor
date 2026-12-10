using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

// The game cut-outs applied when cropping. Menu and circle masks are embedded PNGs.
internal static class IconMask
{
    private const string MenuResource = "ZZMI.IconsEditor.Data.icon-mask.png";
    private const string CircleResource = "ZZMI.IconsEditor.Data.circle-mask.png";

    internal static SKBitmap Load(Slot slot) => Load(slot.Kind);

    internal static SKBitmap Load(IconKind kind) => kind switch
    {
        IconKind.Circle => Decode(CircleResource),
        IconKind.Rectangle => RectangleCutout.CreateMask(),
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
