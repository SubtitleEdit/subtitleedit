using Nikse.SubtitleEdit.Core.Common;
using System;
#if NET8_0_OR_GREATER
using System.Buffers;
#endif
using System.Collections.Generic;
using System.Text;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class Json : SubtitleFormat
    {
        public override string Extension => ".json";

        public override string Name => "JSON";


#if NET8_0_OR_GREATER
        /// <summary>
        /// Every character <see cref="EncodeJsonText"/> rewrites: the backslash and the quote,
        /// plus the whole control range - which covers the line feed, tab, backspace, form feed
        /// and the \u-escaped rest. Anything else is copied through verbatim, so a text with
        /// none of these needs no rewriting at all.
        /// </summary>
        private static readonly SearchValues<char> EscapeChars = SearchValues.Create("\\\"" + ControlChars);

        // const, so it is a compile-time value and cannot be read before its initializer runs.
        private const string ControlChars = "\u0000\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u0008\u0009\u000A\u000B\u000C\u000D\u000E\u000F\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F";
#endif

        public static string EncodeJsonText(string text, string newLineCharacter = "<br />")
        {
            // Normalize every line-break variant up front so a stray \n or \r (e.g. from a
            // non-platform line ending) becomes the placeholder instead of being emitted as a
            // raw control character, which would otherwise make the JSON body invalid.
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');

#if NET8_0_OR_GREATER
            // A line with nothing to escape - no quote, no backslash, no control character and
            // no line break - is returned as is. That is the common case for a single-line
            // subtitle, and it replaces the whole per-character walk plus its builder with one
            // vectorized scan and no allocation.
            if (!text.AsSpan().ContainsAny(EscapeChars))
            {
                return text;
            }
#endif

            var sb = new StringBuilder(text.Length);
            foreach (var c in text)
            {
                switch (c)
                {
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\n':
                        sb.Append(newLineCharacter);
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    default:
                        if (c < ' ')
                        {
                            // Any other control character (U+0000–U+001F) must be \u-escaped to be valid JSON.
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }

            return sb.ToString();
        }

        public static string DecodeJsonText(string text)
        {
            text = text.Replace("<br />", Environment.NewLine);
            text = text.Replace("<br>", Environment.NewLine);
            text = text.Replace("<br/>", Environment.NewLine);
            // Mask escaped backslashes, so "\\\\n" stays a backslash and an "n" instead of a line break.
            text = text.Replace("\\\\", "\u0001");
            text = text.Replace("\\r\\n", Environment.NewLine);
            text = text.Replace("\\n", Environment.NewLine);
            text = text.Replace("\u0001", "\\\\");
            var sb = new StringBuilder(text.Length);
            var list = text.SplitToLines();
            for (var index = 0; index < list.Count; index++)
            {
                var line = list[index];
                DecodeJsonText(line, sb);
                if (index <  list.Count - 1)
                {
                    sb.AppendLine();
                }
            }

            return sb.ToString();
        }

        private static void DecodeJsonText(string text, StringBuilder sb)
        {
            text = string.Join(Environment.NewLine, text.SplitToLines());
            var keepNext = false;
            var hexLetters = "0123456789abcdefABCDEF"; // JSON \uXXXX escapes allow upper- or lower-case hex
            var i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '\\' && !keepNext)
                {
                    keepNext = true;
                    if (i + 5 < text.Length && text[i + 1] == 'u' &&
                        hexLetters.Contains(text[i + 2]) &&
                        hexLetters.Contains(text[i + 3]) &&
                        hexLetters.Contains(text[i + 4]) &&
                        hexLetters.Contains(text[i + 5]))
                    {
                        var unicodeString = text.Substring(i, 6);
                        var unescaped = System.Text.RegularExpressions.Regex.Unescape(unicodeString);
                        sb.Append(unescaped);
                        i += 5;
                        keepNext = false;
                    }
                    else if (i + 1 < text.Length)
                    {
                        var handled = true;
                        switch (text[i + 1])
                        {
                            case 't': sb.Append('\t'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            default: handled = false; break;
                        }

                        if (handled)
                        {
                            i++; // also consume the escaped letter
                            keepNext = false;
                        }
                    }
                }
                else
                {
                    sb.Append(c);
                    keepNext = false;
                }

                i++;
            }
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            var sb = new StringBuilder(@"[");
            var count = 0;
            foreach (var p in subtitle.Paragraphs)
            {
                if (count > 0)
                {
                    sb.Append(',');
                }

                sb.Append("{\"start\":");
                sb.Append(p.StartTime.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.Append(",\"end\":");
                sb.Append(p.EndTime.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.Append(",\"text\":\"");
                sb.Append(EncodeJsonText(p.Text));
                sb.Append("\"}");
                count++;
            }
            sb.Append(']');
            return sb.ToString().Trim();
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            _errorCount = 0;

            var sb = new StringBuilder();
            foreach (var s in lines)
            {
                sb.Append(s);
            }

            if (!sb.ToString().TrimStart().StartsWith("[{\"", StringComparison.Ordinal))
            {
                return;
            }

            foreach (string line in sb.ToString().Replace("},{", Environment.NewLine).SplitToLines())
            {
                string s = line.Trim() + "}";
                string start = ReadTag(s, "start");
                string end = ReadTag(s, "end");
                string text = ReadTag(s, "text");
                if (start != null && end != null && text != null && !IsTagArray(s, "text"))
                {
                    if (double.TryParse(start, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var startSeconds) &&
                        double.TryParse(end, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var endSeconds))
                    {
                        subtitle.Paragraphs.Add(new Paragraph(DecodeJsonText(text), startSeconds * TimeCode.BaseUnit, endSeconds * TimeCode.BaseUnit));
                    }
                    else
                    {
                        _errorCount++;
                    }
                }
                else
                {
                    _errorCount++;
                }
            }
            subtitle.Renumber();
        }

        /// <summary>
        /// Index of <paramref name="tag"/> wrapped in double or single quotes, double quotes
        /// first - the same answer as the string[] overload of IndexOfAny this replaces, but
        /// without building the two quoted needles and the array on every tag read.
        /// </summary>
        private static int IndexOfQuotedTag(string s, string tag)
        {
            var index = IndexOfQuoted(s, tag, '"');
            return index >= 0 ? index : IndexOfQuoted(s, tag, '\'');
        }

        private static int IndexOfQuoted(string s, string tag, char quote)
        {
            var from = 0;
            while (from < s.Length)
            {
                var index = s.IndexOf(tag, from, StringComparison.Ordinal);
                if (index < 0 || index + tag.Length >= s.Length)
                {
                    return -1;
                }

                if (index > 0 && s[index - 1] == quote && s[index + tag.Length] == quote)
                {
                    return index - 1;
                }

                from = index + 1;
            }

            return -1;
        }

        private static bool IsTagArray(string content, string tag)
        {
            var startIndex = IndexOfQuotedTag(content, tag);
            if (startIndex < 0)
            {
                return false;
            }

            return content.Substring(startIndex + 3 + tag.Length).Trim().TrimStart(':').TrimStart().StartsWith('[');
        }

        public static string ConvertJsonSpecialCharacters(string s)
        {
            if (s.Contains("\\u00"))
            {
                // Mask escaped backslashes, so "\\\\u0041" stays a backslash and "u0041".
                s = s.Replace("\\\\", "\u0001");
                for (int i = 33; i < 200; i++)
                {
                    var tag = "\\u" + i.ToString("x4");
                    if (s.Contains(tag))
                    {
                        s = s.Replace(tag, Convert.ToChar(i).ToString());
                    }
                }
                s = s.Replace("\u0001", "\\\\");
            }
            return s;
        }

        private static readonly char[] CommaAndEndCurlyBracket = { ',', '}' };

        public static string ReadTag(string s, string tag)
        {
            var startIndex = IndexOfQuotedTag(s, tag);
            if (startIndex < 0)
            {
                return null;
            }

            if (startIndex + 3 + tag.Length > s.Length)
            {
                return null;
            }

            var res = s.Substring(startIndex + 3 + tag.Length).Trim().TrimStart(':').TrimStart();
            if (res.StartsWith('"'))
            { // text
                res = ConvertJsonSpecialCharacters(res);
                // Mask escaped backslashes first, so the closing quote after one is not read as escaped.
                res = res.Replace("\\\\", "\u0001").Replace("\\\"", "@__1");
                int endIndex = res.IndexOf("\"}", StringComparison.Ordinal);
                if (endIndex == -1)
                {
                    endIndex = res.LastIndexOf('"');
                }
                int endAlternate = res.IndexOf("\",", StringComparison.Ordinal);
                if (endIndex < 0)
                {
                    endIndex = endAlternate;
                }
                else if (endAlternate > 0 && endAlternate < endIndex)
                {
                    endIndex = endAlternate;
                }

                if (endIndex < 0 && res.EndsWith('"'))
                {
                    endIndex = res.Length - 1;
                }

                if (endIndex <= 0)
                {
                    return null;
                }

                if (res.Length > 1)
                {
                    return res.Substring(1, endIndex - 1).Replace("@__1", "\\\"").Replace("\u0001", "\\\\");
                }

                return string.Empty;
            }
            else
            { // number
                var endIndex = res.IndexOfAny(CommaAndEndCurlyBracket);
                if (endIndex < 0)
                {
                    return null;
                }

                return res.Substring(0, endIndex);
            }
        }

        public static List<string> ReadArray(string s, string tag)
        {
            var list = new List<string>();

            var startIndex = IndexOfQuotedTag(s, tag);
            if (startIndex < 0)
            {
                return list;
            }

            startIndex += tag.Length + 2;
            string res = s.Substring(startIndex).TrimStart().TrimStart(':').TrimStart();
            int tagLevel = 1;
            int oldStart = 0;
            if (oldStart < res.Length && res[oldStart] == '[')
            {
                oldStart++;
            }
            int nextTag = oldStart;
            while (tagLevel >= 1 && nextTag >= 0 && nextTag + 1 < res.Length)
            {
                while (oldStart < res.Length && res[oldStart] == ' ')
                {
                    oldStart++;
                }

                if (oldStart < res.Length && res[oldStart] == '"')
                {
                    nextTag = res.IndexOf('"', oldStart + 1);

                    while (nextTag > 0 && nextTag + 1 < res.Length && res[nextTag - 1] == '\\')
                    {
                        nextTag = res.IndexOf('"', nextTag + 1);
                    }

                    if (nextTag > 0)
                    {
                        string newValue = res.Substring(oldStart, nextTag - oldStart);
                        list.Add(newValue.Remove(0, 1));
                        oldStart = nextTag + 1;
                        while (oldStart < res.Length && "\r\n\t ".Contains(res[oldStart]))
                        {
                            oldStart++;
                        }
                        if (oldStart < res.Length && res[oldStart] == ']')
                        {
                            oldStart++;
                        }
                        while (oldStart < res.Length && "\r\n\t ".Contains(res[oldStart]))
                        {
                            oldStart++;
                        }
                        if (oldStart < res.Length && res[oldStart] == ',')
                        {
                            oldStart++;
                        }
                        while (oldStart < res.Length && "\r\n\t ".Contains(res[oldStart]))
                        {
                            oldStart++;
                        }
                        if (oldStart < res.Length && res[oldStart] == '[')
                        {
                            oldStart++;
                        }
                        while (oldStart < res.Length && "\r\n\t ".Contains(res[oldStart]))
                        {
                            oldStart++;
                        }
                    }
                }
                else if (oldStart < res.Length && res[oldStart] != '[' && res[oldStart] != ']')
                {
                    nextTag = res.IndexOf(',', oldStart + 1);
                    if (nextTag > 0)
                    {
                        string newValue = res.Substring(oldStart, nextTag - oldStart);
                        if (newValue.EndsWith(']'))
                        {
                            newValue = newValue.TrimEnd(']');
                            tagLevel = -10; // return
                        }
                        list.Add(newValue.Trim());
                        oldStart = nextTag + 1;
                    }
                }
                else
                {
                    int nextBegin = res.IndexOf('[', nextTag);
                    int nextEnd = res.IndexOf(']', nextTag);
                    if (nextEnd < 0)
                    {
                        // No closing bracket left (damaged file): "nextEnd + 1" below restarted the
                        // scan at 0 with a deeper tagLevel every pass - an endless loop.
                        break;
                    }

                    if (nextBegin < nextEnd && nextBegin != -1)
                    {
                        nextTag = nextBegin + 1;
                        tagLevel++;
                    }
                    else
                    {
                        nextTag = nextEnd + 1;
                        tagLevel--;
                        if (tagLevel == 1)
                        {
                            string newValue = res.Substring(oldStart, nextTag - oldStart);
                            list.Add(newValue);
                            if (res[nextTag] == ']')
                            {
                                tagLevel--;
                            }

                            oldStart = nextTag + 1;
                        }
                    }
                }
            }
            return list;
        }

        internal static List<string> ReadArray(string text)
        {
            var list = new List<string>();
            text = text.Trim();
            if (text.StartsWith('[') && text.EndsWith(']'))
            {
                text = text.Trim('[', ']');
                text = text.Trim();

                text = text.Replace("<br />", Environment.NewLine);
                text = text.Replace("<br>", Environment.NewLine);
                text = text.Replace("<br/>", Environment.NewLine);
                text = text.Replace("\\n", Environment.NewLine);

                bool keepNext = false;
                var sb = new StringBuilder();
                foreach (var c in text)
                {
                    if (c == '\\' && !keepNext)
                    {
                        keepNext = true;
                    }
                    else if (!keepNext && c == ',')
                    {
                        list.Add(sb.ToString());
                        sb.Clear();
                    }
                    else
                    {
                        sb.Append(c);
                        keepNext = false;
                    }
                }
                if (sb.Length > 0)
                {
                    list.Add(sb.ToString());
                }
            }
            return list;
        }

        public static List<string> ReadObjectArray(string text)
        {
            var list = new List<string>();
            text = text.Trim();
            if (text.StartsWith('[') && text.EndsWith(']'))
            {
                text = text.Trim('[', ']').Trim();
                int onCount = 0;
                bool keepNext = false;
                bool inString = false;
                var sb = new StringBuilder();
                foreach (var c in text)
                {
                    if (keepNext)
                    {
                        sb.Append(c);
                        keepNext = false;
                    }
                    else if (c == '\\')
                    {
                        sb.Append(c);
                        keepNext = true;
                    }
                    else if (c == '"')
                    {
                        sb.Append(c);
                        inString = !inString;
                    }
                    else if (inString)
                    {
                        // Braces and commas inside a string are text, not structure.
                        sb.Append(c);
                    }
                    else if (c == '{')
                    {
                        sb.Append(c);
                        onCount++;
                    }
                    else if (c == '}')
                    {
                        sb.Append(c);
                        onCount--;
                    }
                    else if (c == ',' && onCount == 0)
                    {
                        list.Add(sb.ToString().Trim());
                        sb.Clear();
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                if (sb.Length > 0)
                {
                    list.Add(sb.ToString().Trim());
                }
            }
            return list;
        }
    }
}
