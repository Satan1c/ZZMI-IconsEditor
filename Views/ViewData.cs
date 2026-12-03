using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

internal sealed record CharacterEntry(Agent Agent, string Name, int SkinCount, SwitchState State, string? ThumbPath);

internal sealed record LibraryData(string Summary, bool CategoryOn, IReadOnlyList<CharacterEntry> Characters);

internal sealed record SkinEntry(Slot Slot, string Name, bool Broken, bool Enabled, string? ThumbPath);

// One loaded character: its skins, and the icon choices of the selected skin (whose active one is previewed).
internal sealed record EditorData(
    Agent Agent,
    string Name,
    SwitchState State,
    IReadOnlyList<SkinEntry> Skins,
    Slot Selected,
    IReadOnlyList<IconChoice> Choices,
    string? FullImage)
{
    internal IconChoice Active => Choices.First(choice => choice.IsActive);

    internal IEnumerable<string> ThumbPaths => Choices.Select(choice => choice.ImagePath)
        .Concat(Skins.Where(skin => skin.ThumbPath is not null).Select(skin => skin.ThumbPath!));
}
