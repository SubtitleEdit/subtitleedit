using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Nikse.SubtitleEdit.Core.Common
{
    public class StrippableText
    {
        /// <summary>
        /// Characters allowed to follow a name. Built once - the name loop below tested this
        /// per candidate match, and concatenating the literal with Environment.NewLine there
        /// allocated a fresh string every time.
        /// </summary>
        private static readonly string NameEndChars = @" ,.!?:;')]- <”""" + Environment.NewLine;

        /// <summary>A line break followed by a dash - the dialog marker tested in the casing loop below.</summary>
        private static readonly string NewLineDash = Environment.NewLine + "-";

        public string Pre { get; set; }
        public string Post { get; set; }
        public string StrippedText { get; set; }
        public string OriginalText { get; }

        public string MergedString => Pre + StrippedText + Post;

        public StrippableText(string text)
            : this(text, " >-\"„”“['‘`´¶(♪¿¡.…—", " -\"”“]'`´¶)♪.!?:…—؛،؟")
        {
        }

        public StrippableText(string input, string stripStartCharacters, string stripEndCharacters)
        {
            // A StrippableText is constructed per paragraph in several FixCommonErrors rules,
            // so strip by moving [start, end) cursors over the input. The previous version did
            // "Pre += text[0]; text = text.Remove(0, 1)" per stripped character (and the
            // mirrored Substring dance at the end), reallocating the whole remaining string for
            // every dash/quote/bracket/tag - quadratic on decorated lines. The cursor logic
            // below mirrors the old flow exactly; only the final three Substring calls allocate.
            OriginalText = input;
            var text = input;
            var start = 0;
            var end = text.Length;

            // Test the two extra characters directly. Concatenating them onto the strip set
            // allocated a fresh ~20-character string on every construction - and this type is
            // constructed per paragraph by several fix-common-errors rules and by name casing.
            if (end > 0 && (text[0] == '<' || text[0] == '{' || stripStartCharacters.Contains(text[0])))
            {
                int beginStart;
                do
                {
                    beginStart = start;

                    while (start < end && stripStartCharacters.Contains(text[start]))
                    {
                        start++;
                    }

                    // ASS/SSA codes like {\an9}
                    int endIndex = text.IndexOf('}', start);
                    if (endIndex > start && start + 1 < end && text[start] == '{' && text[start + 1] == '\\')
                    {
                        int nextStartIndex = start + 2 < end ? text.IndexOf('{', start + 2) : -1;
                        if (nextStartIndex == -1 || nextStartIndex > endIndex)
                        {
                            start = endIndex + 1;
                        }
                    }

                    // tags like <i> or <font face="Segoe Print" color="#ff0000">
                    endIndex = start < end ? text.IndexOf('>', start) : -1;
                    if (start < end && text[start] == '<' && endIndex - start >= 2)
                    {
                        start = endIndex + 1;
                    }
                }
                while (start > beginStart);
            }

            if (end > start && (text[end - 1] == '>' || stripEndCharacters.Contains(text[end - 1])))
            {
                int beginEnd;
                do
                {
                    beginEnd = end;

                    while (end > start && stripEndCharacters.Contains(text[end - 1]))
                    {
                        end--;
                    }

                    if (end > start && text[end - 1] == '>')
                    {
                        // tags </i> </b> </u>
                        if (end - start >= 4 && text[end - 4] == '<' && text[end - 3] == '/' &&
                            (EndsWithTag(text, end, "</i>") || EndsWithTag(text, end, "</b>") || EndsWithTag(text, end, "</u>")))
                        {
                            end -= 4;
                        }

                        // tag </font>
                        if (end - start >= 7 && EndsWithTag(text, end, "</font>"))
                        {
                            end -= 7;
                        }

                        if (end > start && text[end - 1] == '>')
                        {
                            var lastIndexOfStart = text.LastIndexOf('<', end - 1);
                            if (lastIndexOfStart >= start)
                            {
                                var tag = text.Substring(lastIndexOfStart, end - lastIndexOfStart);
                                tag = tag.TrimStart('<').TrimEnd('>');
                                if (tag.StartsWith("/c.", StringComparison.Ordinal) && !tag.Contains(' ') && !tag.Contains('\n'))
                                {
                                    end = lastIndexOfStart;
                                }
                            }
                        }
                    }
                }
                while (end < beginEnd);
            }

            Pre = text.Substring(0, start);
            Post = text.Substring(end);
            StrippedText = text.Substring(start, end - start);
        }

        // True when text[..end] ends with the given lowercase tag, ignoring case.
        private static bool EndsWithTag(string text, int end, string tag) =>
            string.Compare(text, end - tag.Length, tag, 0, tag.Length, StringComparison.OrdinalIgnoreCase) == 0;

        private static string GetAndInsertNextId(List<string> replaceIds, List<string> replaceNames, string name, int idName)
        {
            string id = $"_@{idName}_";
            replaceIds.Add(id);
            replaceNames.Add(name);
            return id;
        }

        /// <summary>
        /// Lower case for finding names: like ToLowerInvariant, with Turkish dotted 'İ' as 'i' and
        /// dotless 'ı' kept as 'ı' (a letter of its own - "arı" is not the name "Ari"). The same
        /// length as the input, so positions map back 1:1.
        /// </summary>
        public static string ToNameSearchForm(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return s ?? string.Empty;
            }

            var lower = s.ToLowerInvariant();
            return lower.IndexOf('\u0130') < 0 ? lower : lower.Replace('\u0130', 'i');
        }

        /// <summary>
        /// A name to search for (ignoring case) in <see cref="ToNameSearchForm"/> text: 'İ' as 'i',
        /// otherwise the name as is, so no string is allocated per name.
        /// </summary>
        public static string ToNameSearchName(string name)
        {
            return name.IndexOf('\u0130') >= 0 ? name.Replace('\u0130', 'i') : name;
        }

        /// <summary>
        /// The name with its capital 'I' as Turkish dotless 'ı', or null when it has none. Fix casing
        /// lowercases Turkish lines with the Turkish culture, so "IRMAK" becomes "ırmak" - and
        /// ordinal ignore-case never pairs 'ı' with 'I'. Searched for only when the text has an 'ı'.
        /// </summary>
        public static string ToDotlessNameVariant(string name)
        {
            return name.IndexOf('I') >= 0 ? ToNameSearchName(name).Replace('I', '\u0131') : null;
        }

        [ThreadStatic]
        private static List<int> _nameCandidates;

        private void ReplaceNames1Remove(IEnumerable<string> nameList, NameListIndex nameIndex, List<string> replaceIds, List<string> replaceNames, List<string> originalNames)
        {
            if (Post.StartsWith('.'))
            {
                StrippedText += ".";
                Post = Post.Remove(0, 1);
            }

            string lower = ToNameSearchForm(StrippedText);
            GetNameStartMask(lower, out var startMaskLow, out var startMaskHigh);
            int idName = 0;
            if (nameIndex != null)
            {
                // Only the names that are a token of the line (or contain a separator) can match.
                var candidates = _nameCandidates ?? (_nameCandidates = new List<int>());
                nameIndex.GetCandidates(lower, candidates);
                var names = nameIndex.Names;
                foreach (var position in candidates)
                {
                    ReplaceName(names[position], ref lower, startMaskLow, startMaskHigh, ref idName, replaceIds, replaceNames, originalNames);
                }
            }
            else
            {
                foreach (string name in nameList)
                {
                    ReplaceName(name, ref lower, startMaskLow, startMaskHigh, ref idName, replaceIds, replaceNames, originalNames);
                }
            }

            if (StrippedText.EndsWith('.'))
            {
                Post = "." + Post;
                StrippedText = StrippedText.TrimEnd('.');
            }
        }

        private void ReplaceName(string name, ref string lower, ulong startMaskLow, ulong startMaskHigh, ref int idName, List<string> replaceIds, List<string> replaceNames, List<string> originalNames)
        {
            // A name can only be replaced where it starts at a name start (see "startOk"
            // below), so a name whose first letter is at none of them can be skipped without
            // searching - the name list has thousands of entries, and this loop used to scan
            // the line once for every one of them.
            if (name.Length > 0 && name[0] < 128 && !MayStartName(name[0], startMaskLow, startMaskHigh))
            {
                return;
            }

            // "lower" is already lower case, so an ignore-case search finds the same
            // positions as the lower-cased name did - without allocating one string per name.
            ReplaceNameMatches(name, ToNameSearchName(name), ref lower, ref idName, replaceIds, replaceNames, originalNames);

            // A capital 'I' is a dotless 'ı' in a Turkish line lowercased with the Turkish culture.
            if (lower.IndexOf('\u0131') >= 0 && ToDotlessNameVariant(name) is string dotless)
            {
                ReplaceNameMatches(name, dotless, ref lower, ref idName, replaceIds, replaceNames, originalNames);
            }
        }

        private void ReplaceNameMatches(string name, string searchName, ref string lower, ref int idName, List<string> replaceIds, List<string> replaceNames, List<string> originalNames)
        {
            int start = lower.IndexOf(searchName, StringComparison.OrdinalIgnoreCase);
            while (start >= 0 && start < lower.Length)
            {
                bool startOk = start == 0 || IsNameStartBoundary(lower[start - 1]);

                if (startOk && string.CompareOrdinal(name, "Don") == 0 && lower.AsSpan(start).StartsWith("don't".AsSpan(), StringComparison.Ordinal))
                {
                    startOk = false;
                }

                if (startOk)
                {
                    int end = start + name.Length;
                    bool endOk = end <= lower.Length;
                    if (endOk)
                    {
                        endOk = end == lower.Length || NameEndChars.Contains(lower[end]);
                    }

                    if (endOk && StrippedText.Length >= start + name.Length)
                    {
                        string originalName = StrippedText.Substring(start, name.Length);
                        originalNames.Add(originalName);
                        StrippedText = StrippedText.Remove(start, name.Length);
                        StrippedText = StrippedText.Insert(start, GetAndInsertNextId(replaceIds, replaceNames, name, idName++));
                        lower = ToNameSearchForm(StrippedText);
                    }
                }
                if (start + 3 > lower.Length)
                {
                    start = lower.Length + 1;
                }
                else
                {
                    start = lower.IndexOf(searchName, start + 3, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        private const string AsciiUpperLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        private static bool IsNameStartBoundary(char c) =>
            c == ' ' || c == '-' || c == '"' || c == '\'' || c == '>' || c == '[' || c == '“' || Environment.NewLine.EndsWith(c);

        /// <summary>
        /// Builds a 128 bit set of the ASCII characters, upper-cased, that an ordinal ignore-case
        /// match could see at a name start in "lower". Removing names never creates a new name
        /// start - the inserted id begins with "_", which is always in the set, and the char before
        /// every other position is unchanged - so the set stays valid while names are replaced.
        /// </summary>
        private static void GetNameStartMask(string lower, out ulong low, out ulong high)
        {
            low = 0;
            high = 1UL << ('_' - 64);
            for (var i = 0; i < lower.Length; i++)
            {
                if (i > 0 && !IsNameStartBoundary(lower[i - 1]))
                {
                    continue;
                }

                var c = lower[i];
                if (c < 128)
                {
                    SetMaskBit(char.ToUpperInvariant(c), ref low, ref high);
                }
                else if (c == '\u0131')
                {
                    // Dotless 'ı' - where a name's capital 'I' lands in a Turkish line (ToDotlessNameVariant).
                    SetMaskBit('I', ref low, ref high);
                }
                else if (char.IsLetter(c))
                {
                    // A few non-ASCII letters (like the long s) fold to an ASCII letter.
                    for (var k = 0; k < AsciiUpperLetters.Length; k++)
                    {
                        if (string.Compare(lower, i, AsciiUpperLetters, k, 1, StringComparison.OrdinalIgnoreCase) == 0)
                        {
                            SetMaskBit(AsciiUpperLetters[k], ref low, ref high);
                        }
                    }
                }
            }
        }

        private static void SetMaskBit(char c, ref ulong low, ref ulong high)
        {
            if (c < 64)
            {
                low |= 1UL << c;
            }
            else
            {
                high |= 1UL << (c - 64);
            }
        }

        private static bool MayStartName(char first, ulong low, ulong high)
        {
            first = char.ToUpperInvariant(first);
            return first < 64 ? (low & (1UL << first)) != 0 : (high & (1UL << (first - 64))) != 0;
        }

        private void ReplaceAssaTagsRemove(List<string> replaceIds, List<string> replaceNames, List<string> originalNames)
        {
            int idName = 1000;
            var openIndex = StrippedText.IndexOf('{');
            while (openIndex >= 0)
            {
                // Pair each "{" with the first "}" after it - searching both from the same start
                // index made a stray "}" (as in "a} b {\i1}") look like an unbalanced tag and
                // abort the scan, leaving the real tags unprotected.
                var closeIndex = StrippedText.IndexOf('}', openIndex + 1);
                if (closeIndex < 0)
                {
                    return;
                }

                var tag = StrippedText.Substring(openIndex, closeIndex - openIndex + 1);
                StrippedText = StrippedText.Remove(openIndex, tag.Length);
                var id = GetAndInsertNextId(replaceIds, replaceNames, tag, idName++);
                StrippedText = StrippedText.Insert(openIndex, id);
                originalNames.Add(tag);

                // Resume after the inserted id - "closeIndex + 1" was an index into the string
                // as it looked before the replacement, so any tag longer than the id skipped
                // the following tags.
                openIndex = StrippedText.IndexOf('{', openIndex + id.Length);
            }
        }

        private void ReplaceNames2Fix(List<string> replaceIds, List<string> replaceNames)
        {
            for (var i = 0; i < replaceIds.Count; i++)
            {
                StrippedText = StrippedText.Replace(replaceIds[i], replaceNames[i]);
            }
        }

        private static readonly char[] ExpectedCharsArray = { '.', '!', '?', ':', ';', ')', ']', '}', '(', '[', '{' };
        public void FixCasing(IEnumerable<string> nameList, bool changeNameCases, bool makeUppercaseAfterBreak, bool checkLastLine, string lastLine, double millisecondsFromLast = 0)
        {
            FixCasing(nameList, null, changeNameCases, makeUppercaseAfterBreak, checkLastLine, lastLine, millisecondsFromLast, CultureInfo.CurrentCulture);
        }

        public void FixCasing(IEnumerable<string> nameList, bool changeNameCases, bool makeUppercaseAfterBreak, bool checkLastLine, string lastLine, double millisecondsFromLast, CultureInfo culture)
        {
            FixCasing(nameList, null, changeNameCases, makeUppercaseAfterBreak, checkLastLine, lastLine, millisecondsFromLast, culture);
        }

        /// <summary>
        /// Same as the name list overload, but only searches the names that can match the line -
        /// build the <see cref="NameListIndex"/> once and reuse it for every line.
        /// </summary>
        public void FixCasing(NameListIndex nameIndex, bool changeNameCases, bool makeUppercaseAfterBreak, bool checkLastLine, string lastLine, double millisecondsFromLast = 0)
        {
            FixCasing(null, nameIndex, changeNameCases, makeUppercaseAfterBreak, checkLastLine, lastLine, millisecondsFromLast, CultureInfo.CurrentCulture);
        }

        public void FixCasing(NameListIndex nameIndex, bool changeNameCases, bool makeUppercaseAfterBreak, bool checkLastLine, string lastLine, double millisecondsFromLast, CultureInfo culture)
        {
            FixCasing(null, nameIndex, changeNameCases, makeUppercaseAfterBreak, checkLastLine, lastLine, millisecondsFromLast, culture);
        }

        private void FixCasing(IEnumerable<string> nameList, NameListIndex nameIndex, bool changeNameCases, bool makeUppercaseAfterBreak, bool checkLastLine, string lastLine, double millisecondsFromLast, CultureInfo culture)
        {
            var ci = culture ?? CultureInfo.CurrentCulture;
            var replaceIds = new List<string>();
            var replaceNames = new List<string>();
            var originalNames = new List<string>();
            ReplaceNames1Remove(nameList, nameIndex, replaceIds, replaceNames, originalNames);
            ReplaceAssaTagsRemove(replaceIds, replaceNames, originalNames);

            if (checkLastLine && ShouldStartWithUpperCase(lastLine, millisecondsFromLast))
            {
                if (StrippedText.StartsWith("_@", StringComparison.Ordinal))
                {
                    for (var i = 0; i < replaceIds.Count; i++)
                    {
                        var id = $"_@{i}_";
                        if (StrippedText.StartsWith(id, StringComparison.Ordinal))
                        {
                            if (!string.IsNullOrEmpty(originalNames[i]))
                            {
                                originalNames[i] = originalNames[i].CapitalizeFirstLetter(ci);
                            }

                            break;
                        }
                    }
                }
                else
                {
                    StrippedText = StrippedText.CapitalizeFirstLetter(ci);
                }
            }

            if (makeUppercaseAfterBreak && StrippedText.Contains(ExpectedCharsArray))
            {
                const string breakAfterChars = @".!?:;)]}([{";
                const string expectedChars = "\"“`´'()<>!?.- \r\n";
                var sb = new StringBuilder(StrippedText.Length);
                bool lastWasBreak = false;
                for (var i = 0; i < StrippedText.Length; i++)
                {
                    var s = StrippedText[i];
                    if (lastWasBreak)
                    {
                        if (expectedChars.Contains(s))
                        {
                            sb.Append(s);
                        }
                        else if ((sb.EndsWith('<') || sb.EndsWith("</")) && i + 1 < StrippedText.Length && StrippedText[i + 1] == '>')
                        { // tags
                            sb.Append(s);
                        }
                        else if (sb.EndsWith('<') && s == '/' && i + 2 < StrippedText.Length && StrippedText[i + 2] == '>')
                        { // tags
                            sb.Append(s);
                        }
                        else if (sb.EndsWith("... "))
                        {
                            sb.Append(s);
                            lastWasBreak = false;
                        }
                        else
                        {
                            if (breakAfterChars.Contains(s))
                            {
                                sb.Append(s);
                            }
                            else
                            {
                                lastWasBreak = false;
                                sb.Append(char.ToUpper(s, ci));

                                if (StrippedText.Substring(i).StartsWith("_@", StringComparison.Ordinal))
                                {
                                    var ks = StrippedText.Substring(i);
                                    for (var k = 0; k < replaceIds.Count; k++)
                                    {
                                        var id = $"_@{k}_";
                                        if (ks.StartsWith(id, StringComparison.Ordinal))
                                        {
                                            if (!string.IsNullOrEmpty(originalNames[k]))
                                            {
                                                originalNames[k] = char.ToUpper(originalNames[k][0], ci) + originalNames[k].Remove(0, 1);
                                            }

                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        sb.Append(s);
                        if (breakAfterChars.Contains(s))
                        {
                            var idx = sb.ToString().IndexOf('[');
                            if (s == ']' && idx > 1)
                            { // I [Motor roaring] love you!
                                // The text before '[' is [0, idx), so the length is idx - the
                                // "- 1" dropped the last character before the bracket, which is
                                // exactly the one this test looks at. "Yes.[Motor roaring] hello."
                                // saw "Yes" (a letter) instead of "Yes." and left "hello"
                                // lowercase. The documented "I [Motor roaring]" case is unchanged.
                                var temp = sb.ToString(0, idx).Trim();
                                if (temp.Length > 0 && !char.IsLetterOrDigit(temp[temp.Length - 1]))
                                {
                                    lastWasBreak = true;
                                }
                            }
                            else if (s == ']' && idx == -1 && Pre.Contains('['))
                            { // [ Motor roaring ] Hallo!
                                lastWasBreak = true;
                            }
                            else if (s == ':') // seems to be the rule (in subtitles) to nearly always capitalize first letter efter semicolon
                            {
                                lastWasBreak = true;
                            }
                            else
                            {
                                idx = sb.ToString().LastIndexOf(' ');
                                if (idx >= 0 && idx < sb.Length - 2 && !IsInMiddleOfUrl(i - idx, StrippedText.Substring(idx + 1)))
                                {
                                    lastWasBreak = true;
                                }
                                else if (StrippedText.Length > i + 1 && " \r\n".Contains(StrippedText[i + 1]))
                                {
                                    lastWasBreak = true;
                                }
                            }
                        }
                        else if (s == '-' && Pre.Contains('-'))
                        {
                            if (sb.EndsWith(NewLineDash))
                            {
                                var prevLine = HtmlUtil.RemoveHtmlTags(sb.ToString(0, sb.Length - 2).TrimEnd());
                                if (prevLine.EndsWith('.') ||
                                    prevLine.EndsWith('!') ||
                                    prevLine.EndsWith('?') ||
                                    prevLine.EndsWith(". ♪", StringComparison.Ordinal) ||
                                    prevLine.EndsWith("! ♪", StringComparison.Ordinal) ||
                                    prevLine.EndsWith("? ♪", StringComparison.Ordinal) ||
                                    prevLine.EndsWith(']') ||
                                    prevLine.EndsWith(')') ||
                                    prevLine.EndsWith(':'))
                                {
                                    lastWasBreak = true;
                                }
                            }
                        }
                    }
                }
                StrippedText = sb.ToString();
            }

            ReplaceNames2Fix(replaceIds, changeNameCases ? replaceNames : originalNames);
        }

        private static bool IsInMiddleOfUrl(int idx, string s)
        {
            if (idx < s.Length - 1 && (char.IsWhiteSpace(s[idx]) || char.IsPunctuation(s[idx])))
            {
                return false;
            }

            return s.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || s.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        }

        public string CombineWithPrePost(string text)
        {
            return Pre + text + Post;
        }

        private bool ShouldStartWithUpperCase(string lastLine, double millisecondsgaps)
        {
            // do not capitalize url
            if (StrippedText.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || StrippedText.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // do not capitalize word like iPhone
            if (StrippedText.Length > 1 && StrippedText[0] == 'i' && char.IsUpper(StrippedText[1]))
            {
                return false;
            }

            // shouldn't capitalize current line not closed
            if (Pre.Contains("...", StringComparison.Ordinal) || Pre.Contains("…", StringComparison.Ordinal))
            {
                return false;
            }

            // too much gaps between lines, so should be considered as closed
            if (millisecondsgaps > 5000)
            {
                return true;
            }

            var preLine = HtmlUtil.RemoveHtmlTags(lastLine).TrimEnd().TrimEnd('\"', '”').TrimEnd();

            // check if previous line was fully closed
            if (string.IsNullOrEmpty(preLine))
            {
                return true;
            }

            char lastChar = preLine[preLine.Length - 1];
            if (lastChar == '♪')
            {
                string tempPreLine = preLine.Substring(0, preLine.Length - 1).TrimEnd();
                // update last char
                if (tempPreLine.Length > 0)
                {
                    lastChar = tempPreLine[tempPreLine.Length - 1];
                }
            }
            if (lastChar == '.' || lastChar == '!' || lastChar == '?' || lastChar == ']' || lastChar == ')' || lastChar == ':' || lastChar == '_')
            {
                return true;
            }

            // previous line ends with music symbol but current line doesn't contains any music symbol
            if ((preLine.EndsWith('♪') || preLine.EndsWith('♫')) && !Pre.Contains(new[] { '♪', '♫' }))
            {
                return true;
            }

            // do not capitalize
            return false;
        }
    }
}
