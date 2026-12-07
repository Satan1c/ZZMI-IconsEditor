using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;
using Xunit;

namespace ZZMI.IconsEditor.Tests;

public sealed class PortablePathsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("zzmi-portable-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Data_root_of_a_plain_folder_is_that_folder()
    {
        var folder = Path.Combine(_root, "app");

        Assert.Equal(folder, AppPaths.ResolveDataRoot(folder + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void Data_root_of_a_mac_bundle_is_the_folder_holding_the_bundle()
    {
        var executable = Path.Combine(_root, "Apps", "Foo.app", "Contents", "MacOS");

        Assert.Equal(Path.Combine(_root, "Apps"), AppPaths.ResolveDataRoot(executable));
    }

    [Fact]
    public void Settings_round_trip_under_the_data_root()
    {
        new Appearance(_root).Select(Appearance.PlainId, persist: true);
        var text = new Localizer(_root);

        Assert.Equal(Appearance.PlainId, new Appearance(_root).Id);
        Assert.Equal(Path.Combine(_root, "settings", "theme"), Directory.GetFiles(AppPaths.SettingsIn(_root)).Single());
        Assert.Equal("en", text.Current.Id);
    }

    [Fact]
    public void Reading_settings_creates_nothing()
    {
        _ = new Appearance(_root);
        _ = new Localizer(_root);

        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void Refused_write_names_the_data_folder()
    {
        var blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "not a folder");

        var error = Assert.Throws<DataFolderNotWritableException>(
            () => new Appearance(blocked).Select(Appearance.PlainId, persist: true));

        Assert.Equal(blocked, error.Folder);
    }

    [Fact]
    public void Lock_file_lives_in_the_mod_editor_folder()
    {
        using var mod = new ModFixture();

        new ModFiles(mod.Root).Acquire().Dispose();

        Assert.True(File.Exists(mod.PathOf("editor", ".lock")));
    }

    [Fact]
    public void An_oversized_theme_settings_file_falls_back_without_blocking_startup()
    {
        Directory.CreateDirectory(AppPaths.SettingsIn(_root));
        File.WriteAllBytes(Path.Combine(AppPaths.SettingsIn(_root), "theme"), new byte[1025]);

        var theme = new Appearance(_root);

        Assert.Equal(Appearance.StreetId, theme.Id);
        var failure = Assert.IsType<Appearance.ThemeFailure>(theme.LoadError);
        Assert.Equal("themeReadFailed", failure.Key);
        Assert.Contains("1 KB", failure.Detail);

        var text = new Localizer(_root);
        Assert.Contains(failure.Detail, text.Format(failure.Key, ("message", failure.Detail)));
    }

    [Fact]
    public void A_theme_file_under_the_cap_still_loads()
    {
        Directory.CreateDirectory(AppPaths.SettingsIn(_root));
        File.WriteAllText(Path.Combine(AppPaths.SettingsIn(_root), "theme"), "plain");

        var theme = new Appearance(_root);

        Assert.Equal(Appearance.PlainId, theme.Id);
        Assert.Null(theme.LoadError);
    }
}
