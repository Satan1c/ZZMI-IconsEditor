using System.Text;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Import;

internal sealed record IniSection(string Name, List<KeyValuePair<string, string>> Entries)
{
    internal IEnumerable<string> Values(string key) =>
        Entries.Where(entry => entry.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Value);

    internal bool IsResource => Name.StartsWith("Resource", StringComparison.OrdinalIgnoreCase);
    internal bool IsOverride => Name.StartsWith("TextureOverride", StringComparison.OrdinalIgnoreCase);

    internal string[] Bindings()
    {
        var direct = Values("this").Concat(Values("post this")).ToArray();
        if (direct.Length != 0)
            return direct;

        return Entries.Where(entry => entry.Key.StartsWith("ps-t", StringComparison.OrdinalIgnoreCase) &&
                                      entry.Value.StartsWith("Resource", StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.Value).ToArray();
    }
}

internal sealed record ModIni(string Path, string? Namespace, List<IniSection> Sections)
{
    internal static ModIni Parse(string path, byte[] bytes, Localizer text)
    {
        using var stream = new MemoryStream(bytes);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var sections = new List<IniSection>();
        IniSection? section = null;
        string? ns = null;

        while (reader.ReadLine() is { } raw)
        {
            var line = StripComment(raw).Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            if (line.StartsWith('['))
            {
                if (!line.EndsWith(']'))
                    throw text.Invalid("zipIniHeader", ("line", line));

                section = new IniSection(line[1..^1].Trim(), []);
                sections.Add(section);
                continue;
            }

            var equals = line.IndexOf('=');
            if (equals < 0)
                continue;

            var key = line[..equals].Trim();
            var value = line[(equals + 1)..].Trim().Trim('"');
            if (section is not null)
                section.Entries.Add(new(key, value));
            else if (key.Equals("namespace", StringComparison.OrdinalIgnoreCase))
                ns = value.Replace('/', '\\');
        }

        return new(path, ns, sections);
    }

    internal static bool IsDisabled(string path) =>
        path.Split('/').Any(part => part.StartsWith("DISABLED", StringComparison.OrdinalIgnoreCase));

    private static string StripComment(string line)
    {
        var quoted = false;
        for (var index = 0; index < line.Length; index++)
        {
            if (line[index] == '"')
                quoted = !quoted;
            else if (line[index] == ';' && !quoted)
                return line[..index];
        }

        return line;
    }
}
