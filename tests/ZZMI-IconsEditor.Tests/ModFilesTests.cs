using System.Text;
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

    [Fact]
    public void Journal_with_a_backup_outside_the_work_folder_is_refused()
    {
        var files = new ModFiles(_mod.Root);
        var target = files.PathInside("notes.txt");
        File.WriteAllText(target, "kept");
        WriteJournal(files, new[] { (target, (string?)files.PathInside("Icons.ini")) });

        Assert.Throws<ModException>(() => files.Acquire());

        Assert.Equal("kept", File.ReadAllText(target));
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
    public void Acquire_reports_a_held_lock_after_the_timeout()
    {
        var files = new ModFiles(_mod.Root) { LockTimeout = TimeSpan.FromMilliseconds(300) };
        using var holder = files.Acquire();

        var error = Assert.Throws<ModException>(() => files.Acquire());

        Assert.StartsWith("The app folder is locked by another editor", error.Message, StringComparison.Ordinal);
        Assert.IsType<IOException>(error.InnerException);
    }

    private static void WriteJournal(ModFiles files, IEnumerable<(string Target, string? Backup)> entries)
    {
        var items = entries.Select(entry => $$"""{"target": {{Quote(entry.Target)}}, "backup": {{(entry.Backup is null ? "null" : Quote(entry.Backup))}}}""");
        File.WriteAllText(files.PathInside("editor", ".transaction.json"), $$"""{"version": 1, "entries": [{{string.Join(",", items)}}]}""");
    }

    private static string Quote(string value) => System.Text.Json.JsonSerializer.Serialize(value);
}
