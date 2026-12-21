using System.Diagnostics;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Import;

// Lives inside editor/ so it shares the app's volume and permissions; the dot prefix keeps the editor's scans away from it.
internal sealed class PackStaging : IDisposable
{
    private const string FolderPrefix = ".import-";
    private const string OwnerFile = ".owner";
    private const int GuidDigits = 32;

    // Another process can sweep between creating the folder and creating .owner, so a folder without one gets time to finish.
    private static readonly TimeSpan OwnerlessGrace = TimeSpan.FromMinutes(10);

    private readonly string _editor;
    private readonly bool _createdEditor;
    private readonly FileStream _owner;

    internal PackStaging(ModFiles files)
    {
        _editor = files.PathInside(ModLayout.EditorDirectory);
        _createdEditor = !Directory.Exists(_editor);
        Path = Directory.CreateDirectory(files.PathInside(ModLayout.EditorDirectory, FolderPrefix + Guid.NewGuid().ToString("N"))).FullName;

        // Staging runs before the app lock is taken, so this handle is what tells a sweep that the folder is in use.
        _owner = new FileStream(OwnerPath(Path), FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    internal string Path { get; }

    public void Dispose()
    {
        _owner.Dispose();
        TryCleanup(() => Directory.Delete(Path, recursive: true), Path);
        if (_createdEditor)
            TryCleanup(RemoveEditorIfEmpty, _editor);
    }

    // Removes staging folders that a crashed import left behind; each can hold a whole pack.
    // The caller holds the app lock; a folder whose owner handle is still held belongs to a running import and stays,
    // as does one without an owner file that is still within the grace period.
    internal static void Sweep(ModFiles files)
    {
        var editor = files.PathInside(ModLayout.EditorDirectory);
        var candidates = new List<string>();
        TryCleanup(() => candidates.AddRange(Directory.EnumerateDirectories(editor, FolderPrefix + "*").Where(IsStagingFolder)), editor);

        foreach (var folder in candidates)
            TryCleanup(() => RemoveIfAbandoned(folder), folder);
    }

    // Only the exact name this class creates, and never a link: deleting through one could reach outside editor/.
    private static bool IsStagingFolder(string folder)
    {
        var name = System.IO.Path.GetFileName(folder);
        return name.Length == FolderPrefix.Length + GuidDigits &&
            name[FolderPrefix.Length..].All(char.IsAsciiHexDigitLower) &&
            !new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    private static void RemoveIfAbandoned(string folder)
    {
        if (!IsInUse(folder))
            Directory.Delete(folder, recursive: true);
    }

    // The probe handle is released before the delete, which Windows would otherwise refuse.
    private static bool IsInUse(string folder)
    {
        var owner = OwnerPath(folder);
        if (!File.Exists(owner))
            return IsWithinGrace(folder);

        try
        {
            using var probe = new FileStream(owner, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    // A future or coarse timestamp makes the age negative or too small, which keeps the folder.
    private static bool IsWithinGrace(string folder) =>
        DateTime.UtcNow - Directory.GetLastWriteTimeUtc(folder) <= OwnerlessGrace;

    private static string OwnerPath(string folder) => System.IO.Path.Combine(folder, OwnerFile);

    // A rejected import must not leave the folder it had to create; anything else in it is not ours to remove.
    private void RemoveEditorIfEmpty()
    {
        if (!Directory.EnumerateFileSystemEntries(_editor).Any())
            Directory.Delete(_editor);
    }

    private static void TryCleanup(Action cleanup, string folder)
    {
        try
        {
            cleanup();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Dispose also runs while an import error propagates: throwing here would mask it,
            // and the leftover folder is harmless, so the failure is only traced.
            Trace.TraceWarning($"Could not clean up import folder {folder}: {failure.Message}");
        }
    }
}
