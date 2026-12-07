namespace ZZMI.IconsEditor.Core;

// A user-facing failure: Message is the English fallback, while the UI formats MessageKey in the selected language.
internal sealed class ModException : Exception
{
    internal ModException(string messageKey, string message, params (string Name, object Value)[] values)
        : base(message)
    {
        MessageKey = messageKey;
        Values = values;
    }

    internal ModException(string messageKey, string message, Exception innerException)
        : base(message, innerException)
    {
        MessageKey = messageKey;
        Values = [];
    }

    internal ModException(string messageKey, string message, Exception innerException,
        params (string Name, object Value)[] values)
        : base(message, innerException)
    {
        MessageKey = messageKey;
        Values = values;
    }

    internal string MessageKey { get; }

    internal IReadOnlyList<(string Name, object Value)> Values { get; }
}
