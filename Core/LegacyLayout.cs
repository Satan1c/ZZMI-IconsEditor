namespace ZZMI.IconsEditor.Core;

// The web editor's folder layout (also written by earlier versions of this app); it is only read to convert a mod to ModLayout.
internal static class LegacyLayout
{
    internal const string EditorDirectory = "TextureEditor";
    internal const string StateFile = "mod_state.json";
    internal const string LockFile = ".editor.lock";
    internal const string Category = "1Icons";

    internal const string WorkDirectory = $"{EditorDirectory}/{ModLayout.WorkDirectory}";

    internal static readonly string[] Folders = [Category, EditorDirectory, "UserManuals"];

    private const string AssetsDirectory = "assets";
    private const string IniFile = "Icons.ini";

    internal static string[] Default(Slot slot)
    {
        var variant = slot.AgentId == ModWorkspace.PyroisFemale ? new[] { "variants", "pyrois", "female" } : [];
        return [EditorDirectory, "defaults", .. variant, .. Png(slot.LegacyName!)];
    }

    // Same relative layout the web editor kept under TextureEditor/sources; the conversion moves it
    // under editor/sources, so the full-portrait probes mirror each other.
    internal static string[] Source(params string[] parts) => [EditorDirectory, "sources", .. parts];

    internal static string[] Png(string name) => [Category, AssetsDirectory, $"{name}.png"];

    // The key the old state file used for a slot.
    internal static string SlotKey(string name) => $"{Category}/{AssetsDirectory}/{name}.png";

    internal static bool IsMod(string root) =>
        File.Exists(Path.Combine(root, Category, IniFile)) || Directory.Exists(Path.Combine(root, EditorDirectory));
}
