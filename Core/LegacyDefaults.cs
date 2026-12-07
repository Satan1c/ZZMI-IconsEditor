namespace ZZMI.IconsEditor.Core;

internal static class LegacyDefaults
{
    // Only older numbered filenames need this mapping. Named defaults carry their own identity.
    private const string CompatibilityResource = "ZZMI.IconsEditor.Data.legacy-defaults.csv";

    private static readonly Lazy<IReadOnlyDictionary<string, Slot>> Known = new(() =>
        ReadKnownSlots().ToDictionary(slot => slot.Key, StringComparer.OrdinalIgnoreCase));

    internal static Slot WithAlias(Slot slot)
    {
        if (slot.LegacyName is null && Known.Value.TryGetValue(slot.Key, out var known) && SamePortrait(slot, known))
            return slot with { LegacyAlias = known.LegacyName };

        return slot;
    }

    internal static bool SamePortrait(Slot left, Slot right) =>
        left.Key == right.Key && left.Gender == right.Gender && left.Hash == right.Hash;

    internal static IEnumerable<(Slot Slot, bool IsFlat)> Discover(
        ModFiles files, bool legacy, IReadOnlyDictionary<string, Slot> namedSlots)
    {
        var flat = files.PathInside(ModLayout.Defaults);
        if (!legacy && (!Directory.Exists(flat) || !Directory.EnumerateFiles(flat).Any(DefaultIcons.IsPng)))
            yield break;

        foreach (var slot in Known.Value.Values)
        {
            var flatPath = files.PathInside(ModLayout.FlatDefault(slot));
            var legacyPath = legacy ? files.PathInside(LegacyLayout.Default(slot)) : null;
            var hasFlat = File.Exists(flatPath);
            var hasLegacy = File.Exists(legacyPath);
            if (!hasFlat && !hasLegacy)
                continue;

            if (namedSlots.TryGetValue(slot.Key, out var named))
            {
                if (!SamePortrait(named, slot))
                    throw new ModException("conflictingDefaultSlot", $"Conflicting default icon slot: {slot.Key}",
                        ("slot", slot.Key));

                continue;
            }

            if (hasFlat && hasLegacy)
                throw ModMessages.DuplicateDefaultSlot(slot.Key);

            var discovered = DefaultIcons.SizeFromPng(slot, hasFlat ? flatPath : legacyPath!);
            yield return (discovered, hasFlat);
        }
    }

    private static IEnumerable<Slot> ReadKnownSlots()
    {
        using var stream = typeof(LegacyDefaults).Assembly.GetManifestResourceStream(CompatibilityResource)
            ?? throw new ModException("legacyMappingsMissing", "The legacy icon mappings are missing.");
        using var reader = new StreamReader(stream);

        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(',');
            var (name, hash, gender, agent) = (fields[0], fields[1], fields[2], fields[3]);
            var skin = DefaultIcons.NormalizeSkinId(fields[4]);

            var crop = fields[5].Length == 0 ? "" : $".{fields[5]}";
            var defaultFile = Path.Combine(gender, agent, skin, $"{skin}.{hash.ToLowerInvariant()}{crop}.png");
            yield return new Slot(name, hash, agent, skin, 0, 0, DefaultIcons.ParseCrop(fields[5]), defaultFile, gender, name);
        }
    }

    internal static void MoveFlatFiles(ModFiles files, IEnumerable<Slot> slots)
    {
        var copies = new Dictionary<string, string>();
        var deletes = new Dictionary<string, byte[]?>();
        foreach (var slot in slots)
        {
            var source = files.PathInside(ModLayout.FlatDefault(slot));
            copies.Add(files.PathInside(ModLayout.Default(slot)), source);
            deletes.Add(source, null);
        }

        files.Write(deletes, copies);
    }
}
