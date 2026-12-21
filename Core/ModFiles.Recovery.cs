using System.Diagnostics;
using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModFiles
{
    private const string QuarantinePrefix = "unrecovered-journal-";

    // Told once per quarantined journal, so the user learns where the records went; null in tests that do not care.
    internal Action<IssueText>? Notice { get; init; }

    // Runs after the work folder moved and before the journal does; the init seam lets tests fail the second move.
    internal Action<string>? BeforeJournalMove { get; init; }

    // A journal that no retry can ever apply; transient IO errors are not this and keep the journal in place.
    private sealed class UnrecoverableJournalException(string reason, Exception? inner = null) : Exception(reason, inner);

    // Every entry is checked before the first restore, so a bad journal never leaves a half-applied recovery.
    private List<TransactionEntry> PlanRecovery()
    {
        var journal = ReadJournal();
        try
        {
            return [.. Rebase(journal).Select(entry => new TransactionEntry(
                PathInside(entry.Target), entry.Backup is null ? null : ExistingBackup(entry.Backup)))];
        }
        catch (ModException failure) when (failure.MessageKey is "pathOutsideApp" or "journalBackupOutside")
        {
            throw new UnrecoverableJournalException(failure.Message, failure);
        }
    }

    // Use the original editor's journal format so either editor can recover an interrupted write.
    private TransactionJournal ReadJournal()
    {
        // Its size is permanent, so it is set aside like any unreadable journal, and without being read.
        if (new FileInfo(_journal).Length > JournalCapBytes)
            throw new UnrecoverableJournalException($"The journal is larger than {JournalCapBytes} bytes.");

        var bytes = BoundedRead.ReadAllBytes(_journal, JournalCapBytes);
        TransactionJournal? journal;
        try
        {
            journal = JsonSerializer.Deserialize(bytes, ModCompactJson.Default.TransactionJournal);
        }
        catch (JsonException failure)
        {
            throw new UnrecoverableJournalException("The journal is not valid.", failure);
        }

        if (journal is null || journal.Entries.Any(entry => entry is null))
            throw new UnrecoverableJournalException("The journal has no usable entries.");

        if (journal.Version != JournalVersion)
            throw new ModException("journalUnsupported", "Unsupported mod transaction journal.");

        if (journal.Root is not null && !Path.IsPathRooted(journal.Root))
            throw new UnrecoverableJournalException("The journal records an invalid root.");

        return journal;
    }

    private string ExistingBackup(string path)
    {
        var backup = BackupPath(path);
        return File.Exists(backup)
            ? backup
            : throw new UnrecoverableJournalException($"The backup is missing: {backup}");
    }

    // Moved, never deleted: the records may be the only copy of a file the user wants back.
    private void Quarantine(UnrecoverableJournalException failure)
    {
        var folder = QuarantineFolder();
        Directory.CreateDirectory(folder);
        MoveRecords(folder);

        Trace.TraceWarning($"Moved an unrecoverable transaction journal to {folder}: {failure.Message}");
        Notice?.Invoke(new IssueText("journalQuarantined",
            "An interrupted save could not be undone safely. Its records were moved to {folder}, and saving works again.",
            [("folder", folder)]));
    }

    // The backups are useless apart from their journal, so a failed second move puts the first back;
    // the folder created for them stays, as nothing is deleted, and the next attempt picks a fresh one.
    private void MoveRecords(string folder)
    {
        var work = Path.Combine(folder, Path.GetFileName(_work));
        var movedWork = Directory.Exists(_work);
        if (movedWork)
            Directory.Move(_work, work);

        try
        {
            BeforeJournalMove?.Invoke(folder);
            File.Move(_journal, Path.Combine(folder, Path.GetFileName(_journal)));
        }
        catch
        {
            if (movedWork)
                TryMoveBack(work);

            throw;
        }
    }

    // The original error is the one worth reporting; a failed undo only leaves the backups where the next attempt finds them.
    private void TryMoveBack(string work)
    {
        try
        {
            Directory.Move(work, _work);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Could not move the transaction backups back from {work}: {failure.Message}");
        }
    }

    private string QuarantineFolder()
    {
        var parent = Path.GetDirectoryName(_journal)!;
        var stamp = $"{QuarantinePrefix}{DateTime.UtcNow:yyyyMMdd-HHmmss}";
        var folder = Path.Combine(parent, stamp);
        for (var attempt = 2; Directory.Exists(folder); attempt++)
            folder = Path.Combine(parent, $"{stamp}-{attempt}");

        return folder;
    }
}
