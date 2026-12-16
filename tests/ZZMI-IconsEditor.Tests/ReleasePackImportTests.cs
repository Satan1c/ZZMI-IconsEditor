using System.IO.Compression;
using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Import;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

public sealed class ReleasePackImportTests : IDisposable
{
    private const string SharedPortrait = "ZZMI-IconsEditor/editor/sources/alice.png";
    private const string Mindscape = "ZZMI-IconsEditor/editor/sources/mindscape/alice.png";
    private readonly string root = Directory.CreateTempSubdirectory("zzmi-release-import-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Release_packs_install_into_a_fresh_app_and_keep_bundled_and_cinema_art_separate()
    {
        var shared = TestImages.SolidPng(32, SKColors.Red);
        var cinema = TestImages.SolidPng(32, SKColors.Blue);
        var manifest = TestImages.Text("""
            {"female/alice/default/default.menu.12345678.png":{"source":"alice.png","width":32,"height":32}}
            """);

        Assert.Equal(1, Install(("ZZMI-IconsEditor/editor/sources/slots.json", manifest), (SharedPortrait, shared)));
        Assert.Equal(1, Install((Mindscape, cinema)));
        using var bitmap = new SKBitmap(2, 2);
        using var avatar = bitmap.Encode(SKEncodedImageFormat.Webp, 90);
        Assert.Equal(1, Install(("editor/profile-avatars/alice.webp", avatar.ToArray())));

        var workspace = ModWorkspace.Open(root);
        var agent = Assert.Single(workspace.Agents);
        Assert.Equal(shared, File.ReadAllBytes(workspace.GetDefaultSource(Assert.Single(workspace.Slots))));
        Assert.Equal(cinema, File.ReadAllBytes(workspace.GetMindscapePortrait(agent)!));
        Assert.True(workspace.HasProfileAvatars());
    }

    [Fact]
    public void Invalid_entries_leave_installed_artwork_intact()
    {
        var original = TestImages.SolidPng(32, SKColors.Red);
        var newArt = TestImages.SolidPng(32, SKColors.Blue);
        Install((Mindscape, original));

        Assert.Throws<InvalidDataException>(() => Install((Mindscape, newArt),
            ("ZZMI-IconsEditor/editor/sources/mindscape/../alice.png", newArt)));

        Assert.Equal(original, File.ReadAllBytes(Path.Combine(root, "editor", "sources", "mindscape", "alice.png")));
        Assert.False(File.Exists(Path.Combine(root, "editor", "sources", "alice.png")));
    }

    [Fact]
    public void A_shared_pack_with_missing_references_is_rejected_and_mod_zips_fall_through()
    {
        Assert.Null(Install(("example.ini", TestImages.Text("[TextureOverrideExample]"))));
        var manifest = TestImages.Text("""
            {"female/alice/default/default.menu.12345678.png":{"source":"alice.png","width":32,"height":32}}
            """);
        Assert.Throws<InvalidDataException>(() => Install(("editor/sources/slots.json", manifest)));
        Assert.False(ModLayout.IsMod(root));
    }

    private int? Install(params (string Path, byte[] Data)[] entries)
    {
        var path = Path.Combine(root, "pack.zip");
        using (var stream = File.Create(path))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            foreach (var (entryPath, data) in entries)
            {
                using var entry = zip.CreateEntry(entryPath).Open();
                entry.Write(data);
            }
        }

        return ReleasePackImport.TryInstall(path, root, new Localizer(root));
    }
}
