using System.Text;

namespace ZZMI.IconsEditor.Localization;

// The single home for writing app-settings files (never mod files, which go through the journaled ModFiles.Write).
internal static class AtomicWrite
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    // A crash mid-write must not leave a truncated settings file: write a temp file, then move it into place.
    internal static void Text(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(Utf8.GetBytes(text));
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
