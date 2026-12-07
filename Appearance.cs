using Avalonia;
using Avalonia.Controls;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor;

internal sealed class Appearance
{
    public const string StreetId = "street";
    public const string PlainId = "plain";

    // A key-based shape so the startup channel can localize it, matching the Localizer.LoadErrors channel.
    internal sealed record ThemeFailure(string Key, string Detail, ModException? Cause = null);

    private readonly string dataRoot;
    private readonly string settings;
    private ResourceDictionary? published;

    public Appearance(string dataRoot)
    {
        this.dataRoot = dataRoot;
        settings = Path.Combine(AppPaths.SettingsIn(dataRoot), "theme");
        Select(ReadSavedId());
    }

    public string Id { get; private set; } = StreetId;
    public ThemeFailure? LoadError { get; private set; }

    // Called from the UI with ids the app itself knows; the unknown-id branch guards only hand-edited files.
    public void Select(string id, bool persist = false)
    {
        var selected = id switch
        {
            PlainId => PlainId,
            StreetId => StreetId,
            _ => FallbackFromUnknown(id)
        };

        if (persist)
            AppPaths.Write(dataRoot, () => WriteSaved(selected));

        Id = selected;
        Publish();
    }

    // A hand-edited settings file can hold any id: the street theme is used and the mismatch is shown through LoadError.
    private string FallbackFromUnknown(string id)
    {
        LoadError = new ThemeFailure("themeUnknown", id);
        return StreetId;
    }

    // Windows read the theme dynamically, so swapping the dictionary restyles open ones without a restart.
    private void Publish()
    {
        // Storage-only callers (tests, tools) have no application to style.
        if (Application.Current is not { } app)
            return;

        var next = ThemeResources.Build(Id);
        app.Resources.MergedDictionaries.Add(next);
        if (published is not null)
            app.Resources.MergedDictionaries.Remove(published);

        published = next;
    }

    private void WriteSaved(string id) => AtomicWrite.Text(settings, id);

    // A broken settings file must not block startup: the street theme is used and the cause is shown through LoadError.
    private string ReadSavedId()
    {
        if (!File.Exists(settings))
            return StreetId;

        try
        {
            return BoundedRead.ReadAllText(settings, BoundedRead.MaxThemeBytes).Trim();
        }
        catch (Exception ex)
        {
            // Key + raw cause (file exceptions carry no message key); the reader formats the sentence at display time.
            // A ModException cause keeps its own key, so the cap message localizes too.
            LoadError = new ThemeFailure("themeReadFailed", ex.Message, ex as ModException);
            return StreetId;
        }
    }
}
