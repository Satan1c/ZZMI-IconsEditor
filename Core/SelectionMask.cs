using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

// The slanted cut-out the game applies to every selection portrait; the same for all slots, so it ships in the exe.
internal static class SelectionMask
{
    private const string EmbeddedName = "ZZMI.IconsEditor.Data.selection-mask.png";

    internal static SKBitmap Load()
    {
        using var stream = typeof(SelectionMask).Assembly.GetManifestResourceStream(EmbeddedName)
            ?? throw new InvalidOperationException("The embedded selection mask is missing.");
        return SKBitmap.Decode(stream) ?? throw new InvalidDataException("The embedded selection mask could not be decoded.");
    }
}
