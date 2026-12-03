namespace ZZMI.IconsEditor.Core;

// The web editor's folder layout (also written by earlier versions of this app); it is only read to convert a mod to ModLayout.
internal static class LegacyLayout
{
    internal const string EditorDirectory = "TextureEditor";
    internal const string StateFile = "mod_state.json";
    internal const string LockFile = ".editor.lock";
    internal const string Category = "1Select";

    internal const string WorkDirectory = $"{EditorDirectory}/{ModLayout.WorkDirectory}";

    internal static readonly string[] Folders = [Category, EditorDirectory, "UserManuals"];

    private const string AssetsDirectory = "assets";
    private const string IniFile = "Select.ini";

    internal static string[] Default(Slot slot)
    {
        var variant = slot.AgentId == ModWorkspace.PyroisFemale ? new[] { "variants", "pyrois", "female" } : [];
        return [EditorDirectory, "defaults", .. variant, Category, AssetsDirectory, $"{slot.Name}.png"];
    }

    internal static string[] Png(Slot slot) => [Category, AssetsDirectory, $"{slot.Name}.png"];

    // The key the old state file used for a slot.
    internal static string SlotKey(Slot slot) => $"{Category}/{AssetsDirectory}/{slot.Name}.png";

    internal static bool IsMod(string root) =>
        File.Exists(Path.Combine(root, Category, IniFile)) || Directory.Exists(Path.Combine(root, EditorDirectory));
}
