using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Import;

// A shared shape keeps review-issue strings consistent: "hash · path [section]: message".
// The hash and section are optional per pipeline stage; the separator never is.
internal static class ImportIssueText
{
    private const string Separator = " · ";

    // An issue carries its key + values until the UI localizes it; a keyed exception keeps its key,
    // a message built here is already localized and travels with a null key.
    internal static IssueText From(Exception error, string path, string? hash = null, string? section = null)
    {
        var source = hash is null ? path : $"{hash}{Separator}{path}";
        var prefix = section is null ? $"{source}: " : $"{source} [{section}]: ";

        return error switch
        {
            // A ModException's Message is the raw English fallback; the key must survive for the UI to localize it.
            ModException keyed => new IssueText(keyed.MessageKey, prefix + keyed.Message, [.. keyed.Values]),
            _ => new IssueText(null, prefix + error.Message, [])
        };
    }

    internal static IssueText Localized(string message) => new(null, message, []);
}
