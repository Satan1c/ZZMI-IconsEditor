using SkiaSharp;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Views;
using static ZZMI.IconsEditor.Views.Ui;

namespace ZZMI.IconsEditor;

internal sealed partial class EditorWindow
{
    private async Task EditCrop(Slot current, Agent owner, string path, bool bundled)
    {
        var expected = ExpectedIcon;
        using var source = await Task.Run(() => Crop.Load(path, import: !bundled));
        using var mask = await Task.Run(SelectionMask.Load);

        var initial = bundled ? Framing.FromCrop(source, current) : Framing.Centered;
        var session = NewCropSession(source, mask, current, initial);
        session.CanApplyToAll = SlotsFor(owner).Skip(1).Any();

        if (await ShowCrop(session, Path.GetFileName(path), current, L("cropAndFocus")))
            await SaveCrop(session, path, current, owner, expected, keepSource: !bundled);
    }

    // Reopens the stored original of the active custom icon with the framing it was saved with.
    public Task RecropIcon(Slot current) => Run(async () =>
    {
        var choice = editorData!.Active;
        var crop = choice.Crop!;
        var expected = ExpectedIcon;
        using var source = await Task.Run(() => Crop.Load(choice.SourcePath!));
        using var mask = await Task.Run(SelectionMask.Load);

        var session = NewCropSession(source, mask, current, crop.ToFraming());
        session.Partial.IsChecked = crop.Partial;
        session.ApplyToAll.IsVisible = false;

        if (await ShowCrop(session, IconLabel(choice), current, L("editCrop")))
            await SaveRecrop(session, current, choice, expected);
    });

    private CropSession NewCropSession(SKBitmap source, SKBitmap mask, Slot current, Framing initial) =>
        new(source, mask, current, initial, Caption(""), key => L(key), ex => SetStatus(Describe(ex), error: true));

    private async Task<bool> ShowCrop(CropSession session, string caption, Slot current, string title)
    {
        var dialog = Dialog(title, CropDialog.Width);
        CropDialog.Fill(dialog, session, caption, current, L);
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
        var target = workspace!;
        var targets = session.ApplyToAll.IsChecked == true ? SlotsFor(owner).ToArray() : [current];
        var output = await session.RenderAsync(targets);
        var name = ImportedArtworkName(path);
        var upload = keepSource ? new CropUpload(await File.ReadAllBytesAsync(path), session.Framing, session.AllowPartial) : null;

        await Task.Run(() =>
        {
            if (targets.Length == 1)
                target.SaveArtwork(current, output[current], expected, n => text.Format("customArtworkName", ("number", n)), asNew: true, upload);
            else
                target.SaveArtworkBatch(output, name, upload);
        });
        ForgetThumbnails();
        SetStatus(text.Format("saved", ("width", current.Width), ("height", current.Height)));
    }

    private async Task SaveRecrop(CropSession session, Slot current, IconChoice choice, string? expected)
    {
        var target = workspace!;
        var output = await session.RenderAsync([current]);
        var (framing, partial) = (session.Framing, session.AllowPartial);

        await Task.Run(() => target.RecropArtwork(current, choice.Id, output[current], framing, partial, expected));
        ForgetThumbnails();
        SetStatus(text.Format("saved", ("width", current.Width), ("height", current.Height)));
    }
}
