using System.Diagnostics;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Import;

// Lives inside editor/ so it shares the app's volume and permissions; the dot prefix keeps the editor's scans away from it.
internal sealed class PackStaging : IDisposable
{
    private const string FolderPrefix = ".import-";

    internal PackStaging(ModFiles files) =>
        Path = Directory.CreateDirectory(files.PathInside(ModLayout.EditorDirectory, FolderPrefix + Guid.NewGuid().ToString("N"))).FullName;

    internal string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Dispose also runs while an import error propagates: throwing here would mask it,
            // and the leftover folder is harmless, so the failure is only traced.
            Trace.TraceWarning($"Could not remove import staging folder {Path}: {failure.Message}");
        }
    }
}
