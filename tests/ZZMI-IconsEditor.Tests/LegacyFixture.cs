using System.Text.Json;
using SkiaSharp;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

/// <summary>
/// A throwaway mod in the web editor's layout, built from the checked-in defaults.
/// With previousApp it looks like a mod last written by the earlier version of this app: DDS icons and a custom icon with its original.
/// </summary>
internal sealed class LegacyFixture : IDisposable
{
    internal const string CustomId = "custom1";
    internal const string Notes = "notes.txt";

    private static readonly string Defaults = Path.Combine(AppContext.BaseDirectory, "Fixtures", "editor", "defaults");

    internal LegacyFixture(bool previousApp = false)
    {
        Root = Directory.CreateTempSubdirectory("zzmi-legacy-").FullName;
        WriteWebEditorFiles();
        WriteSlots(previousApp);
        if (previousApp)
            WriteCustomIcon();
    }

    internal string Root { get; }

    internal ModWorkspace Open() => ModWorkspace.Open(Root, ModFixture.Table);

    internal string PathOf(params string[] parts) => Path.Combine([Root, .. parts]);

    internal static byte[] Default(string slot) => File.ReadAllBytes(Path.Combine(Defaults, $"{slot}.png"));

    internal void Write(string relative, byte[] bytes)
    {
        var path = PathOf(relative.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    internal void Write(string relative, string text) => Write(relative, System.Text.Encoding.UTF8.GetBytes(text));

    // Same format as ModFiles' journal (paths relative to the mod), so either editor can recover it.
    internal void WriteJournal(string folder, params (string Target, string? Backup)[] entries)
    {
        var items = entries.Select(entry => new Dictionary<string, string?> { ["target"] = entry.Target, ["backup"] = entry.Backup });
        Write($"{folder}/.transaction.json", JsonSerializer.Serialize(new Dictionary<string, object> { ["version"] = 1, ["entries"] = items }));
    }

    internal static string[] Tree(string root) =>
        [.. Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)];

    public void Dispose() => Directory.Delete(Root, recursive: true);

    private void WriteWebEditorFiles()
    {
        Write("manifest.json", "{}");
        Write("image_sizes.csv", "character_id,file\n");
        Write("start_editor.sh", "#!/bin/sh\n");
        Write("1Select/Select.ini", "namespace = CleanIconPack\n");
        Write("TextureEditor/characters.json", "{}");
        Write("TextureEditor/server.py", "print()");
        Write("TextureEditor/static/app.js", "//");
        Write("TextureEditor/static/selection-mask.png", [1]);
        Write("TextureEditor/sources/anby.png", [2]);
        Write("UserManuals/User_Guide.pdf", [3]);
        Write("mod_state.json", """
            {"schema_version":10,"characters":{"anby":true,"ellen":true,"pyrois-male":false,"pyrois-female":true},
             "categories":{"1Select":true},
             "slots":{"1Select/assets/CI_Select_002.png":false,"1Select/assets/CI_Select_055.png":false,"1Select/assets/CI_Select_055_Female.png":true}}
            """);
    }

    private void WriteSlots(bool previousApp)
    {
        foreach (var slot in ModFixture.Table.Slots)
        {
            var png = Default(slot.Name);
            var defaults = slot.AgentId == ModWorkspace.PyroisFemale ? "TextureEditor/defaults/variants/pyrois/female" : "TextureEditor/defaults";
            Write($"{defaults}/1Select/assets/{slot.Name}.png", png);

            if (previousApp)
                Write($"1Select/assets/{slot.Name}.dds", DdsWriter.FromPng(png));
            else
                Write($"1Select/assets/{slot.Name}.png", png);
        }
    }

    private void WriteCustomIcon()
    {
        var variants = $"TextureEditor/image-variants/1Select/assets/{ModFixture.AnbySlot}.png";
        var green = TestImages.SolidPng(ModFixture.TextureSize, SKColors.Green);
        Write($"{variants}/{CustomId}.png", green);
        Write($"TextureEditor/sources/custom/1Select/assets/{ModFixture.AnbySlot}.png/{CustomId}.jpg", [4, 5]);
        var source = $"TextureEditor/sources/custom/1Select/assets/{ModFixture.AnbySlot}.png/{CustomId}.jpg";
        Write($"{variants}/catalog.json", $$$"""
            {"active":"{{{CustomId}}}","variants":[{"id":"{{{CustomId}}}","name":"Custom 1","crop":{"source":"{{{source}}}","zoom":2,"x":0.5,"y":0,"partial":false}}]}
            """);
        Write($"1Select/assets/{ModFixture.AnbySlot}.dds", DdsWriter.FromPng(green));
    }
}
