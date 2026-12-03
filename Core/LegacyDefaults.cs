namespace ZZMI.IconsEditor.Core;

internal static class LegacyDefaults
{
    // Only older numbered filenames need this mapping. Named defaults carry their own identity.
    private const string CompatibilityResource = "ZZMI.IconsEditor.Data.legacy-defaults.csv";

    internal static IEnumerable<(Slot Slot, bool IsFlat)> Discover(ModFiles files, bool legacy, ILookup<string, Slot> namedSlots)
    {
        var flat = files.PathInside(ModLayout.Defaults);
        if (!legacy && (!Directory.Exists(flat) || !Directory.EnumerateFiles(flat).Any(DefaultIcons.IsPng)))
            yield break;

        using var stream = typeof(LegacyDefaults).Assembly.GetManifestResourceStream(CompatibilityResource)
            ?? throw new InvalidOperationException("The legacy icon mappings are missing.");
        using var reader = new StreamReader(stream);

        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(',');
            var (name, hash, gender, agent, skin) = (fields[0], fields[1], fields[2], fields[3], fields[4]);
            var slot = new Slot(name, hash, agent, skin, 0, 0, DefaultIcons.ParseCrop(fields[5]), Gender: gender);
            var flatPath = files.PathInside(ModLayout.FlatDefault(slot));
            var legacyPath = legacy ? files.PathInside(LegacyLayout.Default(slot)) : null;
            var hasFlat = File.Exists(flatPath);
            var hasLegacy = File.Exists(legacyPath);
            if (!hasFlat && !hasLegacy)
                continue;

            if (namedSlots[name].FirstOrDefault() is { } named)
            {
                if (named.Hash != hash || named.AgentId != agent || named.SkinId != skin)
                    throw new InvalidDataException($"Conflicting default icon slot: {name}");

                continue;
            }

            if (hasFlat && hasLegacy)
                throw new InvalidDataException($"Duplicate default icon slot: {name}");

            var crop = fields[5].Length == 0 ? "" : $".{fields[5]}";
            var defaultFile = Path.Combine(gender, agent, skin, $"{name}.{hash}{crop}.png");
            var discovered = DefaultIcons.SizeFromPng(slot with { DefaultFile = defaultFile }, hasFlat ? flatPath : legacyPath!);
            yield return (discovered, hasFlat);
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
