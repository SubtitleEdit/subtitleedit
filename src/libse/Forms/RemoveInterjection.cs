using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.Forms
{
    public class InterjectionRemoveContext
    {
        /// <summary>
        /// True if interjection should be removed only if exists in separated line otherwise false.
        /// </summary>
        public bool OnlySeparatedLines { get; set; }

        /// <summary>
        /// The check list that will be used to check interjections.
        /// </summary>
        public IList<string> Interjections { get; set; }
        public IList<string> InterjectionsSkipIfStartsWith { get; set; }

        /// <summary>
        /// Optional punctuation an interjection must have around it, keyed by the word
        /// (case-insensitive). A word that is not a key matches whatever punctuation follows.
        /// </summary>
        public IDictionary<string, IList<InterjectionPunctuationRule>> PunctuationRules { get; set; }

        /// <summary>
        /// Text from which the interjections will be removed from.
        /// </summary>
        public string Text { get; set; }
    }

    /// <summary>
    /// Punctuation that must come before and/or after an interjection for it to count, from a
    /// dictionary entry such as "hein ?" (Suffix "?") or "¡Ay!" (Prefix "¡", Suffix "!").
    /// In many languages a word is only an interjection with certain punctuation (#12065).
    /// </summary>
    public class InterjectionPunctuationRule
    {
        public string Prefix { get; }
        public string Suffix { get; }

        public InterjectionPunctuationRule(string prefix, string suffix)
        {
            Prefix = prefix ?? string.Empty;
            Suffix = suffix ?? string.Empty;
        }
    }

    public class RemoveInterjection
    {
        private static readonly CharLookup SentenceEndingsAndDashes = CharLookup.Create('.', '?', '!', '-', '\u2014');

        // https://github.com/SubtitleEdit/subtitleedit/issues/1421 + https://github.com/SubtitleEdit/subtitleedit/issues/7563

        // Cache compiled `\bWORD\b` regexes keyed by interjection. Invoke() is called once per
        // paragraph during HI removal; the inner foreach iterates over ~100+ interjections, and
        // each match used to allocate-and-compile a fresh Regex. For a 1000-paragraph HI subtitle
        // that's tens of thousands of redundant Regex constructions per "Remove text for HI" run.
        // The interjection set is small and stable across a run, so a process-wide cache is safe.
        private static readonly ConcurrentDictionary<string, Regex> InterjectionRegexCache = new ConcurrentDictionary<string, Regex>();

        private static Regex GetWordBoundaryRegex(string word)
        {
            return InterjectionRegexCache.GetOrAdd(word, w => new Regex("\\b" + Regex.Escape(w) + "\\b", RegexOptions.Compiled));
        }

        // \G makes the boundary check apply at exactly the supplied position. Use
        // the skip list's ordinal comparison for case, including Greek final sigma.
        private static readonly Regex WordBoundaryAtIndex = new Regex(@"\G\b", RegexOptions.Compiled);

        private static bool StartsWithInterjection(InterjectionRemoveContext context, string text, int index)
        {
            if (!WordBoundaryAtIndex.IsMatch(text, index))
            {
                return false;
            }

            var remaining = text.AsSpan(index);
            foreach (var word in context.Interjections)
            {
                if (remaining.StartsWith(word.AsSpan(), StringComparison.OrdinalIgnoreCase) &&
                    WordBoundaryAtIndex.IsMatch(text, index + word.Length) &&
                    HasRequiredPunctuation(context.PunctuationRules, word, text, index))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool[] GetProtectedCharacters(InterjectionRemoveContext context, string text)
        {
            // A phrase starting with "Oh" can also protect an "Ah" inside it.
            // Mark all such phrases before processing any one dictionary entry.
            bool[] protectedChars = null;
            foreach (var phrase in context.InterjectionsSkipIfStartsWith ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(phrase))
                {
                    continue;
                }

                var index = text.IndexOf(phrase, StringComparison.OrdinalIgnoreCase);
                while (index >= 0)
                {
                    if (StartsWithInterjection(context, text, index))
                    {
                        protectedChars ??= new bool[text.Length];
                        protectedChars.AsSpan(index, phrase.Length).Fill(true);
                    }

                    index = text.IndexOf(phrase, index + 1, StringComparison.OrdinalIgnoreCase);
                }
            }

            return protectedChars;
        }

        private static Match FindRemovableMatch(InterjectionRemoveContext context, string text, string word, bool[] protectedChars)
        {
            var regex = GetWordBoundaryRegex(word);
            var match = regex.Match(text);
            while (match.Success)
            {
                if (protectedChars != null && protectedChars.AsSpan(match.Index, match.Length).IndexOf(true) >= 0)
                {
                    // An overlapping multi-word match may start outside the protected range.
                    match = regex.Match(text, match.Index + 1);
                }
                else if (!HasRequiredPunctuation(context.PunctuationRules, word, text, match.Index))
                {
                    match = match.NextMatch();
                }
                else
                {
                    return match;
                }
            }

            return Match.Empty;
        }

        // Bounds-safe "temp.Substring(start).StartsWith(value)": a removal just above can leave
        // temp shorter than the index of the interjection in the original text.
        private static bool StartsWithAt(string s, int start, string value)
        {
            return start >= 0 && start <= s.Length && s.AsSpan(start).StartsWith(value.AsSpan(), StringComparison.Ordinal);
        }

        private const string InterjectionPunctuationChars = "¡¿!?.…,;:";

        private static bool HasRequiredPunctuation(IDictionary<string, IList<InterjectionPunctuationRule>> rules, string word, string text, int index)
        {
            if (rules == null || !rules.TryGetValue(word, out var wordRules) || wordRules == null || wordRules.Count == 0)
            {
                return true;
            }

            var before = NormalizeEllipsis(PunctuationBefore(text, index));
            var after = NormalizeEllipsis(PunctuationAfter(text, index + word.Length));
            foreach (var rule in wordRules)
            {
                if (before.EndsWith(NormalizeEllipsis(rule.Prefix), StringComparison.Ordinal) &&
                    after.StartsWith(NormalizeEllipsis(rule.Suffix), StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        // "..." and "…" are the same thing in a dictionary entry and in a subtitle.
        internal static string NormalizeEllipsis(string s)
        {
            return s.Replace("...", "…");
        }

        // The run of punctuation right after the word, skipping spaces (French "hein ?") and
        // formatting tags ("hein</i> ?").
        private static string PunctuationAfter(string text, int start)
        {
            var i = SkipSpacesAndTagsForward(text, start);
            var end = i;
            while (end < text.Length && InterjectionPunctuationChars.IndexOf(text[end]) >= 0)
            {
                end++;
            }

            return text.Substring(i, end - i);
        }

        // The run of punctuation right before the word ("¡Ay", "¡ Ay", "¡<i>Ay").
        private static string PunctuationBefore(string text, int end)
        {
            var i = SkipSpacesAndTagsBackward(text, end);
            var start = i;
            while (start > 0 && InterjectionPunctuationChars.IndexOf(text[start - 1]) >= 0)
            {
                start--;
            }

            return text.Substring(start, i - start);
        }

        private static bool IsInlineSpace(char c)
        {
            return c == ' ' || c == '\t' || c == '\u00A0' || c == '\u202F' || c == '\u2009';
        }

        private static int SkipSpacesAndTagsForward(string text, int i)
        {
            while (i < text.Length)
            {
                if (IsInlineSpace(text[i]))
                {
                    i++;
                }
                else if (text[i] == '<' && text.IndexOf('>', i) is var close && close > i)
                {
                    i = close + 1;
                }
                else
                {
                    break;
                }
            }

            return i;
        }

        private static int SkipSpacesAndTagsBackward(string text, int i)
        {
            while (i > 0)
            {
                if (IsInlineSpace(text[i - 1]))
                {
                    i--;
                }
                else if (text[i - 1] == '>' && text.LastIndexOf('<', i - 1) is var open && open >= 0)
                {
                    i = open;
                }
                else
                {
                    break;
                }
            }

            return i;
        }

        public string Invoke(InterjectionRemoveContext context)
        {
            return Invoke(context, context.Text, context.Interjections);
        }

        internal bool CanRemoveWrappedPhrase(InterjectionRemoveContext context, string joined, string phrase)
        {
            // A literal skip entry can include formatting tags and span the wrap.
            if (context.InterjectionsSkipIfStartsWith?.Count > 0)
            {
                var styled = string.Join(" ", context.Text.SplitToLines()).FixExtraSpaces();
                // An entry containing a tag may no longer match once styling is stripped.
                foreach (var skip in context.InterjectionsSkipIfStartsWith)
                {
                    if ((skip.Contains('<') || skip.Contains(@"{\")) && styled.Contains(skip, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                if (GetProtectedCharacters(context, context.Text) != null ||
                    (styled != joined && GetProtectedCharacters(context, styled) != null))
                {
                    return false;
                }
            }

            // Limit removal to the whole phrase, retaining all entries for skip protection.
            return Invoke(context, joined, new[] { phrase }).Length == 0;
        }

        private string Invoke(InterjectionRemoveContext context, string text, IList<string> candidates)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            var oldText = text;
            var protectedChars = GetProtectedCharacters(context, text);
            var doRepeat = true;
            while (doRepeat)
            {
                doRepeat = false;
                foreach (var s in candidates)
                {
                    if (text.Contains(s))
                    {
                        var match = FindRemovableMatch(context, text, s, protectedChars);
                        if (match.Success)
                        {
                            var index = match.Index;
                            var removeAfter = true;
                            var temp = text.Remove(index, s.Length);

                            if (index == 0 && temp.StartsWith("... ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(0, 4);
                            }
                            else if (index == 0 && temp.StartsWith("… ", StringComparison.Ordinal))
                            {
                                // The single-character ellipsis gets the same treatment as "..." (#12065)
                                temp = temp.Remove(0, 2);
                            }

                            if (index == 1 && temp.StartsWith("¿, ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(1, 2);
                            }

                            if (index == 1 && temp.StartsWith("¿ ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(1, 1);
                            }

                            if (index == 1 && temp.StartsWith("¡, ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(1, 2);
                            }

                            if (index == 1 && temp.StartsWith("¡ ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(1, 1);
                            }

                            if (index == 1 && temp.StartsWith("... ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(0, 4);
                            }

                            if (index == 3 && temp.StartsWith("<i>... ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(3, 4);
                            }
                            else if (index == 3 && temp.StartsWith("<i>… ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(3, 2);
                            }

                            if (index > 2 && StartsWithAt(temp, index - 2, ", ..."))
                            {
                                temp = temp.Remove(index - 2, 2);
                                removeAfter = false;
                            }
                            else if (index > 2 && StartsWithAt(temp, index - 2, ", …"))
                            {
                                temp = temp.Remove(index - 2, 2);
                                removeAfter = false;
                            }

                            if (index > 2 && " \r\n".Contains(text.Substring(index - 1, 1)) && StartsWithAt(temp, index, "... "))
                            {
                                temp = temp.Remove(index, 4);
                            }
                            else if (index > 2 && " \r\n".Contains(text.Substring(index - 1, 1)) && StartsWithAt(temp, index, "… "))
                            {
                                temp = temp.Remove(index, 2);
                            }

                            if (index > 4 && StartsWithAt(temp, index - 4, "\n<i>... "))
                            {
                                temp = temp.Remove(index, 4);
                            }
                            else if (index > 4 && StartsWithAt(temp, index - 4, "\n<i>… "))
                            {
                                temp = temp.Remove(index, 2);
                            }

                            if (index > 2 && temp.Substring(index - 2).StartsWith("? ?", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(index - 2, 2);
                                removeAfter = false;
                            }

                            if (index > 1 && temp.Substring(index - 2) == ", —")
                            {
                                temp = temp.Remove(index - 2, 2);
                            }
                            else if (index > 2 && temp.Remove(0, index - 2).StartsWith(". ."))
                            {
                                temp = temp.Remove(index - 2, 2);
                                removeAfter = false;
                            }
                            else if (temp.Length > index && temp.Remove(0, index) == " —" && temp.EndsWith("—  —", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(temp.Length - 3);
                                if (temp.EndsWith(Environment.NewLine + "—", StringComparison.Ordinal))
                                {
                                    temp = temp.Remove(temp.Length - 1).TrimEnd();
                                }
                            }
                            else if (temp.Length > index && temp.Remove(0, index) == " —" && temp.EndsWith("-  —", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(temp.Length - 3);
                                if (temp.EndsWith(Environment.NewLine + "-", StringComparison.Ordinal))
                                {
                                    temp = temp.Remove(temp.Length - 1).TrimEnd();
                                }
                            }
                            else if (index == 2 && temp.StartsWith("-  —", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(2, 2);
                            }
                            else if (index == 2 && temp.StartsWith("- —", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(2, 1);
                            }
                            else if (index == 2 && temp.StartsWith($"- .{Environment.NewLine}", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(2, $"- .{Environment.NewLine}".Length - 2);
                            }
                            else if (index == 2 && temp.StartsWith($"- !{Environment.NewLine}", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(2, $"- !{Environment.NewLine}".Length - 2);
                            }
                            else if (index == 2 && temp.StartsWith($"- ?{Environment.NewLine}", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(2, $"- ?{Environment.NewLine}".Length - 2);
                            }
                            else if (index == 0 && temp.StartsWith(" —", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(0, 2);
                            }
                            else if (index == 0 && temp.StartsWith('—'))
                            {
                                temp = temp.Remove(0, 1);
                            }
                            else if (index == 0 && temp.StartsWith("...! ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(0, 5);
                            }
                            else if (index == 0 && temp.StartsWith("...? ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(0, 5);
                            }
                            else if (index > 3 && (temp.Substring(index - 2) == ".  —" || temp.Substring(index - 2) == "!  —" || temp.Substring(index - 2) == "?  —"))
                            {
                                temp = temp.Remove(index - 2, 1).Replace("  ", " ");
                            }
                            else if (index > 3 && (temp.Substring(index - 2).StartsWith("\n¿? ")))
                            {
                                temp = temp.Remove(index - 1, 3);
                            }
                            else if (index > 3 && (temp.Substring(index - 2).StartsWith("\n¡! ")))
                            {
                                temp = temp.Remove(index - 1, 3);
                            }
                            else if (index > 3 && (temp.Substring(index - 2).StartsWith(" ¿? ")))
                            {
                                temp = temp.Remove(index - 1, 3);
                            }
                            else if (index > 3 && (temp.Substring(index - 2).StartsWith(" ¡! ")))
                            {
                                temp = temp.Remove(index - 1, 3);
                            }
                            else if (index > 3 && temp.Substring(index - 2) == " ¿?")
                            {
                                temp = temp.Remove(index - 2, 3);
                            }
                            else if (index > 3 && temp.Substring(index - 2) == " ¡!")
                            {
                                temp = temp.Remove(index - 2, 3);
                            }
                            else if (index > 3 && temp.Length == index + 1 && ".!?".Contains(temp[index - 2]) && temp[index - 1] == ' ' && ".!?".Contains(temp[index]))
                            {
                                temp = temp.Remove(index, 1).TrimEnd();
                            }

                            var pre = string.Empty;
                            if (index > 0)
                            {
                                doRepeat = true;
                            }


                            if (index > 2 && temp.Length > index)
                            {
                                var ending = temp.Substring(index - 2, 3);
                                if (ending == ", ." || ending == ", !" || ending == ", ?" || ending == ", …")
                                {
                                    temp = temp.Remove(index - 2, 2);
                                    removeAfter = false;
                                }
                            }

                            if (removeAfter && index > s.Length)
                            {
                                if (temp.Length > index - s.Length + 3)
                                {
                                    var subIndex = index - s.Length + 1;
                                    var subTemp = temp.Substring(subIndex, 3);
                                    if (subTemp == ", !" || subTemp == ", ?" || subTemp == ", .")
                                    {
                                        temp = temp.Remove(subIndex, 2);
                                        removeAfter = false;
                                    }
                                    else if (subIndex > 3 && ".!?".Contains(temp.Substring(subIndex - 1, 1)))
                                    {
                                        subTemp = temp.Substring(subIndex);
                                        if (subTemp == " ..." || subTemp.StartsWith(" ..." + Environment.NewLine, StringComparison.InvariantCulture))
                                        {
                                            temp = temp.Remove(subIndex, 4).Trim();
                                            removeAfter = false;
                                        }
                                    }
                                }

                                if (removeAfter && temp.Length > index - s.Length + 2)
                                {
                                    var subIndex = index - s.Length;
                                    var subTemp = temp.Substring(subIndex, 3);
                                    if (subTemp == ", !" || subTemp == ", ?" || subTemp == ", .")
                                    {
                                        temp = temp.Remove(subIndex, 2);
                                        removeAfter = false;
                                    }
                                    else if (subTemp == " ¡!")
                                    {
                                        temp = temp.Remove(subIndex, 3);
                                        removeAfter = false;
                                    }
                                    else if (subTemp == " ¿?")
                                    {
                                        temp = temp.Remove(subIndex, 3);
                                        removeAfter = false;
                                    }
                                    else if (index == 1 && temp.StartsWith("¿?" + Environment.NewLine, StringComparison.Ordinal))
                                    {
                                        temp = temp.Remove(0, 2).TrimEnd();
                                        removeAfter = false;
                                    }
                                    else if (index == 1 && temp.StartsWith("¡!" + Environment.NewLine, StringComparison.Ordinal))
                                    {
                                        temp = temp.Remove(0, 2).TrimEnd();
                                        removeAfter = false;
                                    }
                                    else
                                    {
                                        subTemp = temp.Substring(subIndex);
                                        if (subTemp.StartsWith(", -—", StringComparison.Ordinal))
                                        {
                                            temp = temp.Remove(subIndex, 3);
                                            removeAfter = false;
                                        }
                                        else if (subTemp.StartsWith(", --", StringComparison.Ordinal))
                                        {
                                            temp = temp.Remove(subIndex, 2);
                                            removeAfter = false;
                                        }
                                        else if (index > 2 && subTemp.StartsWith("-  —", StringComparison.Ordinal))
                                        {
                                            temp = temp.Remove(subIndex + 2, 2).Replace("  ", " ");
                                            removeAfter = false;
                                        }
                                    }
                                }

                                if (removeAfter && temp.Length > index - s.Length + 2)
                                {
                                    var skipDueToAfterNewLine = false;
                                    if (index - s.Length > 2 && "\r\n".Contains(temp[index - s.Length]))
                                    {
                                        skipDueToAfterNewLine = true;
                                    }

                                    if (!skipDueToAfterNewLine)
                                    {
                                        var subIndex = index - s.Length + 1;

                                        var subTemp = temp.Substring(subIndex, 2);
                                        if (subTemp == "-!" || subTemp == "-?" || subTemp == "-.")
                                        {
                                            temp = temp.Remove(subIndex, 1);
                                            removeAfter = false;
                                        }

                                        subTemp = temp.Substring(subIndex);
                                        if (subTemp == " !" || subTemp == " ?" || subTemp == " .")
                                        {
                                            temp = temp.Remove(subIndex, 1);
                                            removeAfter = false;
                                        }
                                    }
                                }
                            }

                            if (index > 3 && index - 2 < temp.Length)
                            {
                                var subTemp = temp.Substring(index - 2);
                                if (subTemp.StartsWith(",  —", StringComparison.Ordinal) || subTemp.StartsWith(", —", StringComparison.Ordinal))
                                {
                                    temp = temp.Remove(index - 2, 1);
                                    index--;
                                }

                                if (subTemp.StartsWith("- ...", StringComparison.Ordinal))
                                {
                                    removeAfter = false;
                                }
                            }

                            if (index == 1 && temp.StartsWith("¿?"))
                            {
                                removeAfter = false;
                                temp = temp.Remove(0, 2).TrimStart();
                            }
                            else if (index == 1 && temp.StartsWith("¡!"))
                            {
                                removeAfter = false;
                                temp = temp.Remove(0, 2).TrimStart();
                            }

                            if (removeAfter)
                            {
                                if (index == 0)
                                {
                                    if (temp.StartsWith('-'))
                                    {
                                        temp = temp.Remove(0, 1).Trim();
                                    }
                                }
                                else if (index == 3 && temp.StartsWith("<i>-", StringComparison.Ordinal))
                                {
                                    temp = temp.Remove(3, 1);
                                }
                                else if (index > 0 && temp.Length > index)
                                {
                                    pre = text.Substring(0, index);
                                    temp = temp.Remove(0, index);

                                    if (temp.StartsWith('-') && pre.EndsWith('-'))
                                    {
                                        temp = temp.Remove(0, 1);
                                    }

                                    if (temp.StartsWith('-') && pre.EndsWith("- ", StringComparison.Ordinal))
                                    {
                                        temp = temp.Remove(0, 1);
                                    }
                                }

                                if (temp.StartsWith("...", StringComparison.Ordinal))
                                {
                                    pre = pre.Trim();
                                }
                                else
                                {
                                    while (temp.Length > 0 && " ,.?!".Contains(temp[0]))
                                    {
                                        temp = temp.Remove(0, 1);
                                        doRepeat = true;
                                    }

                                    temp = temp.TrimStart();
                                }

                                var preNoTags = HtmlUtil.RemoveHtmlTags(pre, true).Trim();

                                // An ellipsis before a lowercase interjection is a pause inside the
                                // sentence ("Il est… euh, parti."), not its end: keep the next word's case.
                                var midSentenceEllipsis = char.IsLower(s[0]) &&
                                                          (preNoTags.EndsWith("...", StringComparison.Ordinal) || preNoTags.EndsWith('…'));
                                if (temp.Length > 0 &&
                                    (preNoTags.Length == 0 ||
                                     preNoTags == "-" ||
                                     preNoTags == "‐" || // weird dash
                                     preNoTags == "" ||
                                     preNoTags.EndsWith('¡') ||
                                     preNoTags.EndsWith('¿') ||
                                     preNoTags.EndsWith(". -", StringComparison.Ordinal) ||
                                     preNoTags.EndsWith("! -", StringComparison.Ordinal) ||
                                     preNoTags.EndsWith("? -", StringComparison.Ordinal) ||
                                     preNoTags.EndsWith(Environment.NewLine + "-", StringComparison.Ordinal) ||
                                     preNoTags.HasSentenceEnding() && !midSentenceEllipsis &&
                                     (temp[0].ToString(CultureInfo.InvariantCulture) != temp[0].ToString(CultureInfo.InvariantCulture).ToUpperInvariant())
                                     || temp[0] == '¡' || temp[0] == '¿'))
                                {
                                    if (temp[0] != '¡' && temp[0] != '¿')
                                    {
                                        temp = char.ToUpper(temp[0]) + temp.Substring(1);
                                    }

                                    if (temp[0] == '¡' && temp.Length > 1)
                                    {
                                        temp = "¡" + temp.TrimStart('¡').CapitalizeFirstLetter();
                                    }
                                    else if (temp[0] == '¿' && temp.Length > 1)
                                    {
                                        temp = "¿" + temp.TrimStart('¿').CapitalizeFirstLetter();
                                    }

                                    doRepeat = true;
                                }

                                if (temp.StartsWith('-') && pre.EndsWith(' '))
                                {
                                    temp = temp.Remove(0, 1);
                                }

                                if (temp.StartsWith('—') && pre.EndsWith(','))
                                {
                                    pre = pre.TrimEnd(',') + " ";
                                }

                                temp = pre + temp;
                            }

                            if (temp.EndsWith(Environment.NewLine + "- ", StringComparison.Ordinal))
                            {
                                temp = temp.Remove(temp.Length - 2).TrimEnd();
                            }

                            var st = new StrippableText(temp);
                            if (st.StrippedText.Length == 0)
                            {
                                return string.Empty;
                            }

                            if (temp.StartsWith('-') && !temp.Contains(Environment.NewLine) && text.Contains(Environment.NewLine))
                            {
                                temp = temp.Remove(0, 1).Trim();
                            }

                            text = temp;
                            protectedChars = GetProtectedCharacters(context, text);
                        }
                    }
                }
            }

            var lineIndexRemoved = -1;
            var lines = text.SplitToLines();
            if (lines.Count == 2 && text != oldText)
            {
                if (lines[0] == "-" && lines[1] == "-")
                {
                    return string.Empty;
                }

                if (lines[0] == "- …" && lines[1].StartsWith("-"))
                {
                    return lines[1].Remove(0, 1).Trim();
                }

                if (lines[1] == "- …" && lines[0].StartsWith("-"))
                {
                    return lines[0].Remove(0, 1).Trim();
                }

                if (lines[0].Length > 1 && lines[0][0] == '-' && lines[1].Trim() == "-")
                {
                    var oldFirstLine = oldText.SplitToLines()[0];
                    if (context.OnlySeparatedLines && oldFirstLine.Length > 1 && oldFirstLine[0] == '-')
                    {
                        lines[0] = oldFirstLine;
                    }
                    return lines[0].Remove(0, 1).Trim();
                }

                if (lines[1].Length > 1 && lines[1][0] == '-' && lines[0].Trim() == "-")
                {
                    var oldSecondLine = oldText.SplitToLines()[1];
                    if (context.OnlySeparatedLines && oldSecondLine.Length > 1 && oldSecondLine[0] == '-')
                    {
                        lines[1] = oldSecondLine;
                    }
                    return lines[1].Remove(0, 1).Trim();
                }

                if (lines[1].Length > 4 && lines[1].StartsWith("<i>-", StringComparison.Ordinal) && lines[0].Trim() == "-")
                {
                    var oldSecondLine = oldText.SplitToLines()[1];
                    if (context.OnlySeparatedLines && oldSecondLine.Length > 1 && oldSecondLine.StartsWith("<i>-", StringComparison.Ordinal))
                    {
                        lines[1] = oldSecondLine;
                    }
                    return "<i>" + lines[1].Remove(0, 4).Trim();
                }

                if (lines[0].Length > 1 && (lines[1] == "-" || lines[1] == "." || lines[1] == "!" || lines[1] == "?"))
                {
                    var oldFirstLine = oldText.SplitToLines()[0];
                    if (context.OnlySeparatedLines && oldFirstLine.Length > 1 && (lines[1] == "-" || lines[1] == "." || lines[1] == "!" || lines[1] == "?"))
                    {
                        lines[0] = oldFirstLine;
                    }

                    if (lines[0].StartsWith('-') && oldText.Contains(Environment.NewLine + "-"))
                    {
                        lines[0] = lines[0].Remove(0, 1);
                    }

                    return lines[0].Trim();
                }

                var noTags0 = HtmlUtil.RemoveHtmlTags(lines[0]).Trim();
                var noTags1 = HtmlUtil.RemoveHtmlTags(lines[1]).Trim();
                if (noTags0 == "-")
                {
                    if (noTags1 == noTags0)
                    {
                        return string.Empty;
                    }

                    if (lines[1].Length > 1 && lines[1][0] == '-')
                    {
                        return lines[1].Remove(0, 1).Trim();
                    }

                    if (lines[1].Length > 4 && lines[1].StartsWith("<i>-", StringComparison.Ordinal))
                    {
                        return "<i>" + lines[1].Remove(0, 4).Trim();
                    }

                    return lines[1];
                }

                if (noTags1 == "-")
                {
                    if (lines[0].Length > 1 && lines[0][0] == '-')
                    {
                        return lines[0].Remove(0, 1).Trim();
                    }

                    if (lines[0].Length > 4 && lines[0].StartsWith("<i>-", StringComparison.Ordinal))
                    {
                        if (!lines[0].Contains("</i>") && lines[1].Contains("</i>"))
                        {
                            return "<i>" + lines[0].Remove(0, 4).Trim() + "</i>";
                        }

                        return "<i>" + lines[0].Remove(0, 4).Trim();
                    }

                    return lines[0];
                }
            }

            if (lines.Count == 2)
            {
                if (lines[1].IsOnlyCharsOrWhiteSpace(SentenceEndingsAndDashes))
                {
                    text = lines[0];
                    lines = text.SplitToLines();
                    lineIndexRemoved = 1;
                }
                else if (lines[0].IsOnlyCharsOrWhiteSpace(SentenceEndingsAndDashes))
                {
                    text = lines[1];
                    lines = text.SplitToLines();
                    lineIndexRemoved = 0;
                }
            }

            if (lines.Count == 1 && text != oldText && Utilities.GetNumberOfLines(oldText) == 2)
            {
                if ((oldText.StartsWith('-') || oldText.StartsWith("<i>-", StringComparison.Ordinal)) &&
                    (oldText.Contains("." + Environment.NewLine) || oldText.Contains(".</i>" + Environment.NewLine) ||
                     oldText.Contains("!" + Environment.NewLine) || oldText.Contains("!</i>" + Environment.NewLine) ||
                     oldText.Contains("?" + Environment.NewLine) || oldText.Contains("?</i>" + Environment.NewLine)))
                {
                    if (text.StartsWith("<i>-", StringComparison.Ordinal))
                    {
                        text = "<i>" + text.Remove(0, 4).TrimStart();
                    }
                    else
                    {
                        text = text.TrimStart('-').TrimStart();
                    }
                }
                else if ((oldText.Contains(Environment.NewLine + "-") || oldText.Contains(Environment.NewLine + "<i>-")) &&
                         (oldText.Contains("." + Environment.NewLine) || oldText.Contains(".</i>" + Environment.NewLine) ||
                          oldText.Contains("!" + Environment.NewLine) || oldText.Contains("!</i>" + Environment.NewLine) ||
                          oldText.Contains("?" + Environment.NewLine) || oldText.Contains("?</i>" + Environment.NewLine)))
                {
                    if (text.StartsWith("<i>-", StringComparison.Ordinal))
                    {
                        text = "<i>" + text.Remove(0, 4).TrimStart();
                    }
                    else
                    {
                        text = text.TrimStart('-').TrimStart();
                    }
                }
            }

            if (oldText != text)
            {
                text = text.Replace(Environment.NewLine + "<i>" + Environment.NewLine, Environment.NewLine + "<i>");
                text = text.Replace(Environment.NewLine + "</i>" + Environment.NewLine, "</i>" + Environment.NewLine);
                if (text.StartsWith("<i>" + Environment.NewLine, StringComparison.Ordinal))
                {
                    text = text.Remove(3, Environment.NewLine.Length);
                }

                if (text.EndsWith(Environment.NewLine + "</i>", StringComparison.Ordinal))
                {
                    text = text.Remove(text.Length - (Environment.NewLine.Length + 4), Environment.NewLine.Length);
                }

                text = text.Replace(Environment.NewLine + "</i>" + Environment.NewLine, "</i>" + Environment.NewLine);

                if (context.OnlySeparatedLines)
                {
                    if (string.IsNullOrEmpty(text))
                    {
                        return text;
                    }

                    var oldLines = oldText.SplitToLines();
                    var newLines = text.SplitToLines();
                    if (oldLines.Count == 2 && newLines.Count == 1 &&
                        (oldLines[0].TrimStart(' ', '-') == newLines[0] || oldLines[1].TrimStart(' ', '-') == newLines[0]))
                    {
                        return text;
                    }

                    if (lineIndexRemoved == 0)
                    {
                        return RemoveStartDashSingleLine(oldLines[1]);
                    }

                    if (lineIndexRemoved == 1)
                    {
                        return RemoveStartDashSingleLine(oldLines[0]);
                    }

                    return oldText;
                }
            }

            if (!oldText.Contains("  "))
            {
                while (text.Contains("  "))
                {
                    text = text.Replace("  ", " ");
                }
            }

            return text;
        }

        private static string RemoveStartDashSingleLine(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return input;
            }

            var s = input;
            if (s[0] == '-')
            {
                return s.TrimStart('-').TrimStart();
            }

            var pre = string.Empty;
            if (s.StartsWith("{\\") && s.Contains("}"))
            {
                var idx = s.IndexOf('}');
                pre = s.Substring(0, idx + 1);
                s = s.Remove(0, idx + 1).TrimStart();
            }

            if (s.StartsWith("<i>", StringComparison.OrdinalIgnoreCase))
            {
                pre += "<i>";
                s = s.Remove(0, 3).TrimStart();
            }

            if (s.StartsWith("<font>", StringComparison.OrdinalIgnoreCase))
            {
                pre += "<font>";
                s = s.Remove(0, 6).TrimStart();
            }

            return pre + s.TrimStart('-').TrimStart();
        }
    }
}