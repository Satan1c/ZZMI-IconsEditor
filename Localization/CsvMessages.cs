using System.Text;

namespace ZZMI.IconsEditor.Localization;

internal static class CsvMessages
{
    // The localizer is null only for the embedded English pack, whose errors would be build defects.
    internal static Dictionary<string, string> Read(string text, Localizer? localizer = null)
    {
        try
        {
            return Parse(text);
        }
        catch (CsvFormatException exception)
        {
            var values = exception.Detail is null ? Array.Empty<(string, object)>() : [("key", exception.Detail)];
            throw new InvalidDataException(localizer?.Format(exception.Key, values) ?? exception.Key);
        }
    }

    private static Dictionary<string, string> Parse(string text)
    {
        using var rows = ReadRows(text.TrimStart('\uFEFF')).GetEnumerator();
        if (!rows.MoveNext() || rows.Current is not ["key", "text"])
            throw new CsvFormatException("csvHeader");

        var messages = new Dictionary<string, string>(StringComparer.Ordinal);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        while (rows.MoveNext())
        {
            if (rows.Current is not [var key, var value] || string.IsNullOrWhiteSpace(key))
                throw new CsvFormatException("csvRow");

            if (!keys.Add(key))
                throw new CsvFormatException("csvDuplicate", key);

            if (!string.IsNullOrWhiteSpace(value))
                messages.Add(key, value);
        }

        return messages;
    }

    private static IEnumerable<List<string>> ReadRows(string text)
    {
        var position = 0;
        while (position < text.Length)
        {
            var row = new List<string> { ReadField(text, ref position) };
            while (position < text.Length && text[position] == ',')
            {
                position++;
                row.Add(ReadField(text, ref position));
            }

            if (position < text.Length && text[position] == '\r')
                position++;

            if (position < text.Length && text[position] == '\n')
                position++;

            if (row is not [""])
                yield return row;
        }
    }

    private static string ReadField(string text, ref int position)
    {
        if (position < text.Length && text[position] == '"')
            return ReadQuoted(text, ref position);

        var start = position;
        while (position < text.Length && !IsSeparator(text[position]))
        {
            if (text[position] == '"')
                throw new CsvFormatException("csvQuote");

            position++;
        }

        return text[start..position];
    }

    private static string ReadQuoted(string text, ref int position)
    {
        position++;
        var field = new StringBuilder();
        while (position < text.Length)
        {
            var character = text[position++];
            if (character != '"')
            {
                field.Append(character);
                continue;
            }

            if (position == text.Length || IsSeparator(text[position]))
                return field.ToString();

            if (text[position++] != '"')
                break;

            field.Append('"');
        }

        throw new CsvFormatException("csvQuoted");
    }

    private static bool IsSeparator(char value) => value is ',' or '\r' or '\n';

    private sealed class CsvFormatException(string key, string? detail = null) : Exception
    {
        internal string Key => key;
        internal string? Detail => detail;
    }
}
