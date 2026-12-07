using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Import;

internal sealed record ZipTextureJob(string Path, IReadOnlyList<Slot> Slots);

/// <summary>Reads each matched archive texture once and converts it on parallel workers, keeping every size guard.</summary>
internal sealed class ZipTextureBatch(ArchiveFiles files, Localizer text)
{
    private const long MaxBatchBytes = ZipIconImport.MaxBatchMegabytes * ByteUnits.Megabyte;

    private readonly IconTexture _textures = new(text);
    private readonly object _archiveLock = new();
    private long _inputBytes;
    private long _outputBytes;
    private volatile bool _overLimit;

    private sealed record JobResult(List<ZipIconMatch> Matches, List<IssueText> Issues);

    internal List<ZipIconMatch> Run(IReadOnlyList<ZipTextureJob> jobs, List<IssueText> issues)
    {
        var results = new JobResult?[jobs.Count];
        var options = new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount };
        Parallel.For(0, jobs.Count, options, (index, state) => results[index] = Convert(jobs[index], state));

        if (_overLimit)
            throw text.Invalid("zipBatchTooLarge", ("limit", ZipIconImport.MaxBatchMegabytes));

        var matches = new List<ZipIconMatch>();
        foreach (var result in results.OfType<JobResult>())
        {
            matches.AddRange(result.Matches);
            issues.AddRange(result.Issues);
        }

        return matches;
    }

    private JobResult? Convert(ZipTextureJob job, ParallelLoopState state)
    {
        try
        {
            var bytes = Read(job.Path);
            if (!Reserve(ref _inputBytes, bytes.Length, state))
                return null;

            return Prepare(job, bytes, state);
        }
        catch (Exception exception)
        {
            // The archive is untrusted: a bad texture becomes an issue per slot instead of failing the import.
            return new([], [.. job.Slots.Select(slot => ImportIssueText.From(exception, job.Path, slot.Hash))]);
        }
    }

    private JobResult? Prepare(ZipTextureJob job, byte[] bytes, ParallelLoopState state)
    {
        // Imports stay at the game reference size (slot.Width/Height), never the 2x editor render
        // size: zip textures are game-interop artifacts, matched by the game's own dimensions.
        // Slots sharing a file and size (both Pyrois portraits) reuse one conversion.
        var converted = new Dictionary<(int Width, int Height), byte[]>();
        var matches = new List<ZipIconMatch>();
        foreach (var slot in job.Slots)
        {
            var size = (slot.Width, slot.Height);
            if (!converted.TryGetValue(size, out var png))
            {
                png = _textures.Prepare(bytes, slot.Width, slot.Height);
                if (!Reserve(ref _outputBytes, png.Length, state))
                    return null;

                converted.Add(size, png);
            }

            matches.Add(new(slot, slot.Hash, job.Path, png));
        }

        return new(matches, []);
    }

    private byte[] Read(string path)
    {
        // ZipArchive is not thread-safe; reading is cheap next to decoding, so only the read is serialized.
        lock (_archiveLock)
            return files.Read(path, ZipIconImport.MaxTextureBytes);
    }

    private bool Reserve(ref long total, int bytes, ParallelLoopState state)
    {
        if (Interlocked.Add(ref total, bytes) <= MaxBatchBytes)
            return true;

        _overLimit = true;
        state.Stop();
        return false;
    }
}
