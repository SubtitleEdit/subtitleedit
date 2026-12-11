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
        /// Text from which the interjections will be removed from.
        /// </summary>
        public string Text { get; set; }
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

        // Bounds-safe "temp.Substring(start).StartsWith(value)": a removal just above can leave
        // temp shorter than the index of the interjection in the original text.
        private static bool StartsWithAt(string s, int start, string value)
        {
            return start >= 0 && start <= s.Length && s.AsSpan(start).StartsWith(value.AsSpan(), StringComparison.Ordinal);
        }

        public string Invoke(InterjectionRemoveContext context)
        {
            if (string.IsNullOrWhiteSpace(context.Text))
            {
                return context.Text;
            }

            var text = context.Text;
            var oldText = text;
            var doRepeat = true;
            while (doRepeat)
            {
                doRepeat = false;
                foreach (var s in context.Interjections)
                {
                    if (text.Contains(s))
                    {
                        var regex = GetWordBoundaryRegex(s);
                        var match = regex.Match(text);
                        if (match.Success)
                        {
                            var index = match.Index;

                            var doSkip = false;
                            foreach (var skipIfStartsWith in context.InterjectionsSkipIfStartsWith)
                            {
                                if (text.AsSpan(index).StartsWith(skipIfStartsWith.AsSpan(), StringComparison.OrdinalIgnoreCase))
                                {
                                    doSkip = true;
                                    break;
                                }
                            }
                            if (doSkip)
                            {
                                // Next interjection, not "give up on this paragraph": breaking
                                // here left doRepeat false, so the enclosing while ended too and
                                // one skip-listed hit suppressed every other removal in the line.
                                continue;
                            }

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