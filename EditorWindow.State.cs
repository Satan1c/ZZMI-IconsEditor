using Avalonia.Controls;
using Avalonia.Input;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor;

// The command funnel, busy guard, refreshes and the status bar.
internal sealed partial class EditorWindow
{
    private Task SetProfileAvatars(bool enabled) => Run(async () =>
    {
        var current = RequireWorkspace();
        await Task.Run(() => current.SetShowProfileAvatars(enabled));
        showProfileAvatars = enabled;
    });

    private Task SetDiagonalCarousel(bool enabled) => Run(async () =>
    {
        var current = RequireWorkspace();
        await Task.Run(() => current.SetDiagonalCarousel(enabled));
        diagonalCarouselEnabled = enabled;
    });

    private Task<(ModWorkspace Workspace, ModSwitches Switches, DdsFormat Format,
        bool ShowProfileAvatars, bool DiagonalCarousel, bool HasProfileAvatars)>
        OpenWorkspace(string root) => Task.Run(() =>
        {
            var opened = ModWorkspace.Open(root, notice: ReportRecovery);
            return (opened, opened.GetSwitches(), opened.GetDdsFormat(),
                opened.GetShowProfileAvatars(), opened.GetDiagonalCarousel(), opened.HasProfileAvatars());
        });

    private async Task ApplySwitches(Func<ModSwitches> change)
    {
        var before = RequireWorkspace().MigrationIssues;
        switches = await Task.Run(change);
        if (!RequireWorkspace().MigrationIssues.SequenceEqual(before))
            ShowWorkspaceStatus();
    }

    private void ShowWorkspaceStatus()
    {
        var issues = RequireWorkspace().MigrationIssues;

        if (issues.Count == 0)
            SetStatus("");
        else
            SetStatus(text.Format("migrationIssues", ("count", issues.Count)), error: true);
    }

    // Returns the failure text (null on success) so callers can keep it visible next to later notices.
    private async Task<string?> Run(Func<Task> operation)
    {
        if (busy)
            return null;

        SetBusy(true);
        string? failure = null;
        try
        {
            await operation();
        }
        catch (Exception ex)
        {
            failure = Describe(ex);
            SetStatus(failure, error: true);
        }
        finally
        {
            await Refresh(failure);
            SetBusy(false);
        }

        return failure;
    }

    private async Task Refresh(string? previousFailure)
    {
        try
        {
            await RefreshScreen();
        }
        catch (Exception ex)
        {
            SetStatus(JoinFailures(previousFailure, Describe(ex)), error: true);
        }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        Cursor = value ? new Cursor(StandardCursorType.Wait) : null;
        if (Content is Control layout)
            layout.IsEnabled = !value;
    }

    private string Describe(Exception ex) => ex switch
    {
        DataFolderNotWritableException unwritable =>
            text.Format("dataFolderNotWritable", ("folder", unwritable.Folder), ("message", ex.InnerException!.Message)),
        ModException known => text.Format("operationFailed", ("message", text.Localize(known))),
        _ => text.Format("operationFailed", ("message", ex.Message))
    };

    private static string JoinFailures(string? previous, string detail) =>
        previous is null ? detail : previous + StatusSeparator + detail;

    private string IssuesText(IReadOnlyList<string> issues) => text.Format("issuesFound",
        ("count", issues.Count), ("details", string.Join(StatusSeparator, issues)));

    private void ReportStartupIssues(string? failure)
    {
        var issues = new List<string>(text.LoadErrors);
        if (theme.LoadError is { } themeFailure)
            issues.Add(text.Format(themeFailure.Key,
                ("message", themeFailure.Cause is { } cause ? text.Localize(cause) : themeFailure.Detail)));

        if (issues.Count != 0)
            SetStatus(JoinFailures(failure, IssuesText(issues)), error: true);
    }

    private void SetStatus(string value, bool error = false)
    {
        message = value;
        statusIsError = error;
        status.Text = value;
        status.IsVisible = value.Length > 0;
        status.Classes.Set("error", error);
        ToolTip.SetTip(status, value);
    }
}
