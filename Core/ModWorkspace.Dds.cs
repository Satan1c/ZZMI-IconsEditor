namespace ZZMI.IconsEditor.Core;

// The DDS format preference file (editor/dds-format), read and written.
internal sealed partial class ModWorkspace
{
    private const string DdsFormatFile = "dds-format";

    internal DdsFormat GetDdsFormat()
    {
        using var access = _files.Acquire();
        return ReadDdsFormat();
    }

    // Existing DDS files remain usable across preference changes, so only future writes use the new format.
    internal void SetDdsFormat(DdsFormat format)
    {
        var bytes = format switch
        {
            DdsFormat.Bc1 => "bc1\n"u8.ToArray(),
            DdsFormat.Bc3 => "bc3\n"u8.ToArray(),

            // Unreachable for the closed enum; a new member fails loudly instead of defaulting silently.
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };

        using var access = _files.Acquire();
        _files.Write(new Dictionary<string, byte[]?> { [DdsFormatPath()] = bytes });
    }

    private DdsFormat ReadDdsFormat()
    {
        var path = DdsFormatPath();
        if (!File.Exists(path))
            return DdsFormat.Bc3;

        return BoundedRead.ReadAllText(path, BoundedRead.MaxMarkerBytes).Trim() switch
        {
            "bc1" => DdsFormat.Bc1,
            "bc3" => DdsFormat.Bc3,
            _ => throw new ModException("ddsFormatInvalid", "Invalid DDS format preference.")
        };
    }

    private string DdsFormatPath() => _files.PathInside(ModLayout.EditorDirectory, DdsFormatFile);
}
