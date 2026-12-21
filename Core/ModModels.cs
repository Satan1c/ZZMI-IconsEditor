using System.Text.Json.Serialization;

namespace ZZMI.IconsEditor.Core;

internal sealed record Agent(string Id, string Gender, List<Skin> Skins);

internal sealed record Skin(string Id);

internal sealed record Slot(
    string Name,
    string Hash,
    string AgentId,
    string SkinId,
    int Width,
    int Height,
    int[]? DefaultSourceCrop = null,
    string? DefaultFile = null,
    string? Gender = null)
{
    private const int LegacyShapeScale = 2;
    private const int RectangleWidth = 256;
    private const int RectangleHeight = 128;

    // Not serialized (Slot is never a JSON payload; state files store slot KEYS as dictionary keys).
    // Init-only, like the ModSwitches switch: discovery fills it after construction.
    internal IconKind Kind { get; init; }

    internal string? FullSource { get; init; }

    internal (int Width, int Height) RenderSize => Kind switch
    {
        IconKind.Rectangle => (RectangleWidth, RectangleHeight),
        IconKind.Circle => LegacyShapeSize,
        _ => (Width, Height)
    };

    private (int Width, int Height) LegacyShapeSize => (Width * LegacyShapeScale, Height * LegacyShapeScale);

    // Pack imports and bundled defaults use reference dimensions. Older rectangle crops used double those dimensions.
    internal bool AcceptsTextureSize(int width, int height) =>
        (width, height) == (Width, Height) || (width, height) == RenderSize ||
        (Kind == IconKind.Rectangle && (width, height) == LegacyShapeSize);

    internal string Key => KeyOf(AgentId, SkinId, Kind);

    internal static string KeyOf(string agentId, string skinId, IconKind kind) => kind == IconKind.Menu
        ? $"{agentId}.{skinId}"
        : $"{agentId}.{skinId}.{kind.Suffix()}";

    private string IniSuffix => Kind == IconKind.Menu
        ? $".{IniName(AgentId)}.{IniName(SkinId)}"
        : $".{IniName(AgentId)}.{IniName(SkinId)}.{Kind.IniSegment()}";

    internal string Override => $"TextureOverride{IniSuffix}";

    internal string Resource => $"Resource{IniSuffix}";

    internal string TextureFile => Kind == IconKind.Menu
        ? $"{SkinId}.dds"
        : $"{SkinId}.{Kind.Suffix()}.dds";

    private static string IniName(string id) => string.Join('-', id.Split('-', StringSplitOptions.RemoveEmptyEntries)
        .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
}

internal sealed record ModSwitches(
    int SchemaVersion,
    Dictionary<string, bool> Characters,
    bool Icons,
    Dictionary<string, bool> Slots)
{
    // Positional records only generate init accessors; the switch is toggled in place like the dictionaries.
    internal bool Icons { get; set; } = Icons;

    internal bool IsEnabled(Slot slot) => Icons && Characters[slot.AgentId] && Slots[slot.Key];
}

internal sealed record SavedSwitches(
    int SchemaVersion,
    Dictionary<string, bool>? Characters = null,
    bool? Icons = null,
    Dictionary<string, bool>? Slots = null,
    Dictionary<string, string>? DefaultVariants = null);

internal sealed record WorkspaceSettings(string? DdsFormat = null, bool? ShowProfileAvatars = null, bool DiagonalCarousel = true);

// Crop is set when the variant was cropped from an uploaded image whose original is kept for re-cropping.
internal sealed record ArtworkVariant(
    string Id,
    string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CropParams? Crop = null);

// Source is the original image's path relative to the app folder, with forward slashes.
internal sealed record CropParams(string Source, double Zoom, double X, double Y, bool Partial)
{
    internal Framing ToFraming() => new(Zoom, X, Y);
}

// An uploaded image to keep beside the cropped texture, with the framing that produced it.
internal sealed record CropUpload(byte[] Original, Framing Framing, bool Partial);

// One thumbnail-strip entry: the bundled default (Name is null) or a catalog variant.
// ImagePath is the editor-side PNG, stored in game orientation, so show it through Crop.Upright.
// SourcePath and Crop are set only for a variant whose stored original image can be re-cropped.
internal sealed record IconChoice(
    string Id, string? Name, bool IsBundled, bool IsActive, string ImagePath, string? SourcePath = null, CropParams? Crop = null);

internal enum SwitchState { On, Off, Partial }

internal sealed record ArtworkCatalog(string Active, List<ArtworkVariant> Variants);

// The key + values of a failure the UI localizes; Message is the raw fallback when the error carries no key.
internal sealed record IssueText(string? MessageKey, string Message, (string Name, object Value)[] Values)
{
    internal static IssueText From(Exception error) => error switch
    {
        ModException keyed => new(keyed.MessageKey, keyed.Message, [.. keyed.Values]),
        _ => new(null, error.Message, [])
    };
}

internal sealed record SlotIssue(Slot Slot, IssueText Reason);

internal sealed record RestoreFailure(IssueText Error);

internal sealed record RestoreResult(int Restored, IReadOnlyList<RestoreFailure> Failures);

internal sealed record TransactionEntry(string Target, string? Backup);

internal sealed record TransactionJournal(int Version, List<TransactionEntry> Entries, string? Root = null);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    WriteIndented = true)]
[JsonSerializable(typeof(Dictionary<string, PortraitSlot>))]
[JsonSerializable(typeof(ModSwitches))]
[JsonSerializable(typeof(SavedSwitches))]
[JsonSerializable(typeof(WorkspaceSettings))]
internal sealed partial class ModJson : JsonSerializerContext;

// The original editor writes the catalog and journal as compact JSON.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ArtworkCatalog))]
[JsonSerializable(typeof(TransactionJournal))]
internal sealed partial class ModCompactJson : JsonSerializerContext;
