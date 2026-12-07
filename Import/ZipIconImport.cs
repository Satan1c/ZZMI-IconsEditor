using System.Globalization;
using System.IO.Compression;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Import;

internal sealed record ZipIconMatch(Slot Slot, string Hash, string ArchivePath, byte[] Png);

internal sealed record ZipIconPlan(
    IReadOnlyList<ZipIconMatch> Matches, IReadOnlyList<IssueText> Issues, int Unmatched, int DisabledIniFiles);

internal static class ZipIconImport
{
    internal const int MaxBatchMegabytes = 256;
    internal const int MaxTextureBytes = 24 * ByteUnits.Megabyte;
    private const int MaxZipMegabytes = 512;
    private const int MaxIniFiles = 128;
    private const int MaxIniKilobytes = 256;
    private const int MaxIniBytes = MaxIniKilobytes * ByteUnits.Kilobyte;
    private const int HashDigits = 8;

    internal static ZipIconPlan Prepare(string zipPath, IReadOnlyList<Slot> slots, Localizer text)
    {
        using var stream = File.OpenRead(zipPath);
        if (stream.Length > MaxZipMegabytes * ByteUnits.Megabyte)
            throw text.Invalid("zipTooLarge", ("limit", MaxZipMegabytes));

        ArchiveFiles.EnsureEntryCount(stream, text);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var issues = new List<IssueText>();
        var files = new ArchiveFiles(archive, issues, text);
        var documents = ReadIniFiles(files, issues, text, out var disabled);
        var candidates = new Dictionary<Slot, List<string>>();
        var unmatched = CollectCandidates(documents, new ResourceLookup(documents, files, text), slots, candidates, issues, text);

        var matches = PrepareMatches(files, candidates, issues, text);
        return new(matches, issues, unmatched, disabled);
    }

    private static List<ModIni> ReadIniFiles(ArchiveFiles files, List<IssueText> issues, Localizer text, out int disabled)
    {
        var entries = files.IniFiles.ToArray();
        if (entries.Length > MaxIniFiles)
            throw text.Invalid("zipTooManyInis", ("limit", MaxIniFiles));

        var documents = new List<ModIni>();
        disabled = 0;
        foreach (var (path, entry) in entries)
        {
            if (ModIni.IsDisabled(path))
            {
                disabled++;
                continue;
            }

            try
            {
                documents.Add(ModIni.Parse(path, files.Read(entry, MaxIniBytes), text));
            }
            catch (Exception exception)
            {
                // The archive is untrusted: one bad INI becomes an issue in the review instead of failing the import.
                issues.Add(ImportIssueText.From(exception, path));
            }
        }

        if (entries.Length == 0)
            issues.Add(ImportIssueText.Localized(text["zipNoIni"]));

        return documents;
    }

    private static int CollectCandidates(
        List<ModIni> documents, ResourceLookup resolver, IReadOnlyList<Slot> slots,
        Dictionary<Slot, List<string>> candidates, List<IssueText> issues, Localizer text)
    {
        var slotsByHash = slots.ToLookup(slot => ParseHash(slot.Hash));
        var unmatched = 0;
        var overrides = documents.SelectMany(document => document.Sections.Where(section => section.IsOverride)
            .Select(section => (document, section)));

        foreach (var (document, section) in overrides)
        {
            var hashes = section.Values("hash").ToArray();
            if (hashes.Length != 1 || ParseHash(hashes[0]) is not { } hash)
            {
                issues.Add(ImportIssueText.Localized(text.Format("zipHashInvalid", ("path", document.Path), ("section", section.Name))));
                continue;
            }

            var targets = slotsByHash[hash].ToArray();
            if (targets.Length == 0)
            {
                unmatched++;
                continue;
            }

            ResolveCandidate(resolver, document, section, hash, targets, candidates, issues);
        }

        return unmatched;
    }

    private static void ResolveCandidate(
        ResourceLookup resolver, ModIni document, IniSection section, uint hash, Slot[] targets,
        Dictionary<Slot, List<string>> candidates, List<IssueText> issues)
    {
        try
        {
            var (path, resources) = resolver.Resolve(document, section);
            foreach (var slot in ResolveSlots(targets, path, resources))
            {
                if (!candidates.TryGetValue(slot, out var paths))
                    candidates.Add(slot, paths = []);

                paths.Add(path);
            }
        }
        catch (Exception exception)
        {
            issues.Add(ImportIssueText.From(exception, document.Path,
                hash.ToString("X8", CultureInfo.InvariantCulture), section.Name));
        }
    }

    // A shared hash is one in-game texture, so an ambiguous match applies the image to every slot using it.
    private static Slot[] ResolveSlots(Slot[] targets, string path, IReadOnlyList<string> resources)
    {
        if (targets.Length == 1)
            return targets;

        var matched = targets.Where(slot => MatchesSlotIdentity(slot, path, resources)).ToArray();

        return matched.Length == 1 ? matched : targets;
    }

    private static bool MatchesSlotIdentity(Slot slot, string path, IReadOnlyList<string> resources)
    {
        if (resources.Contains(slot.Resource, StringComparer.OrdinalIgnoreCase))
            return true;

        if (slot.IsNamed && ("/" + path).EndsWith("/" + ModLayout.IniFilename(slot), StringComparison.OrdinalIgnoreCase))
            return true;

        return slot.LegacyName is { } alias && (resources.Contains($"Resource{alias}", StringComparer.OrdinalIgnoreCase)
            || Path.GetFileNameWithoutExtension(path).Equals(alias, StringComparison.OrdinalIgnoreCase));
    }

    private static List<ZipIconMatch> PrepareMatches(
        ArchiveFiles files, Dictionary<Slot, List<string>> candidates, List<IssueText> issues, Localizer text) =>
        new ZipTextureBatch(files, text).Run(PlanJobs(candidates, issues, text), issues);

    private static List<ZipTextureJob> PlanJobs(
        Dictionary<Slot, List<string>> candidates, List<IssueText> issues, Localizer text)
    {
        var accepted = new List<(Slot Slot, string Path)>();
        foreach (var (slot, entries) in candidates)
        {
            var paths = entries.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (paths.Length > 1)
            {
                issues.Add(ImportIssueText.Localized(text.Format("zipConflict", ("hash", slot.Hash), ("paths", string.Join(", ", paths)))));
                continue;
            }

            if (entries.Count > 1)
                issues.Add(ImportIssueText.Localized(text.Format("zipDuplicate", ("hash", slot.Hash), ("path", paths[0]))));

            accepted.Add((slot, paths[0]));
        }

        return [.. accepted.GroupBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ZipTextureJob(group.Key, [.. group.Select(item => item.Slot)]))];
    }

    private static uint? ParseHash(string text)
    {
        var value = text.AsSpan();
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            value = value[2..];

        return value.Length == HashDigits && uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hash)
            ? hash
            : null;
    }
}
