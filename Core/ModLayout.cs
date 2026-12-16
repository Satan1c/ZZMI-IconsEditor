namespace ZZMI.IconsEditor.Core;

// Every path inside the app folder, as segments for ModFiles.PathInside.
// Only the game reads the top level (one ini per shape, and icons); everything the editor keeps lives under editor/.
internal static class ModLayout
{
    internal const string MenuIniFile = "Menu.ini";
    internal const string CircleIniFile = "Circle.ini";
    internal const string RectangleIniFile = "Rectangle.ini";
    internal const string IconsDirectory = "icons";
    internal const string EditorDirectory = "editor";
    internal const string LockFile = ".lock";
    internal const string JournalFile = ".transaction.json";
    internal const string WorkDirectory = ".transaction-work";
    internal const string CatalogFile = "catalog.json";

    private const string StateFile = "state.json";
    private const string DefaultsDirectory = "defaults";
    private const string VariantsDirectory = "variants";
    private const string SourcesDirectory = "sources";
    private const string CustomDirectory = "custom";

    internal static string[] Defaults => [EditorDirectory, DefaultsDirectory];

    internal static string[] State => [EditorDirectory, StateFile];

    internal static string[] Settings => [EditorDirectory, "settings.json"];

    internal static string[] ProfileAvatar(Agent agent) => [EditorDirectory, "profile-avatars", $"{agent.Id}.webp"];

    internal static string[] MindscapePortrait(Agent agent) => Source("mindscape", $"{agent.Id}.png");

    internal static string[] Texture(Slot slot) => [IconsDirectory, "default", .. SlotFolders(slot), slot.TextureFile];

    // 3DMigoto resolves this relative to the ini, which sits in the app folder.
    internal static string IniFilename(Slot slot) => string.Join('/', Texture(slot));

    internal static string[] Default(Slot slot) => [.. Defaults, slot.DefaultFile ?? $"{slot.Name}.png"];

    internal static string[] RenderedDefault(Slot slot)
    {
        var filename = slot.DefaultFile ?? $"{slot.Name}.png";
        return slot.FullSource is null
            ? [EditorDirectory, "rendered-defaults", filename]
            : [EditorDirectory, "rendered-defaults", "from-sources", filename];
    }

    // Kind slots keep their variants in a kind-scoped folder; the menu keeps the original pre-shape path.
    internal static string[] Variants(Slot slot) => slot.Kind == IconKind.Menu
        ? [EditorDirectory, VariantsDirectory, .. SlotFolders(slot)]
        : [EditorDirectory, VariantsDirectory, .. SlotFolders(slot), slot.Kind.Suffix()];

    internal static string[] PortraitManifest => Source("slots.json");

    internal static string[] Source(params string[] parts) => [EditorDirectory, SourcesDirectory, .. parts];

    internal static string[] CustomSources(Slot slot) => Source([CustomDirectory, .. SlotFolders(slot)]);

    private static string[] SlotFolders(Slot slot) => [slot.Gender!, slot.AgentId, slot.SkinId];

    internal static bool IsMod(string root) => Directory.Exists(Path.Combine([root, .. Defaults])) ||
        File.Exists(Path.Combine([root, .. PortraitManifest]));
}
