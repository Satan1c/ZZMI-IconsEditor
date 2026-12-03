using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Localization;

internal static class LocalizerExtensions
{
    internal static string Localize(this Localizer text, ModException exception) =>
        text.Format(exception.MessageKey, [.. exception.Values]);

    internal static InvalidDataException Invalid(
        this Localizer text, string key, params (string Name, object Value)[] values) => new(text.Format(key, values));
}
