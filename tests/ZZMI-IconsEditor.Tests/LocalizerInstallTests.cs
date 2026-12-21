using Xunit;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

public sealed class LocalizerInstallTests : IDisposable
{
    private const string Manifest = """{"id":"xx","name":"Test","version":"1.0"}""";
    private const string Messages = "key,text\nlanguage,Sprache\n";
    private const string NewMessages = "key,text\nlanguage,Neue Sprache\n";

    private readonly string dataRoot = Directory.CreateTempSubdirectory("zzmi-localizer-").FullName;

    public void Dispose() => Directory.Delete(dataRoot, recursive: true);

    [Fact]
    public void An_install_interrupted_before_the_manifest_is_skipped_and_the_next_install_completes_it()
    {
        var folder = Path.Combine(AppPaths.LanguagesIn(dataRoot), "xx");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "messages.csv"), Messages);

        var localizer = new Localizer(dataRoot);

        Assert.Empty(localizer.LoadErrors);
        Assert.DoesNotContain(localizer.Languages, pack => pack.Id == "xx");

        localizer.Install(SourceManifest(Manifest, Messages));

        var reloaded = new Localizer(dataRoot);

        Assert.Empty(reloaded.LoadErrors);
        Assert.Equal("Sprache", reloaded["language"]);
    }

    [Fact]
    public void An_upgrade_interrupted_after_the_messages_loads_the_new_messages_under_the_old_manifest()
    {
        new Localizer(dataRoot).Install(SourceManifest(Manifest, Messages));
        File.WriteAllText(Path.Combine(AppPaths.LanguagesIn(dataRoot), "xx", "messages.csv"), NewMessages);

        var reloaded = new Localizer(dataRoot);

        Assert.Empty(reloaded.LoadErrors);
        Assert.Equal("Neue Sprache", reloaded["language"]);
    }

    private string SourceManifest(string manifest, string messages)
    {
        var source = Directory.CreateDirectory(Path.Combine(dataRoot, "pack-source")).FullName;
        File.WriteAllText(Path.Combine(source, "manifest.json"), manifest);
        File.WriteAllText(Path.Combine(source, "messages.csv"), messages);
        return Path.Combine(source, "manifest.json");
    }
}
