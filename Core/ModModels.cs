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
    string? Gender = null,
    string? LegacyAlias = null)
{
    // The editor renders shape icons at twice the roster size so they stay sharp in the UI; the
    // game contract stays the slot dimensions. Menu slots never scale: their card art IS the
    // interop frame. Every render site and ValidateTexture reads the size from here.
    internal const int KindRenderScale = 2;

    // Not serialized (Slot is never a JSON payload; state files store slot KEYS as dictionary keys).
    // Init-only, like the ModSwitches switch: discovery fills it after construction.
    internal IconKind Kind { get; init; }

    internal bool IsNamed => Gender is not null;

    // True when the slot has a bundled default PNG to fall back to; kind slots start without one.
    internal bool HasArtworkSource => DefaultFile is not null;

    // The size an editor render of this slot must produce: the game reference dimensions for menu
    // slots, twice them for kind slots (see KindRenderScale).
    internal (int Width, int Height) RenderSize => Kind == IconKind.Menu
        ? (Width, Height)
        : (Width * KindRenderScale, Height * KindRenderScale);

    // Whether a PNG of this size may be stored for the slot: menu slots only their game reference
    // size; kind slots their reference size (zip imports convert to it) or the 2x render size.
    // Strict equality — anything between the two is rejected, not clamped.
    internal bool AcceptsTextureSize(int width, int height) =>
        (width, height) == (Width, Height) || (Kind != IconKind.Menu && (width, height) == RenderSize);

    internal string Key => IsNamed
        ? Kind == IconKind.Menu
            ? $"{AgentId}.{SkinId}"
            : $"{AgentId}.{SkinId}.{Kind.Suffix()}"
        : Name;

    // Kind slots are never legacy: null makes every legacy path (LegacyMap, parked fallback, alias
    // lookups) skip them with one guard each, all of which already test this property.
    internal string? LegacyName => IsNamed && Kind == IconKind.Menu ? LegacyAlias : Kind == IconKind.Menu ? Name : null;

    private string IniSuffix => IsNamed
        ? Kind == IconKind.Menu
            ? $".{IniName(AgentId)}.{IniName(SkinId)}"
            : $".{IniName(AgentId)}.{IniName(SkinId)}.{Kind.IniSegment()}"
        : Name;

    internal string Override => $"TextureOverride{IniSuffix}";

    internal string Resource => $"Resource{IniSuffix}";

    internal string TextureFile => !IsNamed
        ? $"{Name}.dds"
        : Kind == IconKind.Menu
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
    Dictionary<string, bool>? Categories = null,
    bool? Icons = null,
    Dictionary<string, bool>? Slots = null,
    Dictionary<string, string>? DefaultVariants = null);

// Crop is set when the variant was cropped from an uploaded image whose original is kept for re-cropping.
internal sealed record ArtworkVariant(
    string Id,
    string Name,
    bool Renamed = false,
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

internal sealed record TransactionJournal(int Version, List<TransactionEntry> Entries);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    WriteIndented = true)]
[JsonSerializable(typeof(ModSwitches))]
[JsonSerializable(typeof(SavedSwitches))]
internal sealed partial class ModJson : JsonSerializerContext;

// The original editor writes the catalog and journal as compact JSON.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ArtworkCatalog))]
[JsonSerializable(typeof(TransactionJournal))]
internal sealed partial class ModCompactJson : JsonSerializerContext;
