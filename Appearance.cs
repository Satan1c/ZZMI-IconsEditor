using Avalonia;
using Avalonia.Controls;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor;

internal sealed class Appearance
{
    public const string StreetId = "street";
    public const string PlainId = "plain";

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
    public string? LoadError { get; private set; }

    public void Select(string id, bool persist = false)
    {
        var selected = id == PlainId ? PlainId : StreetId;
        if (persist)
            AppPaths.Write(dataRoot, () => WriteSaved(selected));

        Id = selected;
        Publish();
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

    private void WriteSaved(string id)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);

        // A crash mid-write must not leave a truncated settings file: write a temp file, then move it into place.
        var temporary = settings + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, id);
            File.Move(temporary, settings, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    // A broken settings file must not block startup: the street theme is used and the cause is shown through LoadError.
    private string ReadSavedId()
    {
        if (!File.Exists(settings))
            return StreetId;

        try
        {
            return File.ReadAllText(settings).Trim();
        }
        catch (Exception ex)
        {
            LoadError = ex.Message;
            return StreetId;
        }
    }
}
