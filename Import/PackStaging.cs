using System.Diagnostics;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Import;

// Lives inside editor/ so it shares the app's volume and permissions; the dot prefix keeps the editor's scans away from it.
internal sealed class PackStaging : IDisposable
{
    private const string FolderPrefix = ".import-";

    private readonly string _editor;
    private readonly bool _createdEditor;

    internal PackStaging(ModFiles files)
    {
        _editor = files.PathInside(ModLayout.EditorDirectory);
        _createdEditor = !Directory.Exists(_editor);
        Path = Directory.CreateDirectory(files.PathInside(ModLayout.EditorDirectory, FolderPrefix + Guid.NewGuid().ToString("N"))).FullName;
    }

    internal string Path { get; }

    public void Dispose()
    {
        TryRemove(() => Directory.Delete(Path, recursive: true), Path);
        if (_createdEditor)
            TryRemove(RemoveEditorIfEmpty, _editor);
    }

    // A rejected import must not leave the folder it had to create; anything else in it is not ours to remove.
    private void RemoveEditorIfEmpty()
    {
        if (!Directory.EnumerateFileSystemEntries(_editor).Any())
            Directory.Delete(_editor);
    }

    private static void TryRemove(Action remove, string folder)
    {
        try
        {
            remove();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Dispose also runs while an import error propagates: throwing here would mask it,
            // and the leftover folder is harmless, so the failure is only traced.
            Trace.TraceWarning($"Could not remove import folder {folder}: {failure.Message}");
        }
    }
}
