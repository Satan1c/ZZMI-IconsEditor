using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

// The slanted cut-out the game applies to every icon portrait; the same for all slots, so it ships in the exe.
internal static class IconMask
{
    private const string EmbeddedName = "ZZMI.IconsEditor.Data.icon-mask.png";

    internal static SKBitmap Load()
    {
        using var stream = typeof(IconMask).Assembly.GetManifestResourceStream(EmbeddedName)
            ?? throw new ModException("iconMaskMissing", "The embedded icon mask is missing.");
        return SKBitmap.Decode(stream)
            ?? throw new ModException("iconMaskDecodeFailed", "The embedded icon mask could not be decoded.");
    }
}
