using SkiaSharp;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;
using static ZZMI.IconsEditor.Views.Ui;

namespace ZZMI.IconsEditor;

// The crop and re-crop dialogs and saving what they render.
internal sealed partial class EditorWindow
{
    // Host actions may run before the first open; a ModException keeps that failure inside the localization pipeline.
    private EditorData RequireEditorData() =>
        editorData ?? throw ModMessages.NotAMod();

    // Where a crop dialog's source image comes from. Every seed keeps its source on save, so the
    // cropped variant is re-croppable like an upload; only uploads go through the import cap.
    private enum CropSeed
    {
        Upload,    // user-picked file; import caps apply
        FullImage, // a stored original or the agent's full portrait; uncropped framing to start
        Bundled,   // the bundled default for this slot; saved as a new copy, never edited in place
    }

    private async Task EditCrop(Slot current, Agent owner, string path, CropSeed seed, bool gameOrientedSource = false)
    {
        var expected = ExpectedIcon;

        // Only uploads get the import cap at load, but the save re-checks it for raw-file seeds:
        // refuse early rather than after the user has done the crop work.
        if (seed != CropSeed.Upload && !gameOrientedSource)
            Crop.EnsureWithinImportLimit(new FileInfo(path).Length);

        // A game-oriented icon used as a seed is normalized to upright right after load,
        // so preview and pan work in source space and the save render's single flip lands the texture in
        // game orientation. The save stores this same upright bitmap as the re-crop source, so RecropIcon
        // renders it with exactly one flip like every other stored source.
        using var source = await Task.Run(() => Crop.LoadUpright(path, gameOrientedSource, import: seed == CropSeed.Upload));
        using var mask = await Task.Run(() => IconMask.Load(current));

        // Generated defaults reopen with the same framing used to render them.
        // Pre-cropped defaults without recorded framing start with their visible content fitted.
        var (width, height) = current.RenderSize;
        var initial = seed switch
        {
            CropSeed.Bundled when current.FullSource is not null => CropStart.FromPortrait(source, current),
            CropSeed.Bundled when current.DefaultSourceCrop is not null => new CropStart(Framing.FromCrop(source, current), false),
            _ => CropStart.ContentFit(source, width, height)
        };
        var session = NewCropSession(source, mask, current, initial, initial);
        session.CanApplyToAll = SlotsFor(owner, current.Kind).Skip(1).Any();
        var otherKinds = BatchKinds(OtherKindsOf(owner, current.Kind), gameOrientedSource);

        if (await ShowCrop(session, Path.GetFileName(path), current, otherKinds, L("cropAndFocus")))
            await SaveCrop(session, path, current, owner, expected, gameOrientedSource);
    }

    // Reopens the stored original of the active custom icon with the framing it was saved with.
    public Task RecropIcon(Slot current) => Run(async () =>
    {
        var choice = RequireEditorData().Active ?? throw ModMessages.NoSlots();
        var crop = choice.Crop ?? throw ModMessages.CropSourceMissing();
        if (choice.SourcePath is not { } sourcePath)
            throw ModMessages.CropSourceMissing();

        var expected = ExpectedIcon;
        using var source = await Task.Run(() => Crop.Load(sourcePath));
        using var mask = await Task.Run(() => IconMask.Load(current));

        var (width, height) = current.RenderSize;
        var saved = new CropStart(crop.ToFraming(), crop.Partial);
        var session = NewCropSession(source, mask, current, saved, CropStart.ContentFit(source, width, height));
        session.ApplyToAll.IsVisible = false;

        if (await ShowCrop(session, IconLabel(choice), current, [], L("editCrop")))
            await SaveRecrop(session, current, choice, expected);
    });

    private CropSession NewCropSession(SKBitmap source, SKBitmap? mask, Slot current, CropStart initial, CropStart reset) =>
        new(source, mask, current, initial, reset, Caption(""), key => L(key), ex => SetStatus(Describe(ex), error: true));

    private async Task<bool> ShowCrop(
        CropSession session, string caption, Slot current, IReadOnlyList<CropKindGroup> otherKinds, string title)
    {
        var dialog = Dialog(title, CropDialog.Width);
        CropDialog.Fill(dialog, session, caption, current, otherKinds, L, accepted => Close(dialog, accepted));
        session.Draw();

        try
        {
            return await dialog.ShowDialog<bool>(this);
        }
        finally
        {
            await session.CompleteAsync();
        }
    }

    private async Task SaveCrop(CropSession session, string path, Slot current, Agent owner, string? expected, bool gameOrientedSource)
    {
        var target = RequireWorkspace();
        var output = await RenderOutputs(session, current, owner);
        var name = ImportedArtworkName(path);
        var upload = await BuildUpload(session, path, gameOrientedSource);

        await Task.Run(() =>
        {
            if (output.Count == 1)
                target.SaveArtwork(current, output[current], expected, n => text.Format("customArtworkName", ("number", n)), asNew: true, upload);
            else
                target.SaveArtworkBatch(output, name, upload);
        });
        ForgetThumbnails();
        ShowCropSaved(current);
    }

    private async Task<Dictionary<Slot, byte[]>> RenderOutputs(CropSession session, Slot current, Agent owner)
    {
        var targets = session.ApplyToAll.IsChecked == true ? SlotsFor(owner, current.Kind).ToArray() : [current];
        var output = await session.RenderAsync(targets);

        // Checked other kinds join the same batch, rendered through their own masks at their dimensions.
        foreach (var group in session.Previews?.CheckedGroups() ?? [])
        {
            using var mask = await Task.Run(() => IconMask.Load(group.Slots[0]));
            foreach (var slot in group.Slots)
                output[slot] = await session.RenderKindAsync(slot, mask);
        }

        return output;
    }

    // Every seed keeps its source: uploads always did; the full image and the bundled copy now do too,
    // so any adjustment of a default is re-croppable. A game-oriented seed
    // stores its upright normalized bitmap instead of the stored file's raw bytes,
    // so editor/sources keeps its "upright raw files" contract and the re-crop flips exactly once.
    // ReadCroppedSource re-checks the 40 MB cap at save time
    // (the file may have been swapped after the dialog opened).
    private static async Task<CropUpload> BuildUpload(CropSession session, string path, bool gameOrientedSource)
    {
        var original = gameOrientedSource ? Crop.Encode(session.Source) : await ReadCroppedSource(path);
        return new CropUpload(original, session.Framing, session.AllowPartial);
    }

    private async Task SaveRecrop(CropSession session, Slot current, IconChoice choice, string? expected)
    {
        var target = RequireWorkspace();
        var output = await session.RenderAsync([current]);
        var (framing, partial) = (session.Framing, session.AllowPartial);

        await Task.Run(() => target.RecropArtwork(current, choice.Id, output[current], framing, partial, expected));
        ForgetThumbnails();
        ShowCropSaved(current);
    }

    private void ShowCropSaved(Slot slot)
    {
        var (width, height) = slot.RenderSize;
        SetStatus(text.Format("saved", ("width", width), ("height", height)));
    }

    // The file on disk may have been swapped after the picker returned, so the import cap is re-checked here
    // rather than trusted from Crop.Load's check at import time.
    private static async Task<byte[]> ReadCroppedSource(string path)
    {
        var length = new FileInfo(path).Length;
        Crop.EnsureWithinImportLimit(length);
        return await File.ReadAllBytesAsync(path);
    }

    // A game-oriented icon may already be cut to its own kind's mask:
    // rendering another kind from it would carry that cut-out over, so no other kind is offered.
    internal static IReadOnlyList<CropKindGroup> BatchKinds(IReadOnlyList<CropKindGroup> others, bool maskedSource) =>
        maskedSource ? [] : others;

    // The character's kinds beyond the current one, for the crop dialog's cross-kind batch section.
    private IReadOnlyList<CropKindGroup> OtherKindsOf(Agent owner, IconKind current) =>
        [.. SlotsFor(owner)
            .GroupBy(item => item.Kind)
            .Where(group => group.Key != current)
            .Select(group => new CropKindGroup(group.Key, [.. group]))];
}
