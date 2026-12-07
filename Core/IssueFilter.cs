using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

// The failures one bad slot or file can cause; anything else is a bug and must not be collected as an issue.
internal static class IssueFilter
{
    internal static bool IsExpected(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or ModException or JsonException;
}