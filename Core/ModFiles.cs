using System.Diagnostics;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModFiles
{
    private readonly string _lock;
    private readonly string _journal;
    private readonly string _work;
    private readonly StringComparison _pathComparison;

    private const int InitialLockRetryMilliseconds = 10;
    private const int MaxLockRetryMilliseconds = 250;
    private const int LockByteCount = 1;

    internal ModFiles(string root, string folder = ModLayout.EditorDirectory, string lockFile = ModLayout.LockFile)
    {
        Root = CanonicalDirectory(root);

        _pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        // Never deleted: removing it on release would let a waiter lock the unlinked file
        // while a newcomer locks a new one, and the original editor needs the same file to stay.
        _lock = PathInside(folder, lockFile);
        _journal = PathInside(folder, ModLayout.JournalFile);
        _work = PathInside(folder, ModLayout.WorkDirectory);
    }

    internal string Root { get; }

    // The original editor blocks until the lock is free; a bounded wait keeps a stuck holder from hanging this app.
    internal TimeSpan LockTimeout { get; init; } = TimeSpan.FromSeconds(30);

    // Caps gate the recovery reads before buffering; the init seam lets tests shrink them.
    internal long JournalCapBytes { get; init; } = BoundedRead.MaxJournalBytes;
    internal long BackupCapBytes { get; init; } = Crop.MaxImportBytes;

    internal string PathInside(params string[] parts)
    {
        var path = Path.GetFullPath(Path.Combine([Root, .. parts]));
        var relative = Path.GetRelativePath(Root, path);
        if (Path.IsPathRooted(relative) || relative is "." or ".." ||
            relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            throw new ModException("pathOutsideApp", "Path outside the app folder: {path}", ("path", path));

        var current = Root;
        foreach (var part in relative.Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            if (new FileInfo(current).LinkTarget is not null)
                throw new ModException("pathIsSymbolicLink", "An app file or folder is a symbolic link: {path}",
                    ("path", current));
        }

        return path;
    }

    internal FileStream Acquire()
    {
        var handle = OpenLock();
        try
        {
            Recover();
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    // Windows takes a byte-range lock because the original editor locks that range;
    // elsewhere FileShare.None maps to flock, which is what the original uses.
    private FileStream OpenLock()
    {
        if (new FileInfo(_lock).LinkTarget is not null)
            throw new ModException("lockIsSymbolicLink", "The lock file is a symbolic link: {path}", ("path", _lock));

        Directory.CreateDirectory(Path.GetDirectoryName(_lock)!);

        var waited = Stopwatch.StartNew();
        var retry = InitialLockRetryMilliseconds;
        while (true)
        {
            try
            {
                return TryOpenLock();
            }
            catch (DirectoryNotFoundException missing)
            {
                // A vanished data folder is plausible at an untrusted boundary; it gets a localized key
                // instead of escaping as a raw framework message.
                throw ModMessages.DataFolderMissing(missing);
            }
            catch (IOException busy)
            {
                var remaining = LockTimeout - waited.Elapsed;
                if (remaining <= TimeSpan.Zero)
                    throw new ModException("editorBusy", "The app folder is locked by another editor.", busy);

                // Short first waits keep an uncontended handover fast; the clamp keeps the overall timeout exact.
                Thread.Sleep(Math.Min(retry, (int)Math.Ceiling(remaining.TotalMilliseconds)));
                retry = NextLockRetry(retry);
            }
        }
    }

    internal static int NextLockRetry(int milliseconds) => Math.Min(milliseconds * 2, MaxLockRetryMilliseconds);

    private FileStream TryOpenLock()
    {
        var share = OperatingSystem.IsWindows() ? FileShare.ReadWrite : FileShare.None;
        var handle = new FileStream(_lock, FileMode.OpenOrCreate, FileAccess.ReadWrite, share);
        if (!OperatingSystem.IsWindows())
            return handle;

        try
        {
            handle.Lock(0, LockByteCount);
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static string CanonicalDirectory(string root)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!Directory.Exists(path))
            throw new ModException("missingAppFolder", "The app folder is missing: {path}", ("path", path));

        // Match the original editor's lock key even when the selected folder is reached through a symbolic link.
        var current = Path.GetPathRoot(path)!;
        foreach (var segment in path[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = new DirectoryInfo(Path.Combine(current, segment));
            current = directory.ResolveLinkTarget(true)?.FullName ?? directory.FullName;
        }

        return current;
    }
}
