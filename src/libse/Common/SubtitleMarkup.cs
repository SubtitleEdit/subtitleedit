using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.Common
{
    [Flags]
    public enum MarkupFixes
    {
        None = 0,
        BalanceTags = 1,
        JoinSplitTags = 2,
        QuoteAttributes = 4,
        RemoveEmptyTags = 8,
        RemoveDuplicateTags = 16,
        FixNesting = 32,
        Default = BalanceTags | JoinSplitTags | QuoteAttributes,
    }

    public static class SubtitleMarkup
    {
        // Match complete subtitle tags only, skipping ASS overrides and quoted values.
        private static readonly Regex Tag = new Regex(
            @"\{[^{}]*\}|<(?:(?<end>/)(?<name>font|i|b|u|s)|(?<name>i|b|u|s)|(?<name>font)" +
            @"(?:\s+[\w-]+\s*=\s*(?:""[^""<>]*""|'[^'<>]*'|(?<bare>[^\s""'=<>/]+)))*)\s*>",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex LeadingAssOverrides = new Regex(@"^(?:\{\\[^{}]*\})+");
        private static readonly Regex WhiteSpace = new Regex(@"\s+");

        /// <summary>
        /// Preview changes without editing the subtitle. Accept a group together so a
        /// tag is never repaired on only one side of a cue boundary.
        /// </summary>
        public static IReadOnlyList<(int Index, string Text, int Group)> GetCorrections(Subtitle subtitle, MarkupFixes fixes = MarkupFixes.Default)
        {
            var count = subtitle.Paragraphs.Count;
            var text = new string[count];
            var boundaries = new List<(string Open, string Close)>[count + 1];
            var open = new Stack<(int Index, string Name, string Tag)>();
            // Bound the amount of repeated markup a malformed subtitle can generate.
            var remaining = 8 * 1024 * 1024;
            for (var i = 0; i < count; i++)
            {
                var original = subtitle.Paragraphs[i].Text;
                text[i] = original;
                if (string.IsNullOrEmpty(original) || !original.Contains('<'))
                {
                    continue;
                }

                text[i] = Tag.Replace(original, match =>
                {
                    var name = match.Groups["name"].Value;
                    if (name.Length == 0)
                    {
                        return match.Value;
                    }

                    var tag = NormalizeTag(match, fixes);
                    if (!fixes.HasFlag(MarkupFixes.BalanceTags))
                    {
                        return tag;
                    }

                    if (!match.Groups["end"].Success)
                    {
                        open.Push((i, name, tag));
                    }
                    else if (open.Count == 0 || !open.Peek().Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        open.Clear();
                    }
                    else
                    {
                        // Only extend a style after finding its matching end. Nested
                        // pairs are recorded innermost first at each boundary.
                        var start = open.Pop();
                        var size = (long)(i - start.Index) * (start.Tag.Length + tag.Length);
                        if (size <= remaining)
                        {
                            remaining -= (int)size;
                            for (var j = start.Index + 1; j <= i; j++)
                            {
                                (boundaries[j] ??= new List<(string, string)>()).Add((start.Tag, tag));
                            }
                        }
                    }

                    return tag;
                });
            }

            var corrections = new List<(int, string, int)>();
            var group = 0;
            for (var i = 0; i < count; i++)
            {
                if (boundaries[i] == null)
                {
                    group = i;
                }

                var corrected = Balance(text[i], boundaries[i], boundaries[i + 1]);
                if ((fixes & ~MarkupFixes.Default) != 0 && !string.IsNullOrEmpty(corrected))
                {
                    corrected = CleanPairs(corrected, fixes);
                }

                if (corrected != subtitle.Paragraphs[i].Text)
                {
                    corrections.Add((i, corrected, group));
                }
            }

            return corrections;
        }

        private static string Balance(string text, List<(string Open, string Close)> before, List<(string Open, string Close)> after)
        {
            if ((before == null && after == null) || string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            // Move a tag sitting at the very edge instead of creating an empty pair.
            var result = new StringBuilder();
            var start = 0;
            var end = text.Length;
            if (before != null)
            {
                // Exporters such as WebVTT read alignment from the start of the cue.
                start = LeadingAssOverrides.Match(text).Length;
                if (start == end)
                {
                    return text;
                }

                result.Append(text, 0, start);
                var first = 0;
                while (first < before.Count && text.AsSpan(start).StartsWith(before[first].Close.AsSpan(), StringComparison.Ordinal))
                {
                    start += before[first++].Close.Length;
                }

                for (var i = before.Count - 1; i >= first; i--)
                {
                    result.Append(before[i].Open);
                }
            }

            var skip = 0;
            while (after != null && skip < after.Count && text.AsSpan(start, end - start).EndsWith(after[skip].Open.AsSpan(), StringComparison.Ordinal))
            {
                end -= after[skip++].Open.Length;
            }

            result.Append(text, start, end - start);
            for (var i = skip; after != null && i < after.Count; i++)
            {
                result.Append(after[i].Close);
            }

            return result.ToString();
        }

        // A cue may change color part way through. Only treat one complete,
        // outer font span as a wrapper that can be shared with the next cue.
        public static string GetFontWrapper(string text)
        {
            const string closing = "</font>";
            if (string.IsNullOrEmpty(text) || !text.StartsWith("<font", StringComparison.OrdinalIgnoreCase) ||
                !text.EndsWith(closing, StringComparison.OrdinalIgnoreCase) ||
                text.IndexOf(closing, StringComparison.OrdinalIgnoreCase) != text.Length - closing.Length)
            {
                return string.Empty;
            }

            var first = Tag.Match(text);
            return first.Success && first.Index == 0 &&
                   text.IndexOf("<font", first.Length, StringComparison.OrdinalIgnoreCase) < 0
                ? first.Value
                : string.Empty;
        }

        public static string JoinFontSpans(string left, string right, string separator)
        {
            var opening = GetFontWrapper(left);
            if (opening.Length > 0 && opening == GetFontWrapper(right))
            {
                return left.Substring(0, left.Length - "</font>".Length) + separator + right.Substring(opening.Length);
            }

            return left + separator + right;
        }

        // Only edit pairs with known boundaries. Crossing tags can be reordered
        // safely when the two closing tags are adjacent (no text changes style).
        private static string CleanPairs(string text, MarkupFixes fixes)
        {
            var stack = new Stack<(Match Tag, int Offset)>();
            var result = new StringBuilder();
            var pos = 0;
            foreach (Match tag in Tag.Matches(text))
            {
                if (tag.Index < pos || !tag.Groups["name"].Success)
                {
                    continue;
                }

                result.Append(text, pos, tag.Index - pos);
                pos = tag.Index + tag.Length;
                if (!tag.Groups["end"].Success)
                {
                    stack.Push((tag, result.Length));
                    result.Append(tag.Value);
                    continue;
                }

                if (stack.Count == 0)
                {
                    result.Append(tag.Value);
                    continue;
                }

                var (start, offset) = stack.Pop();
                if (!SameName(start, tag))
                {
                    var next = tag.NextMatch();
                    if (fixes.HasFlag(MarkupFixes.FixNesting) && stack.Count > 0 &&
                        next.Success && next.Index == pos && next.Groups["end"].Success &&
                        SameName(start, next) && SameName(stack.Peek().Tag, tag))
                    {
                        stack.Pop();
                        result.Append(next.Value).Append(tag.Value);
                        pos += next.Length;
                        continue;
                    }

                    stack.Clear();
                }
                else if (fixes.HasFlag(MarkupFixes.RemoveEmptyTags) && result.Length == offset + start.Length)
                {
                    result.Length = offset;
                    continue;
                }
                else if (fixes.HasFlag(MarkupFixes.RemoveDuplicateTags) && stack.Count > 0 &&
                         stack.Peek().Tag.Value == start.Value)
                {
                    result.Remove(offset, start.Length);
                    continue;
                }

                result.Append(tag.Value);
            }

            // An unclosed parent cannot safely replace a nested duplicate.
            if (stack.Count != 0 && fixes.HasFlag(MarkupFixes.RemoveDuplicateTags))
            {
                return CleanPairs(text, fixes & ~MarkupFixes.RemoveDuplicateTags);
            }

            return result.Append(text, pos, text.Length - pos).ToString();
        }

        private static bool SameName(Match left, Match right) =>
            left.Groups["name"].Value.Equals(right.Groups["name"].Value, StringComparison.OrdinalIgnoreCase);

        // A whole-cue wrapper can be restored around any proofreading result.
        // Leave partial spans and malformed tags in the text for strict validation.
        public static (string Prefix, string Text, string Suffix) SplitWrappers(string text)
        {
            var start = 0;
            var end = text.Length;
            if (text.StartsWith('<') && text.EndsWith('>'))
            {
                var tags = Tag.Matches(text);
                for (var i = 0; i < tags.Count / 2; i++)
                {
                    var first = tags[i];
                    var last = tags[tags.Count - i - 1];
                    if (first.Index != start || last.Index + last.Length != end || first.Groups["end"].Success ||
                        !last.Groups["end"].Success || !SameName(first, last))
                    {
                        break;
                    }

                    // A matching close in the middle may end this span early.
                    for (var j = i + 1; j < tags.Count - i - 1; j++)
                    {
                        if (SameName(first, tags[j]))
                        {
                            return (text.Substring(0, start), text.Substring(start, end - start), text.Substring(end));
                        }
                    }

                    start += first.Length;
                    end -= last.Length;
                }
            }

            return (text.Substring(0, start), text.Substring(start, end - start), text.Substring(end));
        }

        // The model saw plain text. Discard invented formatting at its edges,
        // including a dangling opening or closing tag, never inline text or ASS.
        public static string RemoveGeneratedWrappers(string text)
        {
            var start = 0;
            var end = text.Length;
            var tags = Tag.Matches(text);
            foreach (Match tag in tags)
            {
                if (tag.Index != start || !tag.Groups["name"].Success || tag.Groups["end"].Success)
                {
                    break;
                }

                start += tag.Length;
            }

            for (var i = tags.Count - 1; i >= 0; i--)
            {
                var tag = tags[i];
                if (tag.Index + tag.Length != end || !tag.Groups["end"].Success)
                {
                    break;
                }

                end -= tag.Length;
            }

            return text.Substring(start, end - start);
        }

        private static string NormalizeTag(Match match, MarkupFixes fixes)
        {
            var tag = match.Value;
            var values = match.Groups["bare"].Captures;
            if (fixes.HasFlag(MarkupFixes.QuoteAttributes) && values.Count > 0)
            {
                var result = new StringBuilder();
                var pos = 0;
                foreach (Capture value in values)
                {
                    var start = value.Index - match.Index;
                    result.Append(tag, pos, start - pos).Append('"').Append(value.Value).Append('"');
                    pos = start + value.Length;
                }

                tag = result.Append(tag, pos, tag.Length - pos).ToString();
            }

            if (fixes.HasFlag(MarkupFixes.JoinSplitTags) && (tag.Contains('\n') || tag.Contains('\r')))
            {
                tag = WhiteSpace.Replace(tag, m => m.Index + m.Length == tag.Length - 1 ? string.Empty :
                    m.Value.Contains('\n') || m.Value.Contains('\r') ? " " : m.Value);
            }

            return tag;
        }
    }
}
