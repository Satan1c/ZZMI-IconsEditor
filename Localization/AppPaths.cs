namespace ZZMI.IconsEditor.Localization;

/// <summary>Raised when the app's own data folder cannot be written, so the UI can tell the user where it is.</summary>
internal sealed class DataFolderNotWritableException(string folder, Exception inner)
    : IOException($"Cannot write to {folder}: {inner.Message}", inner)
{
    internal string Folder { get; } = folder;
}

/// <summary>Where the app keeps its own files: everything lives next to the executable, never in a user profile.</summary>
internal static class AppPaths
{
    private const string SettingsFolder = "settings";
    private const string LanguagesFolder = "languages";
    private const string MacBundleSuffix = ".app";
    private const string MacContentsFolder = "Contents";
    private const string MacExecutableFolder = "MacOS";

    internal static string DataRoot { get; } = ResolveDataRoot(AppContext.BaseDirectory);

    internal static string SettingsIn(string dataRoot) => Path.Combine(dataRoot, SettingsFolder);

    internal static string LanguagesIn(string dataRoot) => Path.Combine(dataRoot, LanguagesFolder);

    // Writing inside a macOS bundle breaks its code signature, so the data sits beside the bundle instead.
    internal static string ResolveDataRoot(string baseDirectory)
    {
        var executable = new DirectoryInfo(Path.TrimEndingDirectorySeparator(baseDirectory));
        var contents = executable.Parent;
        var bundle = contents?.Parent;

        if (executable.Name == MacExecutableFolder && contents?.Name == MacContentsFolder
            && bundle?.Parent is { } outside && bundle.Name.EndsWith(MacBundleSuffix, StringComparison.Ordinal))
        {
            return outside.FullName;
        }

        return executable.FullName;
    }

    /// <summary>Runs a write under the data root, turning a refused write into <see cref="DataFolderNotWritableException"/>.</summary>
    internal static void Write(string dataRoot, Action write)
    {
        try
        {
            write();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A raw IO failure never says which folder failed: wrapping names the data root and keeps the original exception.
            throw new DataFolderNotWritableException(dataRoot, ex);
        }
    }
}
