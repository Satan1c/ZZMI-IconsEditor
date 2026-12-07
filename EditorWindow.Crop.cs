using SkiaSharp;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;
using static ZZMI.IconsEditor.Views.Ui;

namespace ZZMI.IconsEditor;

internal sealed partial class EditorWindow
{
    // Host actions may run before the first open; a ModException keeps that failure inside the localization pipeline.
    private EditorData RequireEditorData() =>
        editorData ?? throw ModMessages.NotAMod();

    private async Task EditCrop(Slot current, Agent owner, string path, bool bundled)
    {
        var expected = ExpectedIcon;
        using var source = await Task.Run(() => Crop.Load(path, import: !bundled));
        using var mask = await Task.Run(() => IconMask.Load(current.Kind));

        var initial = bundled ? Framing.FromCrop(source, current) : Framing.Centered;
        var session = NewCropSession(source, mask, current, initial);
        session.CanApplyToAll = SlotsFor(owner, current.Kind).Skip(1).Any();
        var otherKinds = OtherKindsOf(owner, current.Kind);

        if (await ShowCrop(session, Path.GetFileName(path), current, otherKinds, L("cropAndFocus")))
            await SaveCrop(session, path, current, owner, expected, keepSource: !bundled);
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
        using var mask = await Task.Run(() => IconMask.Load(current.Kind));

        var session = NewCropSession(source, mask, current, crop.ToFraming());
        session.Partial.IsChecked = crop.Partial;
        session.ApplyToAll.IsVisible = false;

        if (await ShowCrop(session, IconLabel(choice), current, [], L("editCrop")))
            await SaveRecrop(session, current, choice, expected);
    });

    private CropSession NewCropSession(SKBitmap source, SKBitmap? mask, Slot current, Framing initial) =>
        new(source, mask, current, initial, Caption(""), key => L(key), ex => SetStatus(Describe(ex), error: true));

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

    private async Task SaveCrop(CropSession session, string path, Slot current, Agent owner, string? expected, bool keepSource)
    {
        var target = RequireWorkspace();
        var targets = session.ApplyToAll.IsChecked == true ? SlotsFor(owner, current.Kind).ToArray() : [current];
        var output = await session.RenderAsync(targets);

        // Checked other kinds join the same batch, rendered through their own masks at their dimensions.
        foreach (var group in session.Previews?.CheckedGroups() ?? [])
        {
            using var mask = await Task.Run(() => IconMask.Load(group.Kind));
            foreach (var slot in group.Slots)
                output[slot] = await session.RenderKindAsync(slot, mask);
        }

        var name = ImportedArtworkName(path);

        var upload = keepSource
            ? new CropUpload(await ReadCroppedSource(path), session.Framing, session.AllowPartial)
            : null;

        await Task.Run(() =>
        {
            if (output.Count == 1)
                target.SaveArtwork(current, output[current], expected, n => text.Format("customArtworkName", ("number", n)), asNew: true, upload);
            else
                target.SaveArtworkBatch(output, name, upload);
        });
        ForgetThumbnails();
        SetStatus(text.Format("saved", ("width", current.Width), ("height", current.Height)));
    }

    private async Task SaveRecrop(CropSession session, Slot current, IconChoice choice, string? expected)
    {
        var target = RequireWorkspace();
        var output = await session.RenderAsync([current]);
        var (framing, partial) = (session.Framing, session.AllowPartial);

        await Task.Run(() => target.RecropArtwork(current, choice.Id, output[current], framing, partial, expected));
        ForgetThumbnails();
        SetStatus(text.Format("saved", ("width", current.Width), ("height", current.Height)));
    }

    // The file on disk may have been swapped after the picker returned, so the import cap is re-checked here
    // rather than trusted from Crop.Load's check at import time.
    private static async Task<byte[]> ReadCroppedSource(string path)
    {
        var length = new FileInfo(path).Length;
        Crop.EnsureWithinImportLimit(length);
        return await File.ReadAllBytesAsync(path);
    }

    // The character's kinds beyond the current one, for the crop dialog's cross-kind batch section.
    private IReadOnlyList<CropKindGroup> OtherKindsOf(Agent owner, IconKind current) =>
        [.. SlotsFor(owner)
            .GroupBy(item => item.Kind)
            .Where(group => group.Key != current)
            .Select(group => new CropKindGroup(group.Key, [.. group]))];
}
