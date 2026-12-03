using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Import;

internal sealed class ResourceLookup
{
    private readonly ArchiveFiles _files;
    private readonly Localizer _text;
    private readonly ILookup<(ModIni Origin, string Name), IniSection> _local;
    private readonly ILookup<string, (ModIni Origin, IniSection Section)> _namespaced;

    internal ResourceLookup(IEnumerable<ModIni> documents, ArchiveFiles files, Localizer text)
    {
        _files = files;
        _text = text;
        var resources = documents.SelectMany(ini => ini.Sections.Where(section => section.IsResource)
            .Select(section => (Origin: ini, Section: section))).ToArray();
        _local = resources.ToLookup(item => (item.Origin, item.Section.Name.ToUpperInvariant()), item => item.Section);
        _namespaced = resources.Where(item => !string.IsNullOrEmpty(item.Origin.Namespace))
            .ToLookup(item => $"Resource\\{item.Origin.Namespace}\\{item.Section.Name["Resource".Length..]}",
                StringComparer.OrdinalIgnoreCase);
    }

    internal (string Path, IReadOnlyList<string> Resources) Resolve(ModIni document, IniSection section)
    {
        var names = new List<string>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var binding in section.Bindings().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var (origin, resource) = FindResource(document, binding);

            var filenames = resource.Values("filename").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (filenames.Length != 1)
                throw _text.Invalid("zipResourceFilename", ("name", resource.Name));

            paths.Add(_files.Resolve(origin.Path, filenames[0]));
            names.Add(resource.Name);
        }

        if (paths.Count != 1)
            throw _text.Invalid("zipResourceBinding");

        return (paths.Single(), names);
    }

    private (ModIni Origin, IniSection Section) FindResource(ModIni origin, string binding)
    {
        var name = binding.Replace('/', '\\');
        var matches = name.Contains('\\')
            ? _namespaced[name].ToArray()
            : _local[(origin, name.ToUpperInvariant())].Select(section => (Origin: origin, Section: section)).ToArray();

        if (matches.Length != 1)
            throw _text.Invalid("zipResourceMissing", ("name", binding));

        return matches[0];
    }
}
