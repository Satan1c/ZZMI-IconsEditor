using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Localization;

internal sealed partial class Localizer
{
    private const string EnglishId = "en";
    private const string ManifestFile = "manifest.json";
    private const string MessagesFile = "messages.csv";
    private const string EnglishResource = "ZZMI.IconsEditor.Text.en.messages.csv";
    private const int MaxManifestBytes = 16 * 1024;
    private const int MaxMessagesBytes = ByteUnits.Megabyte;
    private const int MaxSelectionBytes = 256;
    private const int MaxPackNameLength = 100;

    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly Dictionary<string, LanguagePack> _languages = new(StringComparer.Ordinal);
    private readonly LanguagePack _english;
    private readonly string _dataRoot;
    private readonly string _packsDirectory;
    private readonly string _selectionFile;

    internal Localizer(string dataRoot)
    {
        _dataRoot = dataRoot;
        _packsDirectory = AppPaths.LanguagesIn(dataRoot);
        _selectionFile = Path.Combine(AppPaths.SettingsIn(dataRoot), "language.txt");

        // Not a ModException: Localization must not depend on Core,
        // and a missing embedded resource is a broken-build programmer-error path.
        using var stream = typeof(Localizer).Assembly.GetManifestResourceStream(EnglishResource)
            ?? throw new InvalidOperationException("Embedded English messages are missing.");
        using var reader = new StreamReader(stream, Utf8);

        _english = new LanguagePack(EnglishId, "English", CsvMessages.Read(reader.ReadToEnd()));
        _languages.Add(EnglishId, _english);
        Current = _english;
        LoadInstalled();
    }

    internal LanguagePack Current { get; private set; }

    internal IReadOnlyList<LanguagePack> Languages =>
        [.. _languages.Values.OrderBy(pack => pack.Id != EnglishId).ThenBy(pack => pack.Name, StringComparer.Ordinal)];

    // Problems from the startup scan or the latest install: unreadable packs and skipped rows.
    internal IReadOnlyList<string> LoadErrors { get; private set; } = [];

    internal string this[string key] =>
        Current.Messages.TryGetValue(key, out var translated) ? translated : _english.Messages.GetValueOrDefault(key, key);

    internal IEnumerable<string> InEveryLanguage(string key) =>
        _languages.Values.Select(pack => pack.Messages.GetValueOrDefault(key)).OfType<string>().Distinct();

    internal string Format(string key, params (string Name, object Value)[] values)
    {
        return Placeholder().Replace(this[key], match =>
        {
            foreach (var (name, value) in values)
            {
                if (match.Groups[1].Value == name)
                    return Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
            }

            return match.Value;
        });
    }

    internal void Select(string id)
    {
        if (!_languages.TryGetValue(id, out var language))
            throw new InvalidDataException(Format("languageNotInstalled", ("id", id)));

        AppPaths.Write(_dataRoot, () => WriteAtomic(_selectionFile, id + "\n"));
        Current = language;
    }

    internal LanguagePack Install(string manifestFile)
    {
        var (manifest, messages) = ReadPackFiles(Path.GetFullPath(manifestFile));
        var skipped = new List<string>();
        var language = ParsePack(manifest, messages, skipped);
        var folder = Path.Combine(_packsDirectory, language.Id);

        // The manifest goes last: it marks the pack complete,
        // so a crash between the files leaves either an unmarked folder that loading skips
        // or the new messages under the old manifest, both valid.
        AppPaths.Write(_dataRoot, () =>
        {
            WriteAtomic(Path.Combine(folder, MessagesFile), messages);
            WriteAtomic(Path.Combine(folder, ManifestFile), manifest);
        });

        _languages[language.Id] = language;
        LoadErrors = skipped.AsReadOnly();
        Select(language.Id);
        return language;
    }

    private void LoadInstalled()
    {
        var errors = new List<string>();
        LoadPacks(errors);
        LoadSelection(errors);
        LoadErrors = errors.AsReadOnly();
    }

    private void LoadPacks(List<string> errors)
    {
        try
        {
            if (!Directory.Exists(_packsDirectory))
                return;

            foreach (var folder in Directory.EnumerateDirectories(_packsDirectory))
                TryLoadPack(folder, errors);
        }
        catch (Exception exception)
        {
            // Startup must survive any broken pack folder: every failure is reported through LoadErrors.
            errors.Add($"{_packsDirectory}: {exception.Message}");
        }
    }

    private void LoadSelection(List<string> errors)
    {
        try
        {
            if (File.Exists(_selectionFile)
                && _languages.TryGetValue(ReadText(_selectionFile, MaxSelectionBytes).Trim(), out var selected))
            {
                Current = selected;
            }
        }
        catch (Exception exception)
        {
            errors.Add($"{_selectionFile}: {exception.Message}");
        }
    }

    private void TryLoadPack(string folder, List<string> errors)
    {
        // An install interrupted before its manifest landed; the next install of this language replaces it.
        if (!File.Exists(Path.Combine(folder, ManifestFile)))
            return;

        try
        {
            var (manifest, messages) = ReadPackFiles(Path.Combine(folder, ManifestFile));
            var skipped = new List<string>();
            var pack = ParsePack(manifest, messages, skipped);
            if (pack.Id != Path.GetFileName(folder))
                throw new InvalidDataException(this["languageFolderMismatch"]);

            _languages.Add(pack.Id, pack);
            errors.AddRange(skipped.Select(row => $"{pack.Id}: {row}"));
        }
        catch (Exception exception)
        {
            errors.Add($"{folder}: {exception.Message}");
        }
    }

    private LanguagePack ParsePack(string manifest, string messages, List<string> skipped)
    {
        var metadata = JsonSerializer.Deserialize(manifest, PackJson.Default.PackManifest);
        if (metadata?.Id is not { } id || !PackId().IsMatch(id) || id == EnglishId
            || string.IsNullOrWhiteSpace(metadata.Name) || metadata.Name.Length > MaxPackNameLength
            || !Version.TryParse(metadata.Version, out _))
        {
            throw new InvalidDataException(this["languageManifestInvalid"]);
        }

        var translations = CsvMessages.Read(messages, this);
        var usable = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in translations)
        {
            if (key is "gameVersion" or "openMod" or "chooseMod" or "openModHelp" ||
                key.StartsWith("skin.", StringComparison.Ordinal))
                continue;

            if (!_english.Messages.TryGetValue(key, out var english))
                skipped.Add(Format("languageRowUnknown", ("key", key)));
            else if (!HasMatchingPlaceholders(english, value))
                skipped.Add(Format("languagePlaceholders", ("key", key)));
            else
                usable.Add(key, value);
        }

        if (usable.Count == 0)
            throw new InvalidDataException(this["languageNoTranslations"]);

        return new LanguagePack(id, metadata.Name, usable);
    }

    private static bool HasMatchingPlaceholders(string english, string translation)
    {
        var expected = Placeholder().Matches(english).Select(match => match.Value).ToHashSet(StringComparer.Ordinal);
        return expected.SetEquals(Placeholder().Matches(translation).Select(match => match.Value));
    }

    private (string Manifest, string Messages) ReadPackFiles(string manifestFile) =>
        (ReadText(manifestFile, MaxManifestBytes),
         ReadText(Path.Combine(Path.GetDirectoryName(manifestFile)!, MessagesFile), MaxMessagesBytes));

    private string ReadText(string path, int maximumBytes)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > maximumBytes)
            throw new InvalidDataException(Format("languageFileTooLarge", ("path", path)));

        using var reader = new StreamReader(stream, Utf8);
        return reader.ReadToEnd();
    }

    private static void WriteAtomic(string path, string text) => AtomicWrite.Text(path, text);

    [GeneratedRegex(@"\A[a-z][a-z0-9-]{1,29}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PackId();

    [GeneratedRegex(@"\{([a-zA-Z][a-zA-Z0-9_]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
