namespace ZZMI.IconsEditor.Core;

// A user-facing failure: Message is the English fallback, while the UI formats MessageKey in the selected language.
internal sealed class ModException(string messageKey, string message, params (string Name, object Value)[] values)
    : Exception(message)
{
    internal string MessageKey { get; } = messageKey;

    internal IReadOnlyList<(string Name, object Value)> Values { get; } = values;
}
