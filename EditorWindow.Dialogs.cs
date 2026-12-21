using Avalonia.Controls;
using Avalonia.Threading;
using ZZMI.IconsEditor.Core;
using static ZZMI.IconsEditor.Views.Ui;

namespace ZZMI.IconsEditor;

// The shared dialog chrome and the confirm and name prompts.
internal sealed partial class EditorWindow
{
    private const double ConfirmDialogWidth = 455;
    private const double NameDialogWidth = 420;

    private Window Dialog(string title, double width) => new()
    {
        Title = title,
        Width = width,
        SizeToContent = SizeToContent.Height,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        CanResize = false,
        Classes = { "dialog" }
    };

    internal static Task Close(Window dialog, object? result)
    {
        dialog.Close(result);
        return Task.CompletedTask;
    }

    private Task<bool> Confirm(string title, string prompt)
    {
        var dialog = Dialog(title, ConfirmDialogWidth);
        dialog.Content = Panel(Vertical(Caption(prompt), Row(
            CommandButton(L("confirm"), () => Close(dialog, true), primary: true),
            CommandButton(L("cancel"), () => Close(dialog, false)))));
        return dialog.ShowDialog<bool>(this);
    }

    // Recovery runs on a worker thread, so the notice is queued to the UI thread.
    private void ReportRecovery(IssueText issue) =>
        Dispatcher.UIThread.Post(async () => await ShowNotice(DescribeIssue(issue)));

    private Task ShowNotice(string message)
    {
        var dialog = Dialog(L("windowTitle"), ConfirmDialogWidth);
        dialog.Content = Panel(Vertical(Caption(message), Row(
            CommandButton(L("confirm"), () => Close(dialog, null), primary: true))));
        return dialog.ShowDialog(this);
    }

    private Task<string?> AskName(string title, string initial)
    {
        var dialog = Dialog(title, NameDialogWidth);
        var input = new TextBox { Text = initial, MaxLength = ModWorkspace.MaxNameLength };
        var save = CommandButton(L("confirm"), () => Close(dialog, input.Text?.Trim()), primary: true);
        save.IsDefault = true;
        save.IsEnabled = !string.IsNullOrWhiteSpace(initial);
        input.TextChanged += (_, _) => save.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
        dialog.Opened += (_, _) => input.Focus();
        dialog.Content = Panel(Vertical(input, Row(save, CommandButton(L("cancel"), () => Close(dialog, null)))));
        return dialog.ShowDialog<string?>(this);
    }

    private string ImportedArtworkName(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path).Trim();
        if (string.IsNullOrWhiteSpace(stem))
            return L("editedArtwork");

        var end = Math.Min(ModWorkspace.MaxNameLength, stem.Length);
        if (char.IsHighSurrogate(stem[end - 1]))
            end--;

        return stem[..end].TrimEnd();
    }
}
