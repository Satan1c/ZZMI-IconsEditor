using ZZMI.IconsEditor.Controls;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;
using ZZMI.IconsEditor.Thumbnails;

namespace ZZMI.IconsEditor.Views;

// What the screens need from the window: names, thumbnails, and the actions that change the mod.
internal interface IEditorHost
{
    Localizer Text { get; }
    ThumbnailCache Thumbnails { get; }
    PillLabels SwitchLabels { get; }

    string L(string key);
    string AgentName(Agent agent);
    string IconLabel(IconChoice choice);

    Task OpenCharacter(Agent agent);
    Task ShowLibrary();
    Task SelectSlot(Slot slot);
    Task SelectKind(Agent agent, IconKind kind);

    Task SetCategory(bool enabled);
    Task SetCharacter(Agent agent, bool enabled);
    Task SetSlot(Slot slot, bool enabled);

    Task ActivateIcon(Slot slot, IconChoice choice);
    Task AddIcon(Slot slot);
    Task RenameIcon(Slot slot, IconChoice choice);
    Task DeleteIcon(Slot slot, IconChoice choice);
    Task RestoreBundled(Slot slot);
    Task RecropIcon(Slot slot);
    Task AdjustCopy(Slot slot);
    Task SeedFromMenuArt(Agent owner, Slot slot);
    Task LoadFullImage(Agent owner, Slot slot, string path);
    Task ResetCharacter(Agent agent);
}
