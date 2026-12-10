using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;

namespace ZZMI.IconsEditor;

// Icon operations on the skin shown in the editor.
internal sealed partial class EditorWindow
{
    // Every change passes the id it saw as active, so Core rejects it if the catalog changed meanwhile.
    private string? ExpectedIcon => editorData?.Active?.Id;

    public string IconLabel(IconChoice choice) => choice.Name ?? L("bundledArtwork");

    public Task ActivateIcon(Slot item, IconChoice choice) => choice.IsActive
        ? Task.CompletedTask
        : ChangeIcons(item, current => current.ActivateArtwork(item, choice.Id, ExpectedIcon));

    public Task RestoreBundled(Slot item) =>
        ChangeIcons(item, current => current.ActivateArtwork(item, ModWorkspace.Bundled, ExpectedIcon));

    public Task RenameIcon(Slot item, IconChoice choice) => Run(async () =>
    {
        var name = await AskName(L("renameArtwork"), IconLabel(choice));
        if (name is not null)
            await ChangeIconsNow(item, current => current.RenameArtwork(item, choice.Id, name, ExpectedIcon));
    });

    public Task DeleteIcon(Slot item, IconChoice choice) => Run(async () =>
    {
        var prompt = text.Format(choice.IsActive ? "confirmDeleteActiveArtwork" : "confirmDeleteArtwork", ("name", IconLabel(choice)));
        if (await Confirm(L("deleteArtwork"), prompt))
            await ChangeIconsNow(item, current => current.DeleteArtwork(item, choice.Id, ExpectedIcon));
    });

    public Task AddIcon(Slot item) => PickCropImage(item, agent, L("importImage"));

    public Task LoadFullImage(Agent owner, Slot item, string? path, bool gameOriented) => path is null
        ? PickCropImage(item, owner, L("loadFullImage"))
        : Run(() => EditCrop(item, owner, path, CropSeed.FullImage, gameOriented));

    private Task PickCropImage(Slot item, Agent? owner, string title) => RunWithFile(title,
        FileType("imageFileType", "*.png", "*.jpg", "*.jpeg", "*.webp"),
        path => EditCrop(item, owner ?? throw ModMessages.UnknownAgent(), path, CropSeed.Upload));

    // Bundled defaults are read-only, so this opens the crop dialog on a copy:
    // the agent's full portrait when one exists (upright), otherwise the bundled default for this slot
    // (stored game-oriented, so it is normalized to upright at load). The save (via EditCrop) stores
    // the seed as the new variant's source, making the copy re-croppable.
    public Task AdjustCopy(Slot item) => Run(async () =>
    {
        var current = RequireWorkspace();
        var portrait = current.PreferredKindSource(item);
        var seed = portrait ?? current.GetDefaultSource(item);

        // The bundled-default fallback is the only game-oriented dialog source; a full portrait is
        // an upright raw file.
        await EditCrop(item, agent ?? throw ModMessages.UnknownAgent(), seed, CropSeed.Bundled, gameOrientedSource: portrait is null);
    });

    public Task ResetCharacter(Agent owner) => Restore(SlotsFor(owner).ToArray(), all: false);

    private Task ChangeIcons(Slot item, Func<ModWorkspace, ArtworkCatalog> change) => Run(() => ChangeIconsNow(item, change));

    private async Task ChangeIconsNow(Slot item, Func<ModWorkspace, ArtworkCatalog> change)
    {
        var current = RequireWorkspace();
        await Task.Run(() => change(current));
        ForgetThumbnails();
    }

    // Keys already carry the file timestamp, so this only frees entries a rewrite made unreachable.
    private void ForgetThumbnails()
    {
        if (editorData is { } shown)
            thumbnails.Invalidate(shown.ThumbPaths);
    }

    private void AllowImageDrop(Control target)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = slot is not null && !busy ? DragDropEffects.Copy : DragDropEffects.None);
        target.AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            if (slot is { } item && !busy && e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath() is { } path)
                await Run(() => EditCrop(item, agent ?? throw ModMessages.UnknownAgent(), path, CropSeed.Upload));
        });
    }
}
