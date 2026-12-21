using System.IO.Compression;
using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Import;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

public sealed class ReleasePackImportTests : IDisposable
{
    private const string PublishedRoot = "ZZMI-IconsEditor/editor/";
    private const string Manifest = """
        {"female/alice/default/default.menu.12345678.png":{"source":"alice.png","width":32,"height":32}}
        """;
    private readonly string root = Directory.CreateTempSubdirectory("zzmi-release-import-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Theory]
    [InlineData(PublishedRoot)]
    [InlineData("editor/")]
    [InlineData("")]
    public void Every_accepted_root_installs_the_same_pack(string prefix)
    {
        var shared = TestImages.SolidPng(32, SKColors.Red);

        Assert.Equal(2, Install(
            (prefix + "sources/slots.json", TestImages.Text(Manifest)), (prefix + "sources/alice.png", shared),
            (prefix + "profile-avatars/alice.webp", Webp())));

        var workspace = ModWorkspace.Open(root);
        Assert.Equal(shared, File.ReadAllBytes(workspace.GetDefaultSource(Assert.Single(workspace.Slots))));
        Assert.True(workspace.HasProfileAvatars());
        AssertNoStaging();
    }

    [Fact]
    public void Avatars_install_without_a_manifest()
    {
        Assert.Equal(1, Install(("editor/profile-avatars/alice.webp", Webp())));

        Assert.True(File.Exists(Path.Combine(root, "editor", "profile-avatars", "alice.webp")));
    }

    [Fact]
    public void A_zip_mixing_roots_is_rejected_and_writes_nothing()
    {
        var shared = TestImages.SolidPng(32, SKColors.Red);

        Assert.Throws<InvalidDataException>(() => Install(
            (PublishedRoot + "sources/slots.json", TestImages.Text(Manifest)), ("editor/sources/alice.png", shared)));

        AssertNothingInstalled();
    }

    [Fact]
    public void A_mod_zip_with_a_sources_folder_still_goes_to_mod_import()
    {
        Assert.Null(Install(
            ("example.ini", TestImages.Text("[TextureOverrideExample]")),
            ("sources/alice.png", TestImages.SolidPng(32, SKColors.Red))));

        AssertNothingInstalled();
    }

    [Fact]
    public void Installing_a_second_pack_replaces_defaults_and_keeps_custom_icons()
    {
        var custom = TestImages.SolidPng(32, SKColors.Green);
        var customPath = Path.Combine(root, "editor", "sources", "custom", "mine.png");
        Directory.CreateDirectory(Path.GetDirectoryName(customPath)!);
        File.WriteAllBytes(customPath, custom);
        var second = TestImages.SolidPng(32, SKColors.Blue);
        Install(("editor/sources/slots.json", TestImages.Text(Manifest)), ("editor/sources/alice.png", TestImages.SolidPng(32, SKColors.Red)));

        Install(("editor/sources/slots.json", TestImages.Text(Manifest)), ("editor/sources/alice.png", second));

        var workspace = ModWorkspace.Open(root);
        Assert.Equal(second, File.ReadAllBytes(workspace.GetDefaultSource(Assert.Single(workspace.Slots))));
        Assert.Equal(custom, File.ReadAllBytes(customPath));
    }

    [Theory]
    [InlineData("editor/sources/mindscape/alice.png")]
    [InlineData("editor/sources/custom/alice.png")]
    [InlineData("editor/sources/variants/custom/alice.png")]
    public void Mindscape_and_custom_folders_are_rejected_with_nothing_written(string path)
    {
        var png = TestImages.SolidPng(32, SKColors.Red);

        Assert.Throws<InvalidDataException>(() => Install(
            ("editor/sources/slots.json", TestImages.Text(Manifest)), ("editor/sources/alice.png", png), (path, png)));

        AssertNothingInstalled();
    }

    [Fact]
    public void Invalid_entries_leave_installed_artwork_intact()
    {
        var original = TestImages.SolidPng(32, SKColors.Red);
        var newArt = TestImages.SolidPng(32, SKColors.Blue);
        var manifest = TestImages.Text(Manifest);
        Install(("editor/sources/slots.json", manifest), ("editor/sources/alice.png", original));

        Assert.Throws<InvalidDataException>(() => Install(
            ("editor/sources/slots.json", manifest), ("editor/sources/alice.png", newArt),
            ("editor/sources/../alice.png", newArt)));

        Assert.Equal(original, File.ReadAllBytes(Path.Combine(root, "editor", "sources", "alice.png")));
        AssertNoStaging();
    }

    [Fact]
    public void A_file_that_is_not_a_zip_is_rejected_with_a_localized_message()
    {
        var path = Path.Combine(root, "notes.zip");
        File.WriteAllText(path, "this is not an archive");
        var text = new Localizer(root);

        var error = Assert.Throws<InvalidDataException>(() => ReleasePackImport.TryInstall(path, root, text));

        Assert.Equal(text.Format("zipNotArchive"), error.Message);
    }

    [Fact]
    public void A_pack_with_missing_references_or_manifest_is_rejected()
    {
        var png = TestImages.SolidPng(32, SKColors.Red);

        Assert.Throws<InvalidDataException>(() => Install(("editor/sources/slots.json", TestImages.Text(Manifest))));
        Assert.Throws<InvalidDataException>(() => Install(("editor/sources/alice.png", png)));

        Assert.False(ModLayout.IsMod(root));
        AssertNothingInstalled();
    }

    [Fact]
    public void A_leftover_mindscape_file_does_not_change_the_full_image()
    {
        var shared = TestImages.SolidPng(32, SKColors.Red);
        Install(("editor/sources/slots.json", TestImages.Text(Manifest)), ("editor/sources/alice.png", shared));
        var leftover = Path.Combine(root, "editor", "sources", "mindscape", "alice.png");
        Directory.CreateDirectory(Path.GetDirectoryName(leftover)!);
        File.WriteAllBytes(leftover, TestImages.SolidPng(32, SKColors.Blue));

        var workspace = ModWorkspace.Open(root);
        var full = workspace.GetFullImage(Assert.Single(workspace.Slots), Assert.Single(workspace.Agents));

        Assert.Equal(shared, File.ReadAllBytes(full!));
    }

    [Fact]
    public void A_pack_with_an_unreadable_image_is_rejected_and_leaves_no_editor_folder()
    {
        Assert.Throws<InvalidDataException>(() => Install(
            ("editor/sources/slots.json", TestImages.Text(Manifest)), ("editor/sources/alice.png", TestImages.Text("not an image"))));

        AssertNothingInstalled();
    }

    [Fact]
    public void A_rejected_pack_keeps_an_editor_folder_that_already_existed()
    {
        var marker = Path.Combine(root, "editor", "notes.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        File.WriteAllText(marker, "mine");

        Assert.Throws<InvalidDataException>(() => Install(
            ("editor/sources/slots.json", TestImages.Text(Manifest)), ("editor/sources/alice.png", TestImages.Text("not an image"))));

        Assert.Equal("mine", File.ReadAllText(marker));
        AssertNoStaging();
    }

    [Fact]
    public void A_failed_cleanup_does_not_hide_the_import_error()
    {
        var staging = new PackStaging(new ModFiles(root));
        using var held = new FileStream(Path.Combine(staging.Path, "held.tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(staging.Path, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            void FailImport()
            {
                try
                {
                    throw new InvalidDataException("import failed");
                }
                finally
                {
                    staging.Dispose();
                }
            }

            var error = Assert.Throws<InvalidDataException>(FailImport);

            Assert.Equal("import failed", error.Message);
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(staging.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static byte[] Webp()
    {
        using var bitmap = new SKBitmap(2, 2);
        using var avatar = bitmap.Encode(SKEncodedImageFormat.Webp, 90);
        return avatar.ToArray();
    }

    private void AssertNoStaging()
    {
        var editor = Path.Combine(root, "editor");
        Assert.Empty(Directory.Exists(editor) ? Directory.EnumerateFileSystemEntries(editor, ".import-*") : []);
    }

    private void AssertNothingInstalled()
    {
        Assert.False(Directory.Exists(Path.Combine(root, "editor")));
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
