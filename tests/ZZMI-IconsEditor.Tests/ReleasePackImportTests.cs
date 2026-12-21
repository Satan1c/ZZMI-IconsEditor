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
        using var blocked = BlockRemoval(staging.Path);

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

    [Fact]
    public void A_successful_import_removes_staging_folders_left_by_a_crash()
    {
        var stale = StaleStaging(("deep", "left.bin"));
        var other = new[] { ".import-keep", ".import-" + new string('A', 32), ".import-" + new string('a', 33), "import-" + new string('a', 32) }
            .Select(name => Directory.CreateDirectory(Path.Combine(root, "editor", name)).FullName).ToArray();

        InstallAlice();

        Assert.False(Directory.Exists(stale));
        Assert.All(other, folder => Assert.True(Directory.Exists(folder)));
    }

    [Fact]
    public void A_running_import_staging_folder_survives_another_imports_sweep()
    {
        var stale = StaleStaging();
        using var running = new PackStaging(new ModFiles(root));
        File.WriteAllText(Path.Combine(running.Path, "partial.bin"), "extracting");

        InstallAlice();

        Assert.True(File.Exists(Path.Combine(running.Path, "partial.bin")));
        Assert.False(Directory.Exists(stale));
    }

    [Fact]
    public async Task The_sweep_waits_for_the_app_lock_held_by_another_instance()
    {
        var stale = StaleStaging();
        var holder = new ModFiles(root).Acquire();
        var import = Task.Run(InstallAlice);

        await Task.Delay(300);

        Assert.False(import.IsCompleted);
        Assert.True(Directory.Exists(stale));

        holder.Dispose();

        Assert.Equal(1, await import);
        Assert.False(Directory.Exists(stale));
    }

    [Fact]
    public void A_fresh_staging_folder_without_an_owner_file_is_kept()
    {
        var fresh = Directory.CreateDirectory(Path.Combine(root, "editor", ".import-" + Guid.NewGuid().ToString("N"))).FullName;

        InstallAlice();

        Assert.True(Directory.Exists(fresh));
    }

    [Fact]
    public void A_staging_folder_with_an_unheld_owner_file_is_removed_at_once()
    {
        var fresh = Directory.CreateDirectory(Path.Combine(root, "editor", ".import-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(fresh, ".owner"), "");

        InstallAlice();

        Assert.False(Directory.Exists(fresh));
    }

    [Fact]
    public void A_staging_folder_that_cannot_be_removed_does_not_fail_the_import()
    {
        var stale = StaleStaging(("", "locked.bin"));
        using var blocked = BlockRemoval(stale);

        Assert.Equal(1, InstallAlice());

        if (!Environment.IsPrivilegedProcess)
            Assert.True(Directory.Exists(stale));
    }

    [Fact]
    public void A_staging_name_that_is_a_symbolic_link_is_not_followed()
    {
        // Creating links needs a privilege on Windows, and the sweep treats junctions the same way.
        if (OperatingSystem.IsWindows())
            return;

        var outside = Directory.CreateTempSubdirectory("zzmi-outside-").FullName;
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "kept");
        var link = Path.Combine(root, "editor", ".import-" + new string('b', 32));
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        Directory.CreateSymbolicLink(link, outside);

        try
        {
            InstallAlice();

            Assert.Equal("kept", File.ReadAllText(Path.Combine(outside, "keep.txt")));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void A_smaller_pack_removes_only_the_portraits_the_old_manifest_named()
    {
        InstallPortraits("alice", "bob");
        var sources = Path.Combine(root, "editor", "sources");
        var custom = Path.Combine(sources, "custom", "mine.png");
        var mindscape = Path.Combine(sources, "mindscape", "bob.png");
        var unlisted = Path.Combine(sources, "unlisted.png");
        foreach (var path in new[] { custom, mindscape, unlisted })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "mine");
        }

        InstallPortraits("alice");

        Assert.True(File.Exists(Path.Combine(sources, "alice.png")));
        Assert.False(File.Exists(Path.Combine(sources, "bob.png")));
        Assert.All(new[] { custom, mindscape, unlisted }, path => Assert.Equal("mine", File.ReadAllText(path)));
        AssertNoStaging();
    }

    [Fact]
    public void A_portrait_a_custom_icon_was_cropped_from_is_kept()
    {
        InstallPortraits("alice", "bob");
        var catalog = Path.Combine(root, "editor", "variants", "female", "alice", "default", "catalog.json");
        Directory.CreateDirectory(Path.GetDirectoryName(catalog)!);
        File.WriteAllText(catalog, """
            {"active":"mine","variants":[{"id":"mine","name":"Mine",
            "crop":{"source":"editor/sources/bob.png","zoom":1,"x":0,"y":0,"partial":false}}]}
            """);

        InstallPortraits("alice");

        Assert.True(File.Exists(Path.Combine(root, "editor", "sources", "bob.png")));
    }

    [Fact]
    public void An_avatars_only_pack_removes_no_portraits()
    {
        InstallPortraits("alice", "bob");

        Install(("editor/profile-avatars/alice.webp", Webp()));

        Assert.True(File.Exists(Path.Combine(root, "editor", "sources", "bob.png")));
    }

    [Fact]
    public void An_unreadable_old_manifest_does_not_stop_the_new_pack_installing()
    {
        InstallPortraits("alice", "bob");
        File.WriteAllText(Path.Combine(root, "editor", "sources", "slots.json"), "{ not json");

        Assert.Equal(1, InstallPortraits("alice"));

        Assert.True(File.Exists(Path.Combine(root, "editor", "sources", "bob.png")));
        Assert.Single(ModWorkspace.Open(root).Slots);
    }

    [Fact]
    public void A_hand_placed_manifest_cannot_reach_the_custom_folder_through_a_trailing_dot()
    {
        InstallPortraits("alice", "bob");
        var sources = Path.Combine(root, "editor", "sources");
        var manifest = Path.Combine(sources, "slots.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace(
            "\"bob.png\"", "\"custom./bob.png\""));
        var dotted = Path.Combine(sources, "custom.", "bob.png");
        Directory.CreateDirectory(Path.GetDirectoryName(dotted)!);
        File.WriteAllText(dotted, "mine");

        Assert.Equal(1, InstallPortraits("alice"));

        Assert.Equal("mine", File.ReadAllText(dotted));
    }

    [Fact]
    public void A_portrait_that_is_a_symbolic_link_is_not_followed_out_of_the_sources_folder()
    {
        // Creating links needs a privilege on Windows.
        if (OperatingSystem.IsWindows())
            return;

        InstallPortraits("alice", "bob");
        var outside = Directory.CreateTempSubdirectory("zzmi-outside-").FullName;
        var target = Path.Combine(outside, "keep.png");
        File.WriteAllText(target, "kept");
        var link = Path.Combine(root, "editor", "sources", "bob.png");
        File.Delete(link);
        File.CreateSymbolicLink(link, target);

        try
        {
            Assert.Equal(1, InstallPortraits("alice"));

            Assert.Equal("kept", File.ReadAllText(target));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void A_nul_byte_in_the_old_manifest_does_not_stop_the_new_pack_installing()
    {
        InstallPortraits("alice", "bob");
        var manifest = Path.Combine(root, "editor", "sources", "slots.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("bob.png", "bob\\u0000.png"));

        Assert.Equal(1, InstallPortraits("alice"));

        Assert.True(File.Exists(Path.Combine(root, "editor", "sources", "bob.png")));
    }

    [Fact]
    public void A_nul_byte_in_a_catalog_source_does_not_stop_the_new_pack_installing()
    {
        InstallPortraits("alice", "bob");
        var catalog = Path.Combine(root, "editor", "variants", "female", "alice", "default", "catalog.json");
        Directory.CreateDirectory(Path.GetDirectoryName(catalog)!);
        File.WriteAllText(catalog, """
            {"active":"mine","variants":[{"id":"mine","name":"Mine",
            "crop":{"source":"editor/sources/bob\u0000.png","zoom":1,"x":0,"y":0,"partial":false}}]}
            """);

        Assert.Equal(1, InstallPortraits("alice"));

        Assert.True(File.Exists(Path.Combine(root, "editor", "sources", "bob.png")));
    }

    private int? InstallPortraits(params string[] names)
    {
        var slots = names.Select((name, index) =>
            $"\"female/{name}/default/default.menu.{index + 1:X8}.png\":{{\"source\":\"{name}.png\",\"width\":32,\"height\":32}}");
        var entries = names.Select(name => ($"editor/sources/{name}.png", TestImages.SolidPng(32, SKColors.Red)))
            .Prepend(("editor/sources/slots.json", TestImages.Text($"{{{string.Join(',', slots)}}}")));
        return Install([.. entries]);
    }

    private int? InstallAlice() => Install(
        ("editor/sources/slots.json", TestImages.Text(Manifest)), ("editor/sources/alice.png", TestImages.SolidPng(32, SKColors.Red)));

    // A folder shaped like a crashed import's: the exact name, no owner handle, some content, and old enough to be abandoned.
    private string StaleStaging(params (string Folder, string File)[] files)
    {
        var stale = Directory.CreateDirectory(Path.Combine(root, "editor", ".import-" + Guid.NewGuid().ToString("N"))).FullName;
        foreach (var (folder, name) in files)
        {
            var directory = Directory.CreateDirectory(Path.Combine(stale, folder)).FullName;
            File.WriteAllText(Path.Combine(directory, name), "left over");
        }

        Directory.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddHours(-1));
        return stale;
    }

    // Windows refuses to delete a folder with an open file; elsewhere a read-only folder stops its files being unlinked.
    private static IDisposable BlockRemoval(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            var held = new FileStream(Path.Combine(folder, "held.tmp"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            return new Restore(held.Dispose);
        }

        SetUnixMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new Restore(() => SetUnixMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
    }

    private static void SetUnixMode(string folder, UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(folder, mode);
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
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
