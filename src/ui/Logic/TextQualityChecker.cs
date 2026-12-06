namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// Simple typo checks on subtitle text for "List errors" and the grid tint: doubled punctuation,
/// double spaces and asterisks (a placeholder left instead of a translation). Each Find method
/// returns the index of the first hit in <paramref name="text"/>, or -1. Pass text with the tags
/// already stripped, so formatting tags can't trigger a hit.
/// </summary>
public static class TextQualityChecker
{
    /// <summary>"??", "!!", ",,", ";;", "::" or exactly two dots (".." but not the "..." ellipsis).</summary>
    public static int FindDoublePunctuation(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return -1;
        }

        for (var i = 0; i < text.Length - 1; i++)
        {
            var c = text[i];
            if (c != text[i + 1])
            {
                continue;
            }

            if (c is '?' or '!' or ',' or ';' or ':')
            {
                return i;
            }

            if (c == '.')
            {
                var dotsBefore = i > 0 && text[i - 1] == '.';
                var dotsAfter = i + 2 < text.Length && text[i + 2] == '.';
                if (!dotsBefore && !dotsAfter)
                {
                    return i;
                }

                // Skip the rest of the run of dots, so "...." is not reported as ".." either.
                while (i + 1 < text.Length && text[i + 1] == '.')
                {
                    i++;
                }
            }
        }

        return -1;
    }

    /// <summary>Two or more spaces in a row.</summary>
    public static int FindDoubleSpace(string? text)
        => string.IsNullOrEmpty(text) ? -1 : text.IndexOf("  ", System.StringComparison.Ordinal);

    /// <summary>An asterisk anywhere in the text.</summary>
    public static int FindAsterisk(string? text)
        => string.IsNullOrEmpty(text) ? -1 : text.IndexOf('*');

    /// <summary>
    /// A short quoted excerpt around a hit, e.g. "…are you?? I…", so the error list shows
    /// where the problem is. Line breaks are shown as spaces.
    /// </summary>
    public static string Excerpt(string text, int index, int length, int context = 8)
    {
        var start = System.Math.Max(0, index - context);
        var end = System.Math.Min(text.Length, index + length + context);
        var excerpt = text.Substring(start, end - start).Replace("\r\n", " ").Replace('\n', ' ');
        return "\"" + (start > 0 ? "…" : string.Empty) + excerpt + (end < text.Length ? "…" : string.Empty) + "\"";
    }
}
