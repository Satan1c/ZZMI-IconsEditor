namespace ZZMI.IconsEditor.Core;

internal enum ModKind { None, Current, Legacy }

// Every path inside the app folder, as segments for ModFiles.PathInside.
// Only the game reads the top level (Icons.ini and icons); everything the editor keeps lives under editor/.
internal static class ModLayout
{
    internal const string IniFile = "Icons.ini";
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
    private const string ParkedDirectory = "edited";

    internal static string[] Ini => [IniFile];

    internal static string[] Defaults => [EditorDirectory, DefaultsDirectory];

    internal static string[] State => [EditorDirectory, StateFile];

    internal static string[] Texture(Slot slot) => slot.IsNamed
        ? [IconsDirectory, "default", .. SlotFolders(slot), slot.TextureFile]
        : [IconsDirectory, slot.TextureFile];

    // 3DMigoto resolves this relative to the ini, which sits in the app folder.
    internal static string IniFilename(Slot slot) => string.Join('/', Texture(slot));

    internal static string[] Default(Slot slot) => [.. Defaults, slot.DefaultFile ?? $"{slot.Name}.png"];

    internal static string[] FlatDefault(Slot slot) => [.. Defaults, $"{slot.LegacyName}.png"];

    // Kind slots keep their variants in a kind-scoped folder; the menu keeps the original pre-shape path.
    internal static string[] Variants(Slot slot) => slot.Kind == IconKind.Menu
        ? [EditorDirectory, VariantsDirectory, .. SlotFolders(slot)]
        : [EditorDirectory, VariantsDirectory, .. SlotFolders(slot), slot.Kind.Suffix()];

    internal static string[] PreviousVariants(string name) => [EditorDirectory, VariantsDirectory, name];

    internal static string[] Source(params string[] parts) => [EditorDirectory, SourcesDirectory, .. parts];

    internal static string[] CustomSources(Slot slot) => Source([CustomDirectory, .. SlotFolders(slot)]);

    internal static string[] PreviousCustomSources(string name) => Source(CustomDirectory, name);

    internal static string[] Parked(Slot slot) => slot.IsNamed
        ? [EditorDirectory, ParkedDirectory, .. SlotFolders(slot), $"{slot.SkinId}.png"]
        : PreviousParked(slot.Name);

    internal static string[] PreviousParked(string name) => [EditorDirectory, ParkedDirectory, $"{name}.png"];

    private static string[] SlotFolders(Slot slot) =>
        slot.IsNamed ? [slot.Gender!, slot.AgentId, slot.SkinId] : [slot.Name];

    internal static ModKind Detect(string root)
    {
        if (File.Exists(Path.Combine(root, IniFile)) && Directory.Exists(Path.Combine(root, EditorDirectory)))
            return ModKind.Current;

        if (LegacyLayout.IsMod(root))
            return ModKind.Legacy;

        return Directory.Exists(Path.Combine([root, .. Defaults])) ? ModKind.Current : ModKind.None;
    }
}
