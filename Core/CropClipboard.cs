namespace ZZMI.IconsEditor.Core;

internal readonly record struct CropSettings(int SourceWidth, int SourceHeight, Framing Framing, bool AllowPartial);

/// <summary>Holds the copied framing for the window's lifetime; pasting requires the same source dimensions, as in the original.</summary>
internal sealed class CropClipboard
{
    private CropSettings? copied;

    public bool IsEmpty => copied is null;

    public void Copy(CropSettings settings) => copied = settings;

    public bool TryPaste(int sourceWidth, int sourceHeight, out CropSettings settings)
    {
        settings = default;
        if (copied is not { } value || value.SourceWidth != sourceWidth || value.SourceHeight != sourceHeight)
            return false;

        settings = value;
        return true;
    }
}
