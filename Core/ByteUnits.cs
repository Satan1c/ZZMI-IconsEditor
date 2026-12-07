namespace ZZMI.IconsEditor.Core;

// The one owner of the byte units for size caps; every other layer references them rather than re-declaring them.
internal static class ByteUnits
{
    internal const int Kilobyte = 1024;
    internal const int Megabyte = 1024 * 1024;
}
