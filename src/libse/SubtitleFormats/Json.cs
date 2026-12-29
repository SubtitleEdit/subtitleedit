using Nikse.SubtitleEdit.Core.Common;
using System;
#if NET8_0_OR_GREATER
using System.Buffers;
#endif
using System.Collections.Generic;
using System.Globalization;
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
                            case 'n': sb.AppendLine(); break;
                            case 'r':
                                if (i + 3 < text.Length && text[i + 2] == '\\' && text[i + 3] == 'n')
                                {
                                    sb.AppendLine();
                                    i += 2;
                                }
                                else
                                {
                                    sb.Append('\r');
                                }
                                break;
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

            var json = ConcatLinesTrimmed(lines);
            if (!json.StartsWith("[{\"", StringComparison.Ordinal))
            {
                return;
            }

            foreach (var s in ReadObjectArray(json))
            {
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
                for (int i = 33; i < 200; i++)
                {
                    var tag = "\\u" + i.ToString("x4");
                    if (s.Contains(tag))
                    {
                        s = s.Replace(tag, Convert.ToChar(i).ToString());
                    }
                }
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
            {
                // Find the closing quote before decoding. A Unicode escape can itself
                // represent a backslash or quote, and must not affect the string boundary.
                var end = FindClosingQuote(res, 0);
                return end < 0 ? null : res.Substring(1, end - 1);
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

        // These formats can have a bare cue list or a named array in a wrapper.
        // Match property names only, and keep literal brackets in quoted values.
        internal static IEnumerable<(string Start, string End, string Text)> ReadCues(string json, string startTag, string endTag, string textTag)
        {
            var parents = new Stack<CueFields>();
            var cues = new List<(string Start, string End, string Text)>();
            var arrayDepth = 0;
            var wordDepth = -1;
            var translationDepth = -1;
            var sawTimedWord = false;
            var hasOuterCaptions = false;
            for (var i = 0; i < json.Length; i++)
            {
                if (json[i] == '[')
                {
                    arrayDepth++;
                }
                else if (json[i] == ']')
                {
                    if (arrayDepth == wordDepth)
                    {
                        wordDepth = -1;
                    }

                    if (arrayDepth == translationDepth)
                    {
                        translationDepth = -1;
                    }

                    arrayDepth--;
                }
                else if (json[i] == '{')
                {
                    parents.Push(new CueFields { FirstChild = cues.Count, ArrayDepth = arrayDepth });
                }
                else if (json[i] == '}' && parents.Count > 0)
                {
                    var cue = parents.Pop();
                    if (wordDepth < 0 && ((cue.HasMilliseconds && cue.HasLine) ||
                                          (cue.HasStartTime && cue.HasEndTime && cue.Text != null)))
                    {
                        hasOuterCaptions = true;
                    }

                    // Only a list of usable captions takes precedence over a wrapper's summary.
                    if (cue.HasCueList)
                    {
                        if (parents.Count > 0)
                        {
                            parents.Peek().HasCueList = true;
                        }

                        continue;
                    }

                    if (cue.Text == null || !IsTimestamp(cue.Start) || (endTag != null && !IsTimestamp(cue.End)))
                    {
                        continue;
                    }

                    if (wordDepth >= 0)
                    {
                        // A different format may use our time keys for its words only.
                        sawTimedWord = true;
                        continue;
                    }

                    // A nested object such as a translation belongs to the enclosing caption.
                    if (cues.Count > cue.FirstChild)
                    {
                        cues.RemoveRange(cue.FirstChild, cues.Count - cue.FirstChild);
                    }

                    // A timed translation array belongs to its caption, just like a single
                    // translation object. Keep its entries only if the parent isn't a cue.
                    if (translationDepth < 0 && parents.Count > 0 && arrayDepth > parents.Peek().ArrayDepth)
                    {
                        parents.Peek().HasCueList = true;
                    }

                    cues.Add((cue.Start, cue.End, cue.Text));
                }
                else if (json[i] == '\'')
                {
                    // ReadTag also accepts non-standard single-quoted property names.
                    return ReadLegacyFields(json, startTag, endTag, textTag);
                }
                else if (json[i] == '"')
                {
                    var close = FindClosingQuote(json, i);
                    if (close < 0)
                    {
                        return ReadLegacyFields(json, startTag, endTag, textTag);
                    }

                    var next = SkipWhiteSpace(json, close + 1);
                    if (next < json.Length && json[next] == ':' && parents.Count > 0)
                    {
                        var key = json.Substring(i + 1, close - i - 1);
                        var cue = parents.Peek();
                        var value = SkipWhiteSpace(json, next + 1);
                        // A Type 10 or 11 caption can contain Type 8 word timings.
                        // Those words must not win detection before the actual captions.
                        if (startTag == "start_time" && wordDepth < 0)
                        {
                            cue.HasMilliseconds |= key == "milliseconds";
                            cue.HasLine |= key == "line";
                            cue.HasStartTime |= key == "startTime";
                            cue.HasEndTime |= key == "endTime";
                        }

                        if (key == startTag)
                        {
                            cue.Start = ReadScalar(json, value);
                        }
                        else if (key == endTag)
                        {
                            cue.End = ReadScalar(json, value);
                        }
                        else if (key == textTag)
                        {
                            cue.Text = ReadScalar(json, value);
                        }
                        else if (key == "subtitle_content" && startTag == "start_time")
                        {
                            // Types 8 and 8b share time keys with Type 24. Keep the
                            // existing detection order for those ambiguous files.
                            return ReadLegacyFields(json, startTag, endTag, textTag);
                        }
                        else if (translationDepth < 0 && (key == "translation" || key == "translations") && value < json.Length && json[value] == '[')
                        {
                            translationDepth = arrayDepth + 1;
                        }
                        else if (wordDepth < 0 && (key == "words" || key == "tokens") && value < json.Length && json[value] == '[')
                        {
                            wordDepth = arrayDepth + 1;
                        }
                    }
                    else if (next < json.Length && json[next] != ',' && json[next] != '}' && json[next] != ']')
                    {
                        // An unterminated string can run into the next cue's opening quote.
                        return ReadLegacyFields(json, startTag, endTag, textTag);
                    }

                    i = close;
                }
            }

            // Use the original detection rules for files that only matched timed words.
            if (parents.Count > 0 || arrayDepth != 0 || (cues.Count == 0 && sawTimedWord && !hasOuterCaptions))
            {
                return ReadLegacyFields(json, startTag, endTag, textTag);
            }

            return cues;
        }

        private static bool IsTimestamp(string value)
        {
            return double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var time) &&
                   !double.IsNaN(time) && !double.IsInfinity(time);
        }

        private sealed class CueFields
        {
            public int FirstChild;
            public int ArrayDepth;
            public bool HasCueList;
            public string Start;
            public string End;
            public string Text;
            public bool HasMilliseconds;
            public bool HasLine;
            public bool HasStartTime;
            public bool HasEndTime;
        }

        private static string ReadScalar(string json, int start)
        {
            if (start >= json.Length)
            {
                return null;
            }

            if (json[start] == '"')
            {
                var end = FindClosingQuote(json, start);
                return end < 0 ? null : json.Substring(start + 1, end - start - 1);
            }

            // Numeric lines are supported, but null, arrays and objects are not text.
            if (json[start] != '-' && (json[start] < '0' || json[start] > '9'))
            {
                return null;
            }

            var stop = json.IndexOfAny(CommaAndEndCurlyBracket, start);
            return stop <= start ? null : json.Substring(start, stop - start).TrimEnd();
        }

        // Keep the old recovery for incomplete strings and truncated files.
        private static IEnumerable<(string Start, string End, string Text)> ReadLegacyFields(string json, string startTag, string endTag, string textTag)
        {
            foreach (var field in json.Split('{', '}', '[', ']'))
            {
                var s = field.Trim();
                if (s.Length <= 10)
                {
                    continue;
                }

                if (startTag == "start_time")
                {
                    s += "}";
                }

                yield return (ReadTag(s, startTag), endTag == null ? null : ReadTag(s, endTag), ReadTag(s, textTag));
            }
        }

        private static int SkipWhiteSpace(string s, int index)
        {
            while (index < s.Length && char.IsWhiteSpace(s[index]))
            {
                index++;
            }

            return index;
        }

        private static int FindClosingQuote(string text, int openingQuote)
        {
            for (var i = openingQuote + 1; i < text.Length; i++)
            {
                if (text[i] == '\\')
                {
                    i++; // Skip the escaped character, including a second backslash.
                }
                else if (text[i] == '"')
                {
                    return i;
                }
            }

            return -1;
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
