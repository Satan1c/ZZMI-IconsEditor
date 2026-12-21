using System.Text;
using System.Text.Json;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class ModFilesTests : IDisposable
{
    private readonly ModFixture _mod = new();

    public void Dispose() => _mod.Dispose();

    [Fact]
    public void Interrupted_transaction_is_rolled_back_on_the_next_acquire()
    {
        var files = new ModFiles(_mod.Root);
        var existing = files.PathInside("notes.txt");
        var created = files.PathInside("created.txt");
        var backup = files.PathInside("editor", ".transaction-work", "backup-0");
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.WriteAllText(backup, "old");
        File.WriteAllText(existing, "half-written");
        File.WriteAllText(created, "half-written");
        WriteJournal(files, new[] { (existing, (string?)backup), (created, null) });

        files.Acquire().Dispose();

        Assert.Equal("old", File.ReadAllText(existing));
        Assert.False(File.Exists(created));
        Assert.False(File.Exists(files.PathInside("editor", ".transaction.json")));
        Assert.False(Directory.Exists(files.PathInside("editor", ".transaction-work")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Interrupted_transaction_is_rolled_back_after_the_folder_moves(bool recordsRoot)
    {
        var files = new ModFiles(_mod.Root);
        var existing = files.PathInside("notes.txt");
        var created = files.PathInside("created.txt");
        var backup = files.PathInside("editor", ".transaction-work", "backup-0");
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.WriteAllText(backup, "old");
        File.WriteAllText(existing, "half-written");
        File.WriteAllText(created, "half-written");
        WriteJournal(files, new[] { (existing, (string?)backup), (created, null) }, recordsRoot ? files.Root : null);
        var moved = _mod.Root + "-moved";
        Directory.Move(_mod.Root, moved);

        try
        {
            var relocated = new ModFiles(moved);
            relocated.Acquire().Dispose();
            relocated.Write(new Dictionary<string, byte[]?> { [relocated.PathInside("saved.txt")] = [1] });

            Assert.Equal("old", File.ReadAllText(Path.Combine(moved, "notes.txt")));
            Assert.False(File.Exists(Path.Combine(moved, "created.txt")));
            Assert.True(File.Exists(Path.Combine(moved, "saved.txt")));
        }
        finally
        {
            Directory.Move(moved, _mod.Root);
        }
    }

    [Fact]
    public void Old_journal_without_a_root_still_recovers_in_an_unmoved_folder()
    {
        var files = new ModFiles(_mod.Root);
        var existing = files.PathInside("notes.txt");
        File.WriteAllText(existing, "half-written");
        WriteJournal(files, new[] { (existing, (string?)null) });

        files.Acquire().Dispose();

        Assert.False(File.Exists(existing));
    }

    [Fact]
    public void Journal_pointing_outside_the_app_folder_is_refused_even_with_a_recorded_root()
    {
        var files = new ModFiles(_mod.Root);
        var outside = Path.Combine(Path.GetTempPath(), $"zzmi-outside-{Guid.NewGuid():N}.txt");
        File.WriteAllText(outside, "kept");

        try
        {
            WriteJournal(files, new[] { (outside, (string?)null) }, files.Root);
            Assert.Throws<ModException>(() => files.Acquire());

            WriteJournal(files, new[] { (outside, (string?)null) });
            Assert.Throws<ModException>(() => files.Acquire());

            Assert.Equal("kept", File.ReadAllText(outside));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void Journal_with_a_backup_outside_the_work_folder_is_refused()
    {
        var files = new ModFiles(_mod.Root);
        var target = files.PathInside("notes.txt");
        File.WriteAllText(target, "kept");
        WriteJournal(files, new[] { (target, (string?)files.PathInside("Menu.ini")) });

        Assert.Throws<ModException>(() => files.Acquire());

        Assert.Equal("kept", File.ReadAllText(target));
    }

    [Fact]
    public void Journal_with_a_missing_backup_leaves_the_files_and_the_journal_untouched()
    {
        var files = new ModFiles(_mod.Root);
        var existing = files.PathInside("notes.txt");
        File.WriteAllText(existing, "half-written");
        WriteJournal(files, new[] { (existing, (string?)files.PathInside("editor", ".transaction-work", "backup-0")) });

        Assert.ThrowsAny<IOException>(() => files.Acquire());

        Assert.Equal("half-written", File.ReadAllText(existing));
        Assert.True(File.Exists(files.PathInside("editor", ".transaction.json")));
    }

    [Fact]
    public void Write_replaces_deletes_and_leaves_no_transaction_files()
    {
        var files = new ModFiles(_mod.Root);
        var kept = files.PathInside("a.txt");
        var removed = files.PathInside("b.txt");
        File.WriteAllText(removed, "gone");

        files.Write(new Dictionary<string, byte[]?> { [kept] = Encoding.UTF8.GetBytes("new"), [removed] = null });

        Assert.Equal("new", File.ReadAllText(kept));
        Assert.False(File.Exists(removed));
        Assert.Empty(Directory.GetFileSystemEntries(files.PathInside("editor"), ".*"));
    }

    [Fact]
    public void Write_outside_the_mod_folder_is_refused_and_changes_nothing()
    {
        var files = new ModFiles(_mod.Root);
        var kept = files.PathInside("a.txt");

        Assert.Throws<ModException>(() => files.Write(new Dictionary<string, byte[]?>
        {
            [kept] = [1],
            [Path.Combine(_mod.Root, "..", "outside.txt")] = [2]
        }));

        Assert.False(File.Exists(kept));
    }

    [Fact]
    public async Task Acquire_waits_for_the_holder_to_release()
    {
        var files = new ModFiles(_mod.Root) { LockTimeout = TimeSpan.FromSeconds(10) };
        var holder = files.Acquire();
        var release = Task.Delay(300).ContinueWith(_ => holder.Dispose(), TaskScheduler.Default);

        files.Acquire().Dispose();

        await release;
    }

    [Fact]
    public void Lock_retry_delay_doubles_up_to_a_cap()
    {
        var delays = new List<int> { 10 };
        for (var i = 0; i < 8; i++)
            delays.Add(ModFiles.NextLockRetry(delays[^1]));

        Assert.Equal([10, 20, 40, 80, 160, 250, 250, 250, 250], delays);
    }

    [Fact]
    public void Acquire_reports_a_held_lock_after_the_timeout()
    {
        var files = new ModFiles(_mod.Root) { LockTimeout = TimeSpan.FromMilliseconds(300) };
        using var holder = files.Acquire();

        var error = Assert.Throws<ModException>(() => files.Acquire());

        Assert.StartsWith("The app folder is locked by another editor", error.Message, StringComparison.Ordinal);
        Assert.IsType<IOException>(error.InnerException);
    }

    [Fact]
    public void An_oversized_journal_blocks_recovery_with_the_keyed_failure()
    {
        var files = new ModFiles(_mod.Root) { JournalCapBytes = 1024 };
        var journal = files.PathInside("editor", ".transaction.json");
        File.WriteAllBytes(journal, new byte[2048]);

        var error = Assert.Throws<ModException>(() => files.Acquire());

        Assert.Equal("fileTooLarge", error.MessageKey);

        // The blocked recovery must not delete the journal: the oversized file is the evidence of the interrupted write.
        Assert.True(File.Exists(journal));
        Assert.Equal(2048, new FileInfo(journal).Length);
    }

    [Fact]
    public void A_backup_larger_than_the_import_limit_is_still_restored()
    {
        var files = new ModFiles(_mod.Root);
        var existing = files.PathInside("notes.txt");
        var backup = files.PathInside("editor", ".transaction-work", "backup-0");
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        var large = new byte[Crop.MaxImportBytes + ByteUnits.Megabyte];
        large[^1] = 7;
        File.WriteAllBytes(backup, large);
        File.WriteAllText(existing, "half-written");
        WriteJournal(files, new[] { (existing, (string?)backup) });

        files.Acquire().Dispose();

        Assert.Equal(large.Length, new FileInfo(existing).Length);
        Assert.Equal(7, File.ReadAllBytes(existing)[^1]);
        Assert.Empty(Directory.GetFileSystemEntries(files.Root, ".icon-*"));
    }

    private static void WriteJournal(ModFiles files, IEnumerable<(string Target, string? Backup)> entries, string? root = null) =>
        File.WriteAllBytes(
            files.PathInside("editor", ".transaction.json"),
            JsonSerializer.SerializeToUtf8Bytes(
                new TransactionJournal(1, [.. entries.Select(entry => new TransactionEntry(entry.Target, entry.Backup))], root),
                ModCompactJson.Default.TransactionJournal));
}
