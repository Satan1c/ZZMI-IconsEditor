using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Import;
using ZZMI.IconsEditor.Localization;
using ZZMI.IconsEditor.Views;
using static ZZMI.IconsEditor.Views.Ui;

namespace ZZMI.IconsEditor;

// Workspace commands: reload, resets, language install and the zip import flow.
internal sealed partial class EditorWindow
{
    private const double DetailsDialogWidth = 660;
    private const double ListDialogHeight = 360;

    private Task<string?> Reload() => Run(ReloadWorkspace);

    private async Task ReloadWorkspace()
    {
        var agentId = agent?.Id;
        var key = slot?.Key;

        (workspace, switches, ddsFormat, showProfileAvatars, diagonalCarouselEnabled, hasProfileAvatars) =
            await OpenWorkspace(AppPaths.DataRoot);
        agent = workspace.Agents.FirstOrDefault(item => item.Id == agentId);
        slot = agent is null ? null
            : SlotsFor(agent).FirstOrDefault(item => item.Kind == kind && item.Key == key)
              ?? SlotsFor(agent).FirstOrDefault(item => item.Kind == kind)
              ?? SlotsFor(agent).FirstOrDefault();

        ShowWorkspaceStatus();
    }

    private Task<string?> Restore(IReadOnlyList<Slot> items, bool all) => Run(async () =>
    {
        var current = RequireWorkspace();
        var title = L(all ? "resetAllDefaults" : "resetCharacterDefaults");
        var prompt = all
            ? text.Format("confirmResetAll", ("count", items.Count))
            : text.Format("confirmResetCharacter", ("name", AgentName(agent ?? throw ModMessages.UnknownAgent())));
        if (!await Confirm(title, prompt))
            return;

        var result = await Task.Run(() => current.ResetArtwork(items));
        switches = await Task.Run(current.GetSwitches);

        SetStatus(result.Failures.Count == 0
            ? text.Format("allResetDone", ("count", result.Restored))
            : $"{text.Format("resetPartial", ("count", result.Restored), ("failed", result.Failures.Count))} " +
              string.Join(StatusSeparator, result.Failures.Select(failure => DescribeIssue(failure.Error))),
            error: result.Failures.Count != 0);
    });

    private Task InstallLanguage() => RunWithFile(L("installLanguage"), FileType("manifestFileType", "manifest.json"), async path =>
    {
        await Task.Run(() => text.Install(path));
        Build();

        var issues = text.LoadErrors;
        SetStatus(issues.Count == 0 ? L("languageInstalled") : JoinFailures(L("languageInstalled"), IssuesText(issues)),
            error: issues.Count != 0);
    });

    private Task<string?> RunWithFile(string title, FilePickerFileType type, Func<string, Task> operation) => Run(async () =>
    {
        var path = await PickFile(title, type);
        if (path is not null)
            await operation(path);
    });

    private FilePickerFileType FileType(string labelKey, params string[] patterns) =>
        new(L(labelKey)) { Patterns = patterns };

    private async Task<string?> PickFile(string title, FilePickerFileType type)
    {
        var result = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = [type] });
        return result.Count == 0 ? null : result[0].TryGetLocalPath();
    }

    private Task ImportZip() => RunWithFile(L("importZip"), FileType("zipFileType", "*.zip"), ImportZipFile);

    private async Task ImportZipFile(string path)
    {
        SetStatus(L("processing"));
        if (await Task.Run(() => ReleasePackImport.TryInstall(path, AppPaths.DataRoot, text, ReportRecovery)) is { } installed)
        {
            var reloaded = ModLayout.IsMod(AppPaths.DataRoot);
            if (reloaded)
                await ReloadWorkspace();

            // A workspace that was not reloaded keeps its old issues, which say nothing about this install.
            if (!reloaded || workspace?.MigrationIssues.Count is not > 0)
                SetStatus(text.Format("zipReleaseInstalled", ("count", installed)));

            return;
        }

        var current = RequireWorkspace();
        var plan = await Task.Run(() => ZipIconImport.Prepare(path, current.Slots, text));
        if (await ReviewZip(plan) is not { } chosen)
        {
            SetStatus("");
            return;
        }

        var matches = chosen.ToDictionary(match => match.Slot, match => match.Png);
        var name = ImportedArtworkName(path);
        await Task.Run(() => current.SaveArtworkBatch(matches, name));
        var deselected = plan.Matches.Count - matches.Count;
        SetStatus(deselected == 0
            ? text.Format("zipImported", ("count", matches.Count))
            : text.Format("zipImportedPartly", ("count", matches.Count), ("deselected", deselected)));
    }

    private string SlotLabel(Slot item)
    {
        var owner = RequireWorkspace().Agents.FirstOrDefault(candidate => candidate.Id == item.AgentId);
        var name = owner is null ? item.AgentId : AgentName(owner);
        return $"{name}{StatusSeparator}{SlotName(item)}";
    }

    private string DescribeIssue(IssueText issue) =>
        issue.MessageKey is { } key ? text.Format(key, issue.Values) : issue.Message;

    private Task ShowMigrationIssues() => Run(async () =>
    {
        var dialog = Dialog(L("migrationDetails"), DetailsDialogWidth);
        var lines = RequireWorkspace().MigrationIssues.Select(issue => $"{SlotLabel(issue.Slot)}: {DescribeIssue(issue.Reason)}").ToArray();
        dialog.Content = Panel(Vertical(new ListBox { ItemsSource = lines, MaxHeight = ListDialogHeight },
            CommandButton(L("confirm"), () => Close(dialog, null), primary: true)));
        await dialog.ShowDialog(this);
    });

    // Null when the user cancels; otherwise only the matches left checked.
    private async Task<IReadOnlyList<ZipIconMatch>?> ReviewZip(ZipIconPlan plan)
    {
        var dialog = Dialog(L("reviewZip"), DetailsDialogWidth);
        var content = Vertical(Caption(text.Format("zipSummary", ("count", plan.Matches.Count),
            ("unmatched", plan.Unmatched), ("disabled", plan.DisabledIniFiles))));
        if (plan.Matches.Count == 0)
            content.Children.Add(Caption(L("noMatchingIcons")));

        var choices = MakeReviewChoices(plan.Matches);
        var apply = CommandButton(L("applyImport"), () => Close(dialog, true), primary: true);
        var count = new TextBlock { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
        void Refresh()
        {
            var selected = choices.Count(choice => choice.Box.IsChecked == true);
            count.Text = text.Format("zipSelectedCount", ("selected", selected), ("total", choices.Count));
            apply.IsEnabled = selected != 0;
        }

        foreach (var choice in choices)
            choice.Box.IsCheckedChanged += (_, _) => Refresh();

        Task SelectAll(bool value)
        {
            foreach (var choice in choices)
                choice.Box.IsChecked = value;

            return Task.CompletedTask;
        }

        Refresh();
        content.Children.Add(Row(CommandButton(L("zipSelectAll"), () => SelectAll(true)),
            CommandButton(L("zipSelectNone"), () => SelectAll(false)), count));
        content.Children.Add(MakeReviewList(choices.Select(choice => choice.Box), plan.Issues.Select(DescribeIssue)));
        content.Children.Add(Row(apply, CommandButton(L("cancel"), () => Close(dialog, false))));
        dialog.Content = Panel(content);

        return await dialog.ShowDialog<bool>(this)
            ? [.. choices.Where(choice => choice.Box.IsChecked == true).Select(choice => choice.Match)]
            : null;
    }
}
