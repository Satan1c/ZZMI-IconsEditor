using System.Diagnostics;
using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModFiles
{
    private const string QuarantinePrefix = "unrecovered-journal-";

    // Told once per quarantined journal, so the user learns where the records went; null in tests that do not care.
    internal Action<IssueText>? Notice { get; init; }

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
        if (Directory.Exists(_work))
            Directory.Move(_work, Path.Combine(folder, Path.GetFileName(_work)));

        File.Move(_journal, Path.Combine(folder, Path.GetFileName(_journal)));

        Trace.TraceWarning($"Moved an unrecoverable transaction journal to {folder}: {failure.Message}");
        Notice?.Invoke(new IssueText("journalQuarantined",
            "An interrupted save could not be undone safely. Its records were moved to {folder}, and saving works again.",
            [("folder", folder)]));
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
