using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModFiles
{
    private const int JournalVersion = 1;

    // Copies are streamed from existing files, so moving large folders never holds them in memory.
    internal void Write(IReadOnlyDictionary<string, byte[]?> updates, IReadOnlyDictionary<string, string>? copies = null)
    {
        copies ??= new Dictionary<string, string>();
        if (updates.Count == 0 && copies.Count == 0)
            return;

        Directory.CreateDirectory(_work);
        var entries = new List<TransactionEntry>();
        var staged = new Dictionary<string, string>();
        try
        {
            StageUpdates(updates, copies, entries, staged);
            Commit(entries, staged);
        }
        catch (Exception failure)
        {
            RollBack(failure);
            throw;
        }
        finally
        {
            Cleanup(entries, staged);
        }
    }

    private void StageUpdates(
        IReadOnlyDictionary<string, byte[]?> updates, IReadOnlyDictionary<string, string> copies,
        List<TransactionEntry> entries, Dictionary<string, string> staged)
    {
        foreach (var (destination, bytes) in updates)
            StageEntry(destination, bytes is null ? null : target => Stage(target, bytes), entries, staged);

        foreach (var (destination, source) in copies)
            StageEntry(destination, target => StageCopy(target, source), entries, staged);
    }

    private void StageEntry(string destination, Func<string, string>? stage, List<TransactionEntry> entries, Dictionary<string, string> staged)
    {
        var target = PathInside(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        var backup = Backup(target, entries.Count);
        entries.Add(new(target, backup));
        if (stage is not null)
            staged.Add(target, stage(target));
    }

    private void Commit(List<TransactionEntry> entries, Dictionary<string, string> staged)
    {
        var journal = JsonSerializer.SerializeToUtf8Bytes(
            new TransactionJournal(JournalVersion, entries, Root), ModCompactJson.Default.TransactionJournal);
        Replace(_journal, journal);

        foreach (var entry in entries)
        {
            if (staged.TryGetValue(entry.Target, out var temporary))
                File.Move(temporary, entry.Target, overwrite: true);
            else
                File.Delete(entry.Target);
        }

        File.Delete(_journal);
    }

    // A failed rollback keeps the journal, so the next open retries it; the caller still sees both errors.
    private void RollBack(Exception failure)
    {
        try
        {
            Recover();
        }
        catch (Exception recovery)
        {
            // The values keep both messages localizable; the recovery error stays the inner exception.
            throw new ModException("journalRecoveryFailed",
                "{write} Restoring the previous files also failed: {recovery}",
                recovery,
                [("write", failure.Message), ("recovery", recovery.Message)]);
        }
    }

    private void Cleanup(List<TransactionEntry> entries, Dictionary<string, string> staged)
    {
        foreach (var temporary in staged.Values)
            File.Delete(temporary);

        if (!File.Exists(_journal))
            DeleteBackups(entries);
    }

    private string? Backup(string target, int index)
    {
        if (!File.Exists(target))
            return null;

        var path = PathInside(_work, $"backup-{index}");
        File.Copy(target, path, overwrite: true);
        Flush(path);
        return path;
    }

    private void Recover()
    {
        if (!File.Exists(_journal))
            return;

        // Use the original editor's journal format so either editor can recover an interrupted write.
        var journal = JsonSerializer.Deserialize(
            BoundedRead.ReadAllBytes(_journal, JournalCapBytes), ModCompactJson.Default.TransactionJournal);
        if (journal?.Version != JournalVersion || journal.Entries.Any(entry => entry is null))
            throw new ModException("journalUnsupported", "Unsupported mod transaction journal.");

        var entries = Rebase(journal);
        foreach (var entry in Enumerable.Reverse(entries))
        {
            var target = PathInside(entry.Target);
            if (entry.Backup is null)
                File.Delete(target);
            else
                Restore(target, BackupPath(entry.Backup));
        }

        File.Delete(_journal);
        DeleteBackups(entries);
    }

    // Entries hold absolute paths, so a moved app folder is recovered by re-rooting them from the folder that wrote the journal;
    // the re-rooted paths still go through PathInside before any write.
    private List<TransactionEntry> Rebase(TransactionJournal journal)
    {
        var written = journal.Root is null ? InferWrittenRoot(journal.Entries) : Path.TrimEndingDirectorySeparator(journal.Root);
        if (written is null || string.Equals(written, Root, _pathComparison))
            return journal.Entries;

        return [.. journal.Entries.Select(entry => new TransactionEntry(
            Reroot(entry.Target, written), entry.Backup is null ? null : Reroot(entry.Backup, written)))];
    }

    // Journals from before the root was recorded: a backup sits directly in the work folder,
    // which is the one place that pins the old root down; anything else stays unrecoverable.
    private string? InferWrittenRoot(IEnumerable<TransactionEntry> entries)
    {
        var workSuffix = Path.DirectorySeparatorChar + Path.GetRelativePath(Root, _work);
        foreach (var backup in entries.Select(entry => entry.Backup).OfType<string>())
        {
            var directory = Path.GetDirectoryName(backup);
            if (directory is not null && directory.EndsWith(workSuffix, _pathComparison))
                return directory[..^workSuffix.Length];
        }

        return null;
    }

    private string Reroot(string path, string written)
    {
        var prefix = written + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, _pathComparison))
            throw new ModException("pathOutsideApp", "Path outside the app folder: {path}", ("path", path));

        return PathInside(path[prefix.Length..]);
    }

    private string BackupPath(string path)
    {
        var backup = PathInside(path);
        if (!string.Equals(Path.GetDirectoryName(backup), _work, _pathComparison))
            throw new ModException("journalBackupOutside", "Backup outside the transaction directory: {path}", ("path", path));

        return backup;
    }

    private void DeleteBackups(IEnumerable<TransactionEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.Backup is not null)
                File.Delete(BackupPath(entry.Backup));
        }

        if (Directory.Exists(_work) && !Directory.EnumerateFileSystemEntries(_work).Any())
            Directory.Delete(_work);
    }

    private static void Replace(string target, byte[] bytes) => MoveInto(target, Stage(target, bytes));

    // Backups are streamed back like they were taken, so a large file never needs to fit in memory or under a cap.
    private static void Restore(string target, string backup) => MoveInto(target, StageCopy(target, backup));

    private static void MoveInto(string target, string temporary)
    {
        try
        {
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    // The journal names the backup, so it must be durable before the target is touched.
    private static void Flush(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write);
        stream.Flush(flushToDisk: true);
    }

    private static string Stage(string target, byte[] bytes) => StageWith(target, stream => stream.Write(bytes));

    private static string StageCopy(string target, string source) =>
        StageWith(target, stream =>
        {
            using var input = File.OpenRead(source);
            input.CopyTo(stream);
        });

    private static string StageWith(string target, Action<FileStream> fill)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".icon-{Guid.NewGuid():N}.tmp");
        try
        {
            using var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);
            fill(stream);
            stream.Flush(flushToDisk: true);
            return temporary;
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
