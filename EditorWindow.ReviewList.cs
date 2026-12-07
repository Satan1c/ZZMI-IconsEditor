using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ZZMI.IconsEditor.Import;
using static ZZMI.IconsEditor.Views.Ui;

namespace ZZMI.IconsEditor;

// The checkbox rows of the zip-import review dialog.
internal sealed partial class EditorWindow
{
    private sealed record ReviewChoice(ZipIconMatch Match, CheckBox Box);

    private IReadOnlyList<ReviewChoice> MakeReviewChoices(IReadOnlyList<ZipIconMatch> matches)
    {
        var shared = SharedDirectoryLength([.. matches.Select(match => match.ArchivePath)]);
        return [.. matches.Select(match =>
        {
            var box = new CheckBox
            {
                IsChecked = true,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = BuildReviewRow(SlotLabel(match.Slot), match.ArchivePath[shared..])
            };
            ToolTip.SetTip(box, match.ArchivePath);
            return new ReviewChoice(match, box);
        })];
    }

    // Archive paths of one pack mostly share a folder: dropping it leaves the part that tells rows apart.
    private static int SharedDirectoryLength(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return 0;

        var first = paths[0];
        var shared = DirectoryLength(first);
        foreach (var path in paths)
        {
            var limit = Math.Min(shared, DirectoryLength(path));
            shared = 0;
            for (var index = 0; index < limit && path[index] == first[index]; index++)
                if (path[index] is '/' or '\\')
                    shared = index + 1;
        }

        return shared;
    }

    private static int DirectoryLength(string path) => path.LastIndexOfAny(['/', '\\']) + 1;

    // The file name never shrinks, so only the folder part is trimmed when the dialog is narrow.
    private static StackPanel BuildReviewRow(string title, string path)
    {
        var split = DirectoryLength(path);
        var folder = new TextBlock { Classes = { "muted", "caption" }, Text = path[..split], TextTrimming = TextTrimming.CharacterEllipsis };
        var file = new TextBlock { Classes = { "muted", "caption" }, Text = path[split..] };

        // With no folder left the Auto file column would be pushed to the right edge by the star column.
        var detail = new Grid { ColumnDefinitions = new ColumnDefinitions(split == 0 ? "Auto" : "*,Auto") };
        if (split == 0)
            detail.Children.Add(file);
        else
        {
            Grid.SetColumn(file, 1);
            detail.Children.Add(folder);
            detail.Children.Add(file);
        }

        var row = new StackPanel();
        row.Children.Add(new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
        row.Children.Add(detail);
        return row;
    }

    private static Border MakeReviewList(IEnumerable<Control> rows, IEnumerable<string> issues)
    {
        var stack = new StackPanel { Spacing = 6, Margin = new(10, 6) };
        stack.Children.AddRange(rows);
        stack.Children.AddRange(issues.Select(issue => Caption(issue)));

        var scroll = new ScrollViewer { MaxHeight = ListDialogHeight, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = stack };
        return new Border { Classes = { "well" }, Child = scroll };
    }
}
