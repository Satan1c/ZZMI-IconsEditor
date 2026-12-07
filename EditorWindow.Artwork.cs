using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;

namespace ZZMI.IconsEditor;

// Icon operations on the skin shown in the editor.
internal sealed partial class EditorWindow
{
    private const string PreviousArtwork = ModWorkspace.PreviousVariant;
    private const string ParkedArtwork = ModWorkspace.ParkedVariant;

    // The stored menu texture is already in game orientation,
    // so the seed renders it without flipping it again. SeedArtworkTests reads this same constant,
    // so an accidental change fails the suite instead of silently inverting every seeded icon.
    internal const bool SeedGameOrientation = false;

    // Every change passes the id it saw as active, so Core rejects it if the catalog changed meanwhile.
    private string? ExpectedIcon => editorData?.Active?.Id;

    public string IconLabel(IconChoice choice) => (choice.Id, choice.Name) switch
    {
        (_, null) => L("bundledArtwork"),
        (PreviousArtwork, ModWorkspace.PreviousVariantName) => L("previousArtwork", choice.Name),
        (ParkedArtwork, ModWorkspace.ParkedVariantName) => L("parkedArtwork", choice.Name),
        _ => choice.Name
    };

    public Task ActivateIcon(Slot item, IconChoice choice) => choice.IsActive
        ? Task.CompletedTask
        : ChangeIcons(item, current => current.ActivateArtwork(item, choice.Id, ExpectedIcon));

    public Task RestoreBundled(Slot item) => item.HasArtworkSource
        ? ChangeIcons(item, current => current.ActivateArtwork(item, ModWorkspace.Bundled, ExpectedIcon))
        : Task.CompletedTask;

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

    public Task AddIcon(Slot item) => RunWithFile(L("importImage"),
        FileType("imageFileType", "*.png", "*.jpg", "*.jpeg", "*.webp"),
        path => EditCrop(item, agent ?? throw ModMessages.UnknownAgent(), path, CropSeed.Upload));

    public Task LoadFullImage(Agent owner, Slot item, string path) => Run(() => EditCrop(item, owner, path, CropSeed.FullImage));

    // Bundled defaults are read-only, so this opens the crop dialog on a copy:
    // the agent's full portrait when one exists (upright), otherwise the bundled default for this slot
    // (stored game-oriented, so it is normalized to upright at load). The save (via EditCrop) stores
    // the seed as the new variant's source, making the copy re-croppable.
    public Task AdjustCopy(Slot item) => Run(async () =>
    {
        var current = RequireWorkspace();
        var portrait = current.PreferredKindSource(item);
        var seed = portrait ?? (item.HasArtworkSource ? current.GetDefaultTexture(item) : null);
        if (seed is null)
            throw ModMessages.NoSlots();

        // The bundled-default fallback is the only game-oriented dialog source; a full portrait is
        // an upright raw file.
        await EditCrop(item, agent ?? throw ModMessages.UnknownAgent(), seed, CropSeed.Bundled, gameOrientedSource: portrait is null);
    });

    public Task ResetCharacter(Agent owner) => Restore(SlotsFor(owner).ToArray(), all: false);

    // Seeds an unconfigured kind slot, preferring the agent's full portrait when it exists
    // (the uncropped original keeps the most detail) and falling back to the live menu-card texture.
    // Centered framing, the kind's own mask at the kind's dimensions, saved as a new custom variant.
    // No stored source is kept — seeds are one-shot by design; uploads and the adjust-a-copy path
    // are the re-croppable ones.
    public Task SeedFromMenuArt(Agent owner, Slot target) => Run(async () =>
    {
        var current = RequireWorkspace();
        var source = current.PreferredKindSource(target)
            ?? CardImage(current, RequireSwitches(), owner)
            ?? throw ModMessages.NoSlots();
        var png = await Task.Run(() =>
        {
            using var bitmap = Crop.Load(source);
            using var mask = IconMask.Load(target.Kind);
            // Both stored sources are already in game orientation, so Render must not flip them again;
            // the cubic pre-scale keeps the large downscale free of aliasing.
            // Kind slots render at twice the game reference size (Slot.RenderSize); menu slots stay 1x.
            var (width, height) = target.RenderSize;
            using var scaled = Crop.PreScale(bitmap, width, height);
            return Crop.Render(scaled, mask, width, height, Framing.Centered, gameOrientation: SeedGameOrientation);
        });
        await Task.Run(() => current.SaveArtwork(
            target, png, ExpectedIcon, n => text.Format("customArtworkName", ("number", n)), asNew: true));
        ForgetThumbnails();
        SetStatus(text.Format("saved", ("width", target.Width), ("height", target.Height)));
    });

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
