namespace ZZMI.IconsEditor.Core;

// One-way conversion of the web editor's layout (and the one earlier versions of this app wrote) to ModLayout.
internal sealed partial class ModWorkspace
{
    // A journal left by an interrupted old-layout editor must be rolled back before its files are moved.
    private static void RecoverLegacyJournal(ModFiles files)
    {
        if (!System.IO.File.Exists(files.PathInside(LegacyLayout.EditorDirectory, ModLayout.JournalFile)))
            return;

        using var access = new ModFiles(files.Root, LegacyLayout.EditorDirectory, LegacyLayout.LockFile).Acquire();
    }

    // Two journaled steps, each atomic: a crash between them leaves a folder that is still detected as legacy.
    // The first moves the user's data, so the second can rebuild the icons and the ini from the new places
    // and remove the old files in the same transaction that makes the new layout visible.
    private void ConvertLegacy()
    {
        var map = new LegacyMap(Slots, slot => System.IO.File.Exists(GetDefaultTexture(slot)));
        var move = LegacyScan.Of(_files, map);
        _files.Write(move.Updates, move.Copies);

        var rest = LegacyScan.Of(_files, map);
        SyncStateFiles(rest.Leftovers);

        RemoveEmptyFolders();
        Converted = true;
        UnknownFiles = [.. LegacyScan.Of(_files, map).Remaining.Order(StringComparer.Ordinal)];
    }

    // Journaled deletes remove files only, so the folders that held them are cleaned up here.
    private void RemoveEmptyFolders()
    {
        foreach (var name in LegacyLayout.Folders)
        {
            var folder = _files.PathInside(name);
            if (Directory.Exists(folder))
                DeleteIfEmpty(folder);
        }
    }

    private static void DeleteIfEmpty(string folder)
    {
        foreach (var child in Directory.EnumerateDirectories(folder))
            DeleteIfEmpty(child);

        if (!Directory.EnumerateFileSystemEntries(folder).Any())
            Directory.Delete(folder);
    }
}
