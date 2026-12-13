using System.Globalization;
using System.Text;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// Best-effort repair of slightly-malformed JSON emitted by external command-line tools so the
/// strict <see cref="System.Text.Json"/> parser can read it.
/// </summary>
public static class JsonRepair
{
    /// <summary>
    /// Escapes raw control characters (&lt; U+0020) that appear inside JSON string literals.
    /// Strict JSON requires these to be escaped (e.g. a literal newline must be <c>\n</c>); some
    /// tools — e.g. qwen3-asr-cli — write the raw character, which makes
    /// <c>System.Text.Json</c> throw "'0x0A' is invalid within a JSON string". Characters outside
    /// string literals (structural whitespace) are left untouched, so valid JSON is returned
    /// unchanged.
    /// </summary>
    public static string EscapeControlCharsInStrings(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return json;
        }

        StringBuilder? sb = null;
        var start = 0;
        var inString = false;
        for (var i = 0; i < json.Length; i++)
        {
            var c = json[i];
            if (c == '"')
            {
                inString = !inString;
            }
            else if (inString && c == '\\')
            {
                i++; // Preserve the escape sequence verbatim.
            }
            else if (inString && c < 0x20)
            {
                // Copy unchanged runs only when a repair is actually needed.
                sb ??= new StringBuilder(json.Length + 16);
                sb.Append(json, start, i - start);
                sb.Append(c switch
                {
                    '\n' => "\\n",
                    '\r' => "\\r",
                    '\t' => "\\t",
                    '\b' => "\\b",
                    '\f' => "\\f",
                    _ => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture),
                });
                start = i + 1;
            }
        }

        return sb == null ? json : sb.Append(json, start, json.Length - start).ToString();
    }

    /// <summary>
    /// Replaces comma decimal separators in numbers outside string literals with dots, e.g.
    /// <c>"start": 1,840</c> becomes <c>"start": 1.840</c>. qwen3-asr-cli up to v0.1.7 formatted
    /// timestamps with the process locale, so on Windows with a comma-decimal regional format
    /// (French, German, ...) the JSON was invalid. Only a comma directly between two digits is
    /// rewritten — a structural comma in well-formed output is always followed by whitespace or
    /// a quote. NOTE: this makes the repair unsafe for JSON with arrays of bare numbers
    /// (<c>[1,2]</c>); the qwen3 output has none.
    /// </summary>
    public static string FixCommaDecimalSeparators(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return json;
        }

        char[]? chars = null;
        // Most transcripts already use decimal points. Track string boundaries
        // only as far as the next comma that could be a decimal separator.
        var position = 0;
        var inString = false;
        for (var i = json.IndexOf(','); i >= 0; i = json.IndexOf(',', i + 1))
        {
            if (i == 0 || i + 1 == json.Length ||
                !char.IsAsciiDigit(json[i - 1]) || !char.IsAsciiDigit(json[i + 1]))
            {
                continue;
            }

            while (position < i)
            {
                var c = json[position++];
                if (c == '"')
                {
                    inString = !inString;
                }
                else if (inString && c == '\\')
                {
                    position++;
                }
            }

            if (!inString)
            {
                chars ??= json.ToCharArray();
                chars[i] = '.';
            }
        }

        return chars == null ? json : new string(chars);
    }
}
