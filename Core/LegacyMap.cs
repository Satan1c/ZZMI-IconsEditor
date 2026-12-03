using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

// Where each file of a legacy mod goes, and which files are the web editor's own leftovers.
// Paths are relative to the app folder with forward slashes; anything not covered here is the user's.
internal sealed class LegacyMap
{
    private const string Editor = LegacyLayout.EditorDirectory;
    private const string Assets = $"{LegacyLayout.Category}/assets";
    private const string FemaleDefaults = $"{Editor}/defaults/variants/pyrois/female/{Assets}";

    private static readonly string[] RootLeftovers =
    [
        "manifest.json", LegacyLayout.StateFile, "image_sizes.csv", "CleanIconEditor_Lite.exe", "start_editor.bat", "start_editor.sh"
    ];

    private static readonly string[] OtherLeftovers =
    [
        $"{LegacyLayout.Category}/Select.ini",
        $"{Editor}/characters.json", $"{Editor}/server.py", $"{Editor}/{LegacyLayout.LockFile}",
        $"{Editor}/static/app.js", $"{Editor}/static/index.html", $"{Editor}/static/style.css",
        $"{Editor}/static/selection-mask.png", $"{Editor}/static/selection-mask-outline.png",
        $"{Editor}/static/selection-preview-mask.png", $"{Editor}/static/selection-preview-outline.png",
        "UserManuals/User_Guide.pdf", "UserManuals/User_Guide_cht.pdf", "UserManuals/User_Guide_de.pdf",
        "UserManuals/User_Guide_es.pdf", "UserManuals/User_Guide_fr.pdf", "UserManuals/User_Guide_ja.pdf",
        "UserManuals/User_Guide_ko.pdf"
    ];

    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly List<(string From, string To)> _folders = [];
    private readonly HashSet<string> _leftovers = new([.. RootLeftovers, .. OtherLeftovers], StringComparer.Ordinal);

    internal LegacyMap(IEnumerable<Slot> slots, Func<Slot, bool> keepDefault)
    {
        foreach (var slot in slots)
            AddSlot(slot, keepDefault(slot));

        _folders.Add(($"{Editor}/sources/", $"{ModLayout.EditorDirectory}/sources/"));
    }

    internal string? Destination(string path)
    {
        if (_files.TryGetValue(path, out var file))
            return file;

        foreach (var (from, to) in _folders)
        {
            if (path.StartsWith(from, StringComparison.Ordinal))
                return to + path[from.Length..];
        }

        return null;
    }

    internal bool IsLeftover(string path) =>
        Path.GetFileName(path) == ".DS_Store" || path.StartsWith($"{LegacyLayout.WorkDirectory}/", StringComparison.Ordinal) || _leftovers.Contains(path);

    // Crop sources are recorded by path, so a moved original must be re-pointed.
    internal byte[] RewriteCatalog(byte[] json)
    {
        ArtworkCatalog? catalog;
        try
        {
            catalog = JsonSerializer.Deserialize(json, ModCompactJson.Default.ArtworkCatalog);
        }
        catch (JsonException)
        {
            // Left as it is: opening the slot reports the unreadable catalog.
            return json;
        }

        if (catalog is null)
            return json;

        var variants = catalog.Variants.Select(variant =>
            variant is { Crop: { } crop } && Destination(crop.Source) is { } moved ? variant with { Crop = crop with { Source = moved } } : variant);
        return JsonSerializer.SerializeToUtf8Bytes(catalog with { Variants = [.. variants] }, ModCompactJson.Default.ArtworkCatalog);
    }

    private void AddSlot(Slot slot, bool keepDefault)
    {
        if (slot.LegacyName is not { } name)
            return;

        if (!keepDefault)
        {
            _files[ToPath(LegacyLayout.Default(slot))] = ToPath(ModLayout.Default(slot));
            _leftovers.Add($"{Editor}/defaults/{Assets}/{name}.png");
            _leftovers.Add($"{FemaleDefaults}/{name}.png");
        }

        _files[$"{Editor}/edited-artwork/{Assets}/{name}.png"] = ToPath(ModLayout.Parked(slot));
        _folders.Add(($"{Editor}/image-variants/{Assets}/{name}.png/", ToPath(ModLayout.Variants(slot)) + "/"));
        _folders.Insert(0, ($"{Editor}/sources/custom/{Assets}/{name}.png/", ToPath(ModLayout.CustomSources(slot)) + "/"));

        _leftovers.Add($"{Assets}/{name}.png");
        _leftovers.Add($"{Assets}/{name}.dds");
    }

    private static string ToPath(string[] parts) => string.Join('/', parts);
}
