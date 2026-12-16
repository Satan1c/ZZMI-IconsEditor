using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

internal sealed record CharacterEntry(
    Agent Agent, string Name, int SkinCount, SwitchState State, string? ThumbPath, bool GameOriented);

internal sealed record LibraryData(
    string Summary, bool CategoryOn, IReadOnlyList<CharacterEntry> Characters, bool DiagonalCarousel);

internal sealed record SkinEntry(Slot Slot, string Name, bool Broken, bool Enabled, string? ThumbPath);

// One loaded character: its skins for the selected kind, and the icon choices of the selected skin
// (whose active one is previewed). Kinds lists the shapes this character actually has slots for.
internal sealed record EditorData(
    Agent Agent,
    string Name,
    SwitchState State,
    IconKind Kind,
    IReadOnlyList<IconKind> Kinds,
    IReadOnlyList<SkinEntry> Skins,
    Slot Selected,
    IReadOnlyList<IconChoice> Choices,
    string? BundledFullImage,
    (int Width, int Height)? ActiveImageSize = null,
    bool ShapeOverrideRemoved = false)
{
    internal IconChoice? Active => Choices.FirstOrDefault(choice => choice.IsActive) ?? Choices.FirstOrDefault();

    internal string? FullImage => Active?.SourcePath ?? BundledFullImage;

    internal bool CanRestoreBundled => Active is { IsBundled: false };

    internal IEnumerable<string> ThumbPaths => Choices.Select(choice => choice.ImagePath)
        .Concat(Skins.Where(skin => skin.ThumbPath is not null).Select(skin => skin.ThumbPath!));
}
