using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
#if NET8_0_OR_GREATER
using System.Buffers;
#endif

namespace Nikse.SubtitleEdit.Core.Forms
{
    public class RemoveTextForHI
    {
        private const string MusicNotes = "♩♪♫♬";
        private static readonly CharLookup MusicSymbols = CharLookup.Create(MusicNotes.ToCharArray());

        // ShouldRemoveNarrator runs for every colon in the file and used to allocate all three
        // of these sets on every call. Hoisting the string[] literals alone measured *slower*
        // than the throw-away arrays, so the sets are prepared as multi-value searches instead:
        // one pass over the text each, rather than two and fifteen separate IndexOf sweeps.
        private static readonly string[] NarratorSkipWords =
        {
            "Previously on",
            "Improved by",
            " is ",
            " are ",
            " were ",
            " was ",
            " think ",
            " guess ",
            " will ",
            " believe ",
            " say ",
            " said ",
            " do ",
            " want ",
            "That's "
        };

        private static readonly string[] NarratorSkipUrlOrList = { "http", ", " };
        private static readonly char[] NarratorSkipPunctuation = { '!', '?', '\u00BF', '\u00A1' };
#if NET8_0_OR_GREATER
        private static readonly SearchValues<string> NarratorSkipWordsSearch =
            SearchValues.Create(NarratorSkipWords, StringComparison.OrdinalIgnoreCase);

        private static readonly SearchValues<string> NarratorSkipUrlOrListSearch =
            SearchValues.Create(NarratorSkipUrlOrList, StringComparison.OrdinalIgnoreCase);

        private static readonly SearchValues<char> NarratorSkipPunctuationSearch =
            SearchValues.Create(NarratorSkipPunctuation);
#endif

        public RemoveTextForHISettings Settings { get; set; }

        public List<int> Warnings { get; set; }
        public int WarningIndex { get; set; }

        // interjection
        private readonly InterjectionRemoveContext _interjectionRemoveContext;
        private readonly RemoveInterjection _removeInterjection;
        private IList<string> _interjections;
        private IList<string> _interjectionsSkipIfStartsWith;
        private IDictionary<string, IList<InterjectionPunctuationRule>> _interjectionPunctuationRules;

        // RemoveLineIfAllUppercase runs once per subtitle line and rebuilt this set from the
        // settings every time. Cached against the list instance it was built from, so a
        // settings change still takes effect.
        private HashSet<string> _uppercaseWhitelist;
        private List<string> _uppercaseWhitelistSource;

        private HashSet<string> GetUppercaseWhitelist()
        {
            var source = Settings.UppercaseWhitelist;
            if (_uppercaseWhitelist != null && ReferenceEquals(_uppercaseWhitelistSource, source))
            {
                return _uppercaseWhitelist;
            }

            var whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (source != null)
            {
                foreach (var w in source)
                {
                    var trimmedWord = w.Trim();
                    if (trimmedWord.Length > 0)
                    {
                        whitelist.Add(trimmedWord);
                    }
                }
            }

            _uppercaseWhitelistSource = source;
            _uppercaseWhitelist = whitelist;
            return whitelist;
        }

        public RemoveTextForHI(RemoveTextForHISettings removeTextForHISettings)
        {
            Settings = removeTextForHISettings;
            _removeInterjection = new RemoveInterjection();
            _interjectionRemoveContext = new InterjectionRemoveContext();
        }

        public string RemoveHearingImpairedTagsInsideLine(string input)
        {
            if (Settings.OnlyIfInSeparateLine)
            {
                return input;
            }

            var newText = input;
            for (var i = 6; i < newText.Length; i++)
            {
                // The tail past i used to be materialized with newText.Substring(i) on every
                // character, and then sliced again two or three times - quadratic in time and
                // allocation for every line this runs on. Everything below the sentence-ending
                // character is index arithmetic now; the tail is only built once a candidate
                // prefix has actually matched.
                var ch = newText[i];
                if (newText.Length - i <= 2 || (ch != '.' && ch != '?' && ch != '!'))
                {
                    continue;
                }

                // "s" in the old code started here (the sentence-ending character removed).
                var tail = i + 1;
                var pre = string.Empty;
                if (newText[tail] == ' ')
                {
                    pre = StartsWithAt(newText, tail, " <i>") ? " <i>" : " ";
                }
                else if (StartsWithAt(newText, tail, "<i>"))
                {
                    pre = "<i>";
                }
                else if (StartsWithAt(newText, tail, "</i>"))
                {
                    pre = "</i>";
                }

                if (pre.Length == 0)
                {
                    continue;
                }

                var rest = tail + pre.Length;
                if (newText.Length - rest > 1 && newText[rest] == ' ')
                {
                    pre += " ";
                    rest++;
                }

                var s = newText.Substring(rest);
                if (HasHearImpairedTagsAtStartOrEnd(s))
                {
                    s = RemoveStartEndTags(s);
                    // A closing tag kept from the cue belongs to the sentence before it.
                    var closing = pre.IndexOf('<') < 0 ? LeadingClosingTagsLength(s) : 0;
                    newText = newText.Substring(0, i + 1) + s.Substring(0, closing) + pre + " " + s.Substring(closing);
                    newText = newText.Replace("<i></i>", string.Empty);
                    newText = newText.Replace("<i> </i>", " ").FixExtraSpaces();
                }
            }

            return newText;
        }

        /// <summary>
        /// Ordinal <c>text.Substring(index).StartsWith(value)</c> without the substring.
        /// </summary>
        private static bool StartsWithAt(string text, int index, string value)
        {
            return text.Length - index >= value.Length &&
                   string.CompareOrdinal(text, index, value, 0, value.Length) == 0;
        }

        private static readonly string[] ExpectedStrings = { ". ", "! ", "? " };
        public string RemoveColon(string text)
        {
            if (!(Settings.RemoveTextBeforeColon && text.Contains(':')))
            {
                return text;
            }

            var preAssTag = string.Empty;
            if (text.StartsWith("{\\", StringComparison.Ordinal))
            {
                var indexOfEndBracketSuccessor = text.IndexOf('}') + 1;
                if (indexOfEndBracketSuccessor > 0)
                {
                    preAssTag = text.Substring(0, indexOfEndBracketSuccessor);
                    text = text.Remove(0, indexOfEndBracketSuccessor).TrimStart();
                }
            }

            var lines = text.Trim().SplitToLines();

            // House 7x01 line 52: and she would like you to do three things:
            // Okay or remove???
            var noTagText = HtmlUtil.RemoveHtmlTags(text);
            if (noTagText.Length > 10 && noTagText.IndexOf(':') == noTagText.Length - 1 && !Utilities.IsAllUppercase(noTagText) &&
                !IsSpeakerNameLine(lines, lines.Count - 1))
            {
                return preAssTag + text;
            }

            var language = Settings.NameList != null ? Settings.NameList.LanguageName : "en";
            var newText = string.Empty;
            var noOfNames = 0;
            var count = 0;
            var removedInFirstLine = false;
            var removedInSecondLine = false;
            var removedFirstLineNotStart = false;
            for (; count < lines.Count; count++)
            {
                var line = lines[count];
                var indexOfColon = line.IndexOf(':');
                var isLastColon = count == lines.Count - 1 && !HtmlUtil.RemoveHtmlTags(line).TrimEnd(':').Contains(':');
                if (indexOfColon <= 0 || IsInsideBrackets(line, indexOfColon) ||
                    (Settings.RemoveTextBetweenParentheses && IsFullwidthCueColon(line, indexOfColon)) ||
                    (isLastColon && Utilities.CountTagInText(HtmlUtil.RemoveHtmlTags(line), ' ') > 1 && !IsSpeakerNameLine(lines, count)))
                {
                    newText = (newText + Environment.NewLine + line).Trim();

                    if (IsMissingOpeningTag(newText, text, "<i>", "</i>"))
                    {
                        newText = "<i>" + newText;
                    }
                    else if (IsMissingOpeningTag(newText, text, "<b>", "</b>"))
                    {
                        newText = "<b>" + newText;
                    }
                }
                else
                {
                    var pre = line.Substring(0, indexOfColon);
                    var noTagPre = HtmlUtil.RemoveHtmlTags(pre, true);
                    if (Settings.RemoveTextBeforeColonOnlyUppercase && !Utilities.IsAllUppercase(noTagPre))
                    {
                        var remove = true;
                        newText = RemovePartialBeforeColon(line, indexOfColon, newText, count, ref removedInFirstLine, ref removedInSecondLine, ref remove);
                        if (remove)
                        {
                            var s = line;
                            var l1Trim = HtmlUtil.RemoveHtmlTags(lines[0]).TrimEnd('"');
                            if (count == 1 && lines.Count == 2 && !l1Trim.EndsWith('.') &&
                                                                   !l1Trim.EndsWith('!') &&
                                                                   !l1Trim.EndsWith('?'))
                            {
                                var indexOf = line.IndexOfAny(ExpectedStrings, StringComparison.Ordinal);
                                if (indexOf > 0 && indexOf < indexOfColon)
                                {
                                    var toRemove = s.Substring(indexOf + 1, indexOfColon - indexOf).Trim();
                                    if (toRemove.Length > 1 && Utilities.IsAllUppercase(toRemove))
                                    {
                                        s = s.Remove(indexOf + 1, indexOfColon - indexOf);
                                        s = s.Insert(indexOf + 1, " -");
                                        if (newText.StartsWith("<i>", StringComparison.Ordinal) && !newText.StartsWith("<i>-", StringComparison.Ordinal))
                                        {
                                            newText = "<i>- " + newText.Remove(0, 3);
                                        }
                                        else if (!newText.StartsWith('-'))
                                        {
                                            newText = "- " + newText;
                                        }
                                    }
                                }
                            }
                            newText = (newText + Environment.NewLine + s).Trim();
                        }
                    }
                    else
                    {
                        var newTextNoHtml = HtmlUtil.RemoveHtmlTags(newText);
                        if (Utilities.CountTagInText(line, ':') == 1)
                        {
                            if (count == 1 && newTextNoHtml.Length > 0 && newText.Length > 1 && removedInFirstLine &&
                                !".?!♪♫".Contains(newTextNoHtml[newTextNoHtml.Length - 1]) && newText.LineEndsWithHtmlTag(true) &&
                                !Utilities.IsAllUppercase(line))
                            {
                                newText += Environment.NewLine;
                                if (pre.Contains("<i>") && line.Contains("</i>") && !line.Contains("<i>"))
                                {
                                    newText += "<i>" + line;
                                }
                                else if (pre.Contains("<b>") && line.Contains("</b>") && !line.Contains("<b>"))
                                {
                                    newText += "<b>" + line;
                                }
                                else if (pre.Contains("<u>") && line.Contains("</u>") && !line.Contains("<u>"))
                                {
                                    newText += "<u>" + line;
                                }
                                else if (pre.Contains('[') && line.Contains(']') && !line.Contains("["))
                                {
                                    newText += "[" + line;
                                }
                                else if (pre.Contains('(') && line.EndsWith(')') && !line.Contains("("))
                                {
                                    newText += "(" + line;
                                }
                                else
                                {
                                    newText += line;
                                }
                            }
                            else if (count == 1 && newTextNoHtml.Length > 1 && indexOfColon > 15 && line.Substring(0, indexOfColon).Contains(' ') &&
                                     !".?!♪♫".Contains(newTextNoHtml[newTextNoHtml.Length - 1]) && newText.LineEndsWithHtmlTag(true) &&
                                     !Utilities.IsAllUppercase(line))
                            {
                                newText += Environment.NewLine;
                                if (pre.Contains("<i>") && line.Contains("</i>") && !line.Contains("<i>"))
                                {
                                    newText += "<i>" + line;
                                }
                                else if (pre.Contains("<b>") && line.Contains("</b>") && !line.Contains("<b>"))
                                {
                                    newText += "<b>" + line;
                                }
                                else if (pre.Contains("<u>") && line.Contains("</u>") && !line.Contains("<u>"))
                                {
                                    newText += "<u>" + line;
                                }
                                else if (pre.Contains('[') && line.Contains(']') && !line.Contains("["))
                                {
                                    newText += "[" + line;
                                }
                                else if (pre.Contains('(') && line.EndsWith(')') && !line.Contains("("))
                                {
                                    newText += "(" + line;
                                }
                                else
                                {
                                    newText += line;
                                }
                            }
                            else
                            {
                                var preStrippable = new StrippableText(pre);
                                var remove = true;

                                if (indexOfColon < line.Length - 1)
                                {
                                    if (Settings.ColonSeparateLine && !line.Substring(indexOfColon + 1).StartsWith(Environment.NewLine, StringComparison.Ordinal))
                                    {
                                        remove = false;
                                    }
                                    else if (Utilities.IsBetweenNumbers(line, indexOfColon))
                                    {
                                        remove = false;
                                    }
                                }

                                if (remove && !ShouldRemoveNarrator(pre, language))
                                {
                                    remove = false;
                                }

                                var l1Trimmed = HtmlUtil.RemoveHtmlTags(lines[0]).TrimEnd('"');
                                if (count == 1 && lines.Count == 2 && !l1Trimmed.EndsWith('.') &&
                                    !l1Trimmed.EndsWith('!') &&
                                    !l1Trimmed.EndsWith('?') &&
                                    !l1Trimmed.EndsWith('♪') &&
                                    !l1Trimmed.EndsWith('♫') &&
                                    !l1Trimmed.EndsWith("--", StringComparison.Ordinal) &&
                                    !l1Trimmed.EndsWith('—'))
                                {
                                    remove = false;
                                }

                                if (remove)
                                {
                                    newText = RemovePartialBeforeColon(line, indexOfColon, newText, count, ref removedInFirstLine, ref removedInSecondLine, ref remove);
                                    if (count == 0 && removedInFirstLine && indexOfColon > 10)
                                    {
                                        removedFirstLineNotStart = true;
                                    }

                                    if (remove)
                                    {
                                        var content = line.Substring(indexOfColon + 1).Trim();

                                        // The name goes, but a style opened in front of it can
                                        // still cover the dialogue here or on a later line.
                                        var openTags = GetTagsStillOpen(pre, ref content, lines, count + 1);
                                        if (content.Length > 0)
                                        {
                                            if (count == 0 && !string.IsNullOrEmpty(content) && char.ToUpperInvariant(content[0]) != content[0])
                                            {
                                                content = char.ToUpperInvariant(content[0]) + content.Remove(0, 1);
                                            }
                                            else if (count == 1 && !string.IsNullOrEmpty(content) && char.ToUpperInvariant(content[0]) != content[0])
                                            {
                                                content = char.ToUpperInvariant(content[0]) + content.Remove(0, 1);
                                            }

                                            newText += Environment.NewLine;
                                            newText += openTags;
                                            if (pre.Contains('[') && content.Contains(']'))
                                            {
                                                newText += "[" + content;
                                            }
                                            else if (pre.Contains('(') && content.EndsWith(')'))
                                            {
                                                newText += "(" + content;
                                            }
                                            else
                                            {
                                                newText += content;
                                            }

                                            if (count == 0)
                                            {
                                                removedInFirstLine = true;
                                            }
                                            else if (count == 1)
                                            {
                                                removedInSecondLine = true;
                                            }
                                        }
                                        else if (count + 1 < lines.Count)
                                        {
                                            // a name on its own line: hand its style to the next line
                                            lines[count + 1] = openTags + lines[count + 1];
                                        }
                                    }

                                    newText = newText.Trim();

                                    if (text.StartsWith('(') && newText.EndsWith(')') && !newText.Contains('('))
                                    {
                                        newText = newText.TrimEnd(')');
                                    }
                                    else if (text.StartsWith('[') && newText.EndsWith(']') && !newText.Contains('['))
                                    {
                                        newText = newText.TrimEnd(']');
                                    }
                                    else if (IsMissingOpeningTag(newText, text, "<i>", "</i>"))
                                    {
                                        newText = "<i>" + newText;
                                    }
                                    else if (IsMissingOpeningTag(newText, text, "<b>", "</b>"))
                                    {
                                        newText = "<b>" + newText;
                                    }
                                    else if (IsMissingOpeningTag(newText, text, "<u>", "</u>"))
                                    {
                                        newText = "<u>" + newText;
                                    }

                                    if (!IsHIDescription(preStrippable.StrippedText))
                                    {
                                        noOfNames++;
                                    }
                                }
                                else
                                {
                                    var s = line;

                                    var skipDoToNumbers =
                                        indexOfColon < line.Length - 1 &&
                                        char.IsDigit(line[indexOfColon - 1]) &&
                                        char.IsDigit(line[indexOfColon + 1]);

                                    var l1Trim = HtmlUtil.RemoveHtmlTags(lines[0]).TrimEnd('"');
                                    if (!skipDoToNumbers &&
                                        count == 1 &&
                                        lines.Count == 2 &&
                                        !l1Trim.EndsWith('.') &&
                                        !l1Trim.EndsWith('!') &&
                                        !l1Trim.EndsWith('?'))
                                    {
                                        var indexOf = line.IndexOf(". ", StringComparison.Ordinal);
                                        if (indexOf > 0 && indexOf < indexOfColon)
                                        {
                                            var periodWord = line.Substring(0, indexOf).TrimStart(' ', '-', '"');
                                            if (periodWord.Equals("Dr", StringComparison.OrdinalIgnoreCase) ||
                                                periodWord.Equals("Mr", StringComparison.OrdinalIgnoreCase) ||
                                                periodWord.Equals("Mrs", StringComparison.OrdinalIgnoreCase))
                                            {
                                                indexOf = line.IndexOf(". ", indexOf + 1, StringComparison.Ordinal);
                                            }
                                            else
                                            {
                                                var toColonWord = line.Substring(0, indexOfColon);
                                                if (Utilities.IsAllUppercase(toColonWord) && !Utilities.IsAllUppercase(line))
                                                {
                                                    indexOf = indexOfColon;
                                                }
                                            }
                                        }


                                        if (indexOf == -1)
                                        {
                                            indexOf = line.IndexOf("! ", StringComparison.Ordinal);
                                        }

                                        if (indexOf == -1)
                                        {
                                            indexOf = line.IndexOf("? ", StringComparison.Ordinal);
                                        }

                                        if (indexOf > 0 && indexOf < indexOfColon)
                                        {
                                            s = s.Remove(indexOf + 1, indexOfColon - indexOf);
                                            s = s.Insert(indexOf + 1, " -");
                                            if (newText.StartsWith("<i>", StringComparison.Ordinal) && !newText.StartsWith("<i>-", StringComparison.Ordinal))
                                            {
                                                newText = "<i>- " + newText.Remove(0, 3);
                                            }
                                            else if (!newText.StartsWith('-'))
                                            {
                                                newText = "- " + newText;
                                            }
                                        }
                                    }
                                    newText = (newText + Environment.NewLine + s).Trim();
                                    if (IsMissingOpeningTag(newText, text, "<i>", "</i>"))
                                    {
                                        newText = "<i>" + newText;
                                    }
                                    else if (IsMissingOpeningTag(newText, text, "<b>", "</b>"))
                                    {
                                        newText = "<b>" + newText;
                                    }
                                    else if (IsMissingOpeningTag(newText, text, "<u>", "</u>"))
                                    {
                                        newText = "<u>" + newText;
                                    }
                                }
                            }
                        }
                        else
                        {
                            char[] endChars = { '.', '?', '!' };
                            var s2 = line;
                            for (var k = 0; k < 2; k++)
                            {
                                if (s2.Contains(':'))
                                {
                                    var colonIndex = s2.IndexOf(':');
                                    var start = s2.Substring(0, colonIndex);

                                    if (!Settings.RemoveTextBeforeColonOnlyUppercase || Utilities.IsAllUppercase(HtmlUtil.RemoveHtmlTags(start, true)))
                                    {
                                        var endIndex = start.LastIndexOfAny(endChars);
                                        if (colonIndex > 0 && colonIndex < s2.Length - 1)
                                        {
                                            if (char.IsDigit(s2[colonIndex - 1]) && char.IsDigit(s2[colonIndex + 1]))
                                            {
                                                endIndex = 0;
                                            }
                                        }
                                        if (endIndex < 0)
                                        {
                                            var rest = s2.Substring(colonIndex + 1);
                                            var openTags = GetTagsStillOpen(start, ref rest, lines, count + 1);
                                            s2 = openTags.Length > 0 ? openTags + rest.TrimStart() : rest;
                                        }
                                        else if (endIndex > 0)
                                        {
                                            s2 = s2.Remove(endIndex + 1, colonIndex - endIndex);
                                        }
                                    }

                                    if (count == 0)
                                    {
                                        removedInFirstLine = true;
                                    }
                                    else if (count == 1)
                                    {
                                        removedInSecondLine = true;
                                    }
                                }
                            }
                            newText = (newText + Environment.NewLine + s2).Trim();
                        }
                    }
                }
            }
            newText = newText.Trim();
            // a single name that took up a whole line of its own says nothing about the
            // speakers of the remaining lines - only names removed from a line that
            // survived (or a second name) mean there really is a dialog here
            if ((noOfNames > 1 || removedInFirstLine || removedInSecondLine) && Utilities.GetNumberOfLines(newText) == 2)
            {
                var indexOfDialogChar = newText.IndexOf('-');
                var insertDash = true;
                var arr = newText.SplitToLines();
                if (arr.Count == 2 && arr[0].Length > 1 && arr[1].Length > 1)
                {
                    var arr0 = new StrippableText(arr[0]).StrippedText;
                    var arr1Strippable = new StrippableText(arr[1]);
                    var arr1 = arr1Strippable.StrippedText;

                    if (arr0.Length > 0 && arr1.Length > 1)
                    {
                        // line continuation?
                        if (char.IsLower(arr1[0]) && arr[1][0] != '(' && arr[1][0] != '[') // second line starts with lower case letter
                        {
                            var c = arr0[arr0.Length - 1];
                            if (char.IsLower(c) || c == ',') // first line ends with comma or lower case letter
                            {
                                if (!arr1Strippable.Pre.Contains("..."))
                                {
                                    insertDash = false;
                                }
                            }
                        }

                        if (insertDash)
                        {
                            var arr0QuoteTrimmed = arr[0].TrimEnd('"');
                            if (arr0QuoteTrimmed.Length > 0 && !".?!♪♫".Contains(arr0QuoteTrimmed[arr0QuoteTrimmed.Length - 1]) && !arr0QuoteTrimmed.EndsWith("</i>", StringComparison.Ordinal) && !arr0QuoteTrimmed.EndsWith("--", StringComparison.Ordinal) && !arr0QuoteTrimmed.EndsWith('—'))
                            {
                                if (!arr1Strippable.Pre.Contains('-'))
                                {
                                    insertDash = false;
                                }
                            }
                        }
                    }

                    if (insertDash && removedInFirstLine && !removedInSecondLine && !text.StartsWith('-') && !text.StartsWith("<i>-", StringComparison.Ordinal))
                    {
                        if (!arr[1].StartsWith('-') && !arr[1].StartsWith("<i>-", StringComparison.Ordinal))
                        {
                            insertDash = false;
                        }
                    }

                    if (insertDash && removedInFirstLine && !removedInSecondLine && !removedFirstLineNotStart &&
                        !HtmlUtil.RemoveHtmlTags(arr[1], true).StartsWith("-"))
                    {
                        insertDash = false;
                    }
                }

                // arr came from SplitToLines, which accepts "\n", "\r" and "\r\n" alike, so on
                // Windows a text broken with a bare "\n" reached the Substring below with an index
                // of -1 and threw out of the whole Remove-text-for-HI run.
                if (insertDash && newText.Contains(Environment.NewLine))
                {
                    if ((indexOfDialogChar < 0 || indexOfDialogChar > 4) && !StartsWithDash(newText, 0))
                    {
                        var st = new StrippableText(newText, string.Empty, string.Empty);
                        newText = st.Pre + "- " + st.StrippedText + st.Post;
                    }

                    var indexOfNewLine = newText.IndexOf(Environment.NewLine, StringComparison.Ordinal);
                    var second = newText.Substring(indexOfNewLine).Trim();
                    indexOfDialogChar = second.IndexOf(" -", StringComparison.Ordinal);
                    if (indexOfDialogChar < 0 || indexOfDialogChar > 6)
                    {
                        indexOfDialogChar = second.IndexOf("- ", StringComparison.Ordinal);
                    }
                    if ((indexOfDialogChar < 0 || indexOfDialogChar > 6) && !StartsWithDash(second, 0))
                    {
                        var st = new StrippableText(second, string.Empty, string.Empty);
                        second = st.Pre + "- " + st.StrippedText + st.Post;
                        var firstLine = newText.Remove(indexOfNewLine);
                        newText = firstLine + Environment.NewLine + second;

                        if (firstLine.Length > 0 && HtmlUtil.RemoveHtmlTags(text, true).StartsWith('-') &&
                            !HtmlUtil.RemoveHtmlTags(newText, true).StartsWith('-'))
                        {
                            firstLine = HtmlUtil.RemoveHtmlTags(firstLine, true);
                            if (firstLine.Length > 0 && "!?.".Contains(firstLine[firstLine.Length - 1]))
                            {
                                newText = "- " + newText.Trim();
                            }
                        }
                    }
                }
            }
            else if (newText.Contains('-') && !newText.Contains(Environment.NewLine))
            {
                var st = new StrippableText(newText);
                if (st.Pre.Contains('-') && !st.Pre.Contains("--"))
                {
                    newText = st.Pre.RemoveChar('-') + st.StrippedText + st.Post;
                }
            }
            else if (removedInSecondLine && !removedInFirstLine && Utilities.GetNumberOfLines(newText) == 2)
            {
                var noTags = HtmlUtil.RemoveHtmlTags(newText, true).Trim();
                var insertDash = noTags.StartsWith('-') && Utilities.CountTagInText(noTags, '-') == 1;
                if (insertDash)
                {
                    if (newText.Contains(Environment.NewLine + "<i>"))
                    {
                        newText = newText.Replace(Environment.NewLine + "<i>", Environment.NewLine + "<i>- ");
                    }
                    else
                    {
                        newText = newText.Replace(Environment.NewLine, Environment.NewLine + "- ");
                    }
                }
            }
            else if (noOfNames == 2 && Utilities.GetNumberOfLines(newText) == 3 && Utilities.GetNumberOfLines(text) == 3)
            {
                var dialogHelper = new DialogSplitMerge { DialogStyle = Configuration.Settings.General.DialogStyle, TwoLetterLanguageCode = language };
                if (removedInFirstLine && removedInSecondLine)
                {
                    // a name was removed from the start of both of the first two lines,
                    // so this is a dialog no matter what the third line looks like
                    var arr = newText.SplitToLines();

                    if (!arr[0].Contains('-') && !arr[0].Contains(':'))
                    {
                        arr[0] = InsertStartDashInLine(arr[0]);
                    }

                    if (!arr[1].Contains('-') && !arr[1].Contains(':'))
                    {
                        arr[1] = InsertStartDashInLine(arr[1]);
                    }

                    newText = string.Join(Environment.NewLine, arr);
                }
                else if (dialogHelper.IsDialog(text.SplitToLines()))
                {
                    if (!removedInFirstLine && removedInSecondLine)
                    {
                        var arr = newText.SplitToLines();

                        if (!arr[1].Contains('-') && !arr[1].Contains(':'))
                        {
                            arr[1] = InsertStartDashInLine(arr[1]);
                        }

                        if (!arr[2].Contains('-') && !arr[2].Contains(':'))
                        {
                            arr[2] = InsertStartDashInLine(arr[2]);
                        }

                        newText = string.Join(Environment.NewLine, arr);
                    }
                    else if (removedInFirstLine && !removedInSecondLine)
                    {
                        var arr = newText.SplitToLines();

                        if (!arr[0].Contains('-') && !arr[0].Contains(':'))
                        {
                            arr[0] = InsertStartDashInLine(arr[0]);
                        }

                        if (!arr[2].Contains('-') && !arr[2].Contains(':'))
                        {
                            arr[2] = InsertStartDashInLine(arr[2]);
                        }

                        newText = string.Join(Environment.NewLine, arr);
                    }
                }
            }
            else if (noOfNames == 1 && Utilities.GetNumberOfLines(newText) == 3 && Utilities.GetNumberOfLines(text) == 3)
            {
                var dialogHelper = new DialogSplitMerge { DialogStyle = Configuration.Settings.General.DialogStyle, TwoLetterLanguageCode = language };
                if (dialogHelper.IsDialog(text.SplitToLines()))
                {
                    if (removedInFirstLine)
                    {
                        var arr = newText.SplitToLines();

                        if (!arr[0].Contains('-') && !arr[0].Contains(':'))
                        {
                            arr[0] = InsertStartDashInLine(arr[0]);
                        }

                        newText = string.Join(Environment.NewLine, arr);
                    }
                    else if (removedInSecondLine)
                    {
                        var arr = newText.SplitToLines();

                        if (!arr[1].Contains('-') && !arr[1].Contains(':'))
                        {
                            arr[1] = InsertStartDashInLine(arr[1]);
                        }

                        newText = string.Join(Environment.NewLine, arr);
                    }
                    else if (!removedInFirstLine && !removedInSecondLine)
                    {
                        var arr = newText.SplitToLines();

                        if (!arr[2].Contains('-') && !arr[2].Contains(':'))
                        {
                            arr[2] = InsertStartDashInLine(arr[2]);
                        }

                        newText = string.Join(Environment.NewLine, arr);
                    }
                }
            }
            if (text.Contains("<i>") && !newText.Contains("<i>") && newText.EndsWith("</i>", StringComparison.Ordinal))
            {
                newText = "<i>" + newText;
            }

            if (string.IsNullOrWhiteSpace(newText))
            {
                return string.Empty;
            }

            return preAssTag + newText;
        }

        /// <summary>
        /// True if the line is a speaker name on a line of its own, like the "UNA:" in
        /// "First officer's log." + "Stardate 2122.4." + "UNA:" - as opposed to a sentence
        /// that just happens to end in a colon, like "...to do three things:".
        /// </summary>
        private bool IsSpeakerNameLine(List<string> lines, int index)
        {
            if (index < 0 || index >= lines.Count)
            {
                return false;
            }

            var line = HtmlUtil.RemoveHtmlTags(lines[index], true).Trim();
            if (!line.EndsWith(':') || line.TrimEnd(':').Contains(':'))
            {
                return false;
            }

            var name = line.TrimEnd(':').TrimStart('-', ' ').Trim();
            if (name.Length == 0 || name.Length > 30)
            {
                return false;
            }

            if (!Utilities.IsAllUppercase(name) &&
                !(Settings.NameList != null && Settings.NameList.ContainsCaseInsensitive(name, out _)))
            {
                return false;
            }

            if (Utilities.CountTagInText(name, ' ') <= 1)
            {
                return true;
            }

            // a label of more than two words, like "MAN ON RADIO:", is easily confused with the tail
            // of a sentence - only take it when the line before it is a finished sentence, as the
            // sentence tail would be a continuation of it
            if (index == 0)
            {
                return true;
            }

            var previous = HtmlUtil.RemoveHtmlTags(lines[index - 1], true).TrimEnd().TrimEnd('"');

            return previous.Length > 0 && ".!?♪♫—".Contains(previous[previous.Length - 1]);
        }

        private static string InsertStartDashInLine(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return input;
            }

            var s = input.TrimStart();
            var pre = string.Empty;

            if (s.StartsWith('{') && s.IndexOf('}') > 0)
            {
                var idx = s.IndexOf('}');
                pre += s.Substring(0, idx + 1);
                s = s.Remove(0, idx + 1);
            }

            while (s.StartsWith('<') && s.IndexOf('>') > 0)
            {
                var idx = s.IndexOf('>');
                pre += s.Substring(0, idx + 1);
                s = s.Remove(0, idx + 1);
            }

            if (string.IsNullOrEmpty(s))
            {
                return input;
            }

            return pre + "- " + s;
        }

        private string RemovePartialBeforeColon(string line, int indexOfColon, string newText, int count, ref bool removedInFirstLine, ref bool removedInSecondLine, ref bool remove)
        {
            var lastIndexOfPeriod = line.Substring(0, indexOfColon).LastIndexOf("... ", StringComparison.Ordinal);
            if (lastIndexOfPeriod > 10)
            {
                var s = line.Substring(lastIndexOfPeriod, indexOfColon - lastIndexOfPeriod);
                s = s.Trim('.', '-', ' ', '!', '?', '"', '\'');
                if (IsHIDescription(s) || Settings.NameList != null && Settings.NameList.ContainsCaseInsensitive(s, out var _))
                {
                    var partialRemove = false;
                    if (Settings.RemoveTextBeforeColonOnlyUppercase)
                    {
                        if (Utilities.IsAllUppercase(s))
                        {
                            partialRemove = true;
                        }
                    }
                    else
                    {
                        partialRemove = true;
                    }

                    if (partialRemove)
                    {
                        var modifiedLine = line.Remove(lastIndexOfPeriod + 4, indexOfColon - lastIndexOfPeriod - 3);
                        var doubleSpaceAt = lastIndexOfPeriod + 3;
                        if (doubleSpaceAt + 1 < modifiedLine.Length && modifiedLine[doubleSpaceAt] == ' ' && modifiedLine[doubleSpaceAt + 1] == ' ')
                        {
                            modifiedLine = modifiedLine.Remove(lastIndexOfPeriod + 3, 1);
                        }

                        // Append to the accumulator, the way every other branch of RemoveColon
                        // does. Assigning replaced it, throwing away every line already
                        // processed - so removing "NAME:" on line 2 deleted line 1.
                        newText = (newText + Environment.NewLine + modifiedLine).Trim();

                        if (count == 0)
                        {
                            removedInFirstLine = true;
                        }
                        else if (count == 1)
                        {
                            removedInSecondLine = true;
                        }
                    }

                    remove = false;
                }
            }

            return newText;
        }

        private static bool IsMissingOpeningTag(string newText, string text, string opening, string closing)
        {
            return newText.EndsWith(closing, StringComparison.Ordinal) &&
                   text.StartsWith(opening, StringComparison.Ordinal) &&
                   !newText.StartsWith(opening, StringComparison.Ordinal) &&
                   Utilities.CountTagInText(newText, closing) > Utilities.CountTagInText(newText, opening);
        }

        private static bool SecondLineStartsWithDash(string text)
        {
            var i = text.IndexOf(Environment.NewLine, StringComparison.Ordinal);
            return i >= 0 && StartsWithDash(text, i + Environment.NewLine.Length);
        }

        // True for "-" and for "<i>-", "<font color="red">-" and so on.
        private static bool StartsWithDash(string text, int i)
        {
            while (i < text.Length && text[i] == '<')
            {
                var length = FormattingTagLength(text, i, out _, out _);
                if (length == 0)
                {
                    break;
                }

                i += length;
            }

            return i < text.Length && text[i] == '-';
        }

        // Let cue removal handle colons inside or immediately after a fullwidth
        // speaker label. Removing everything before the colon can discard dialogue.
        private static bool IsFullwidthCueColon(string line, int colon)
        {
            var start = line.IndexOf('（');
            while (start >= 0 && start < colon)
            {
                var end = FindMatchingEndTag(line, start, "（", "）");
                if (end < 0)
                {
                    break;
                }

                if (end >= colon - 1)
                {
                    return true;
                }

                start = line.IndexOf('（', end + 1);
            }

            return false;
        }

        private static bool IsInsideBrackets(string text, int targetIndex)
        {
            // <i>♪ (THE CAPITOLS: "COOL JERK") ♪</i>
            var index = text.LastIndexOf('(', targetIndex - 1) + 1;
            if (index > 0 && text.IndexOf(')', index) > targetIndex)
            {
                return true;
            }

            index = text.LastIndexOf('[', targetIndex - 1) + 1;
            if (index > 0 && text.IndexOf(']', index) > targetIndex)
            {
                return true;
            }

            return false;
        }

        private static bool ShouldRemoveNarrator(string pre, string language)
        {
#if NET8_0_OR_GREATER
            if (pre.Length > 30 || pre.AsSpan().IndexOfAny(NarratorSkipUrlOrListSearch) >= 0)
            {
                return false;
            }

            if (language == "en" && pre.Length > 15 && pre.AsSpan().IndexOfAny(NarratorSkipWordsSearch) >= 0)
            {
                return false;
            }

            // Okay! Narrator: Hello!
            return pre.AsSpan().IndexOfAny(NarratorSkipPunctuationSearch) < 0;
#else
            if (pre.Length > 30 || pre.IndexOfAny(NarratorSkipUrlOrList, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            if (language == "en" && pre.Length > 15 && pre.IndexOfAny(NarratorSkipWords, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            // Okay! Narrator: Hello!
            return pre.IndexOfAny(NarratorSkipPunctuation) < 0;
#endif
        }

        private static readonly char[] TrimStartNoiseChar = { '-', ' ' };

        public string RemoveTextFromHearImpaired(string input, string twoLetterIsoLanguageName)
        {
            return RemoveTextFromHearImpaired(input, null, -1, twoLetterIsoLanguageName);
        }

        public string RemoveTextFromHearImpaired(string inputWithoutUnicodeReplace, Subtitle subtitle, int index, string twoLetterIsoLanguageName)
        {
            if (StartsAndEndsWithHearImpairedTags(HtmlUtil.RemoveHtmlTags(inputWithoutUnicodeReplace, true).TrimStart(TrimStartNoiseChar)))
            {
                return string.Empty;
            }

            if (Settings.RemoveWhereContains && Settings.RemoveIfTextContains != null)
            {
                foreach (var removeIfTextContain in Settings.RemoveIfTextContains)
                {
                    if (inputWithoutUnicodeReplace.Contains(removeIfTextContain))
                    {
                        return string.Empty;
                    }
                }
            }

            // change unicode symbol U2010 with normal dash
            var input = inputWithoutUnicodeReplace.Replace("\u2010", "-");

            // dialogs marked with en/em dashes: all the dialog logic below only knows "-", so
            // swap the leading dashes for "- " and restore the original style at the end (#16726)
            input = ReplaceLeadingDialogDashes(input, out var dialogDash, out var dialogDashSpace);
            var originalAfterU2010Replace = input;

            var text = RemoveColon(input);
            var pre = " >-\"'‘`´♪¿¡.…—";
            var post = " -\"'`´♪.!?:…—";
            if (Settings.RemoveTextBetweenCustomTags &&
                !string.IsNullOrEmpty(Settings.CustomStart) && 
                !string.IsNullOrEmpty(Settings.CustomEnd))
            {
                // Stop edge trimming before either end of a marker like ♪♫.
                if (text.Contains(Settings.CustomStart))
                {
                    pre = pre.Replace(Settings.CustomStart.Substring(0, 1), string.Empty);
                }

                if (text.Contains(Settings.CustomEnd))
                {
                    post = post.Replace(Settings.CustomEnd.Substring(Settings.CustomEnd.Length - 1), string.Empty);
                }
            }

            // fix empty ending dialog line "-"
            var inputLines = text.SplitToLines();
            if (inputLines.Count == 2)
            {
                if (inputLines[0].HasSentenceEnding() && inputLines[1] == "-")
                {
                    text = inputLines[0].TrimStart('-').TrimStart();
                }
            }
            else if (inputLines.Count == 3)
            {
                if (inputLines[1].HasSentenceEnding() && inputLines[2] == "-")
                {
                    text = inputLines[0] + Environment.NewLine + inputLines[1];
                }
            }

            StrippableText StripEdges(string value)
            {
                var stripped = new StrippableText(value, pre, post);
                if (Settings.RemoveTextBetweenCustomTags && stripped.Pre.Contains('<'))
                {
                    // A quoted '>' can leave part of a font attribute in the text
                    // to be searched. Keep the complete tag outside the cue scan.
                    var font = stripped.Pre.LastIndexOf("<font", StringComparison.OrdinalIgnoreCase);
                    var end = font < 0 ? -1 : FindFontTagEnd(value, font + "<font".Length);
                    if (end >= stripped.Pre.Length)
                    {
                        stripped = new StrippableText(value.Substring(end + 1), pre, post);
                        stripped.Pre = value.Substring(0, end + 1) + stripped.Pre;
                    }
                }

                // Keep a trailing speaker separator with its cue so the second
                // RemoveColon pass cannot mistake the remaining dialogue for a name.
                if (Settings.RemoveTextBetweenParentheses && stripped.Post.StartsWith(':') && stripped.StrippedText.EndsWith('）'))
                {
                    stripped.StrippedText += ":";
                    stripped.Post = stripped.Post.Substring(1);
                }

                return stripped;
            }

            var st = StripEdges(text);
            var sb = new StringBuilder();
            var parts = st.StrippedText.Trim().SplitToLines();
            var keepCustomLines = false;
            if (parts.Count > 1 && !Settings.OnlyIfInSeparateLine && Settings.RemoveTextBetweenCustomTags &&
                !string.IsNullOrEmpty(Settings.CustomStart) && Settings.CustomStart != "?" &&
                Settings.CustomStart == Settings.CustomEnd && st.StrippedText.Contains(Settings.CustomStart))
            {
                keepCustomLines = JoinWrappedCustomCues(parts, Settings.CustomStart, st.Post.Contains('?'));
            }

            StringBuilder pendingTags = null;
            var lineNumber = 0;
            var removedDialogInFirstLine = false;
            var noOfNamesRemoved = 0;
            var noOfNamesRemovedNotInLineOne = 0;
            foreach (var s in parts)
            {
                var stSub = StripEdges(s);
                var strippedText = stSub.StrippedText;
                if (lineNumber == parts.Count - 1 && (st.Post.Contains('?') || stSub.Post.Contains('?')))
                {
                    strippedText += "?";
                }

                if (!StartsAndEndsWithHearImpairedTags(strippedText))
                {
                    if (pendingTags != null && pendingTags.Length > 0)
                    {
                        // Closing tags belong to the preceding dialogue line, opening
                        // tags to this one. Drop spans enclosing only removed sounds.
                        var tags = RemoveEmptyFormattingTags(pendingTags.ToString());
                        var split = LeadingClosingTagsLength(tags);
                        if (split > 0)
                        {
                            sb.Insert(sb.Length - Environment.NewLine.Length, tags.Substring(0, split));
                        }

                        sb.Append(tags, split, tags.Length - split);
                        pendingTags.Clear();
                    }

                    if (removedDialogInFirstLine && stSub.Pre.Contains("- "))
                    {
                        stSub.Pre = stSub.Pre.Replace("- ", string.Empty);
                    }

                    var newText = stSub.StrippedText;

                    newText = RemoveHearImpairedTags(newText);
                    if (newText.IsOnlyControlCharactersOrWhiteSpace())
                    {
                        newText = string.Empty;
                    }

                    if (stSub.StrippedText.Length - newText.Length > 2)
                    {
                        var removedText = GetRemovedString(stSub.StrippedText, newText);
                        if (!IsHIDescription(removedText))
                        {
                            noOfNamesRemoved++;
                            if (lineNumber > 0)
                            {
                                noOfNamesRemovedNotInLineOne++;
                            }
                        }
                    }

                    if (stSub.Pre == "<i>- " && newText.StartsWith("</i>", StringComparison.Ordinal))
                    {
                        sb.AppendLine("- " + newText.Remove(0, 4).Trim() + stSub.Post);
                    }
                    else
                    {
                        sb.AppendLine(stSub.Pre + newText + stSub.Post);
                    }
                }
                else
                {
                    if (!IsHIDescription(stSub.StrippedText))
                    {
                        noOfNamesRemoved++;
                        if (lineNumber > 0)
                        {
                            noOfNamesRemovedNotInLineOne++;
                        }
                    }

                    if (lineNumber == 0)
                    {
                        if (st.Pre.Contains("- "))
                        {
                            st.Pre = st.Pre.Replace("- ", string.Empty);
                            removedDialogInFirstLine = true;
                        }
                        else if (st.Pre == "-")
                        {
                            st.Pre = string.Empty;
                            removedDialogInFirstLine = true;
                        }
                    }

                    // A formatting span can cross any number of removed lines.
                    if (s.Contains('<'))
                    {
                        pendingTags ??= new StringBuilder();
                        AppendFormattingTags(pendingTags, s);
                        if (sb.Length == 0)
                        {
                            st.Pre += pendingTags.ToString();
                            pendingTags.Clear();
                        }
                    }

                    if (lineNumber == parts.Count - 1)
                    {
                        if (st.Post.Replace("♪", string.Empty).Replace("♫", string.Empty).Trim().Length == 0)
                        {
                            st.Post = string.Empty;
                        }
                    }
                }
                lineNumber++;
            }

            if (pendingTags != null && pendingTags.Length > 0)
            {
                st.Post = pendingTags.ToString() + st.Post;
            }

            if (st.Post.StartsWith('♪') || st.Post.StartsWith('♫'))
            {
                st.Post = " " + st.Post;
            }
            text = st.Pre + sb.ToString().Trim() + st.Post;

            text = text.Replace("  ", " ").Trim();
            text = RemoveEmptyFormattingTags(text);
            text = text.Replace("  ", " ").Trim();
            text = RemoveColon(text);
            text = RemoveLineIfAllUppercase(text);
            text = keepCustomLines
                ? string.Join(Environment.NewLine, text.SplitToLines().Select(RemoveHearingImpairedTagsInsideLine))
                : RemoveHearingImpairedTagsInsideLine(text);
            // Interjection removal needs a list; the caller supplies one via ReloadInterjection.
            // Without this guard a caller that enables the setting but never loads a list
            // dereferenced null inside RemoveInterjection.
            if (Settings.RemoveInterjections && _interjections != null)
            {
                text = RemoveInterjections(text, originalAfterU2010Replace);
            }

            st = StripEdges(text);
            text = st.StrippedText;
            if (!keepCustomLines && StartsAndEndsWithHearImpairedTags(text))
            {
                text = RemoveStartEndTags(text);
            }

            text = keepCustomLines ? RemoveCuePairs(text, includeCustom: false) : RemoveHearImpairedTags(text);

            // A style can have covered nothing but a removed cue. Drop it before the dialog
            // checks below, or its empty line gets a dash.
            var withEdges = st.Pre + text + st.Post;
            var withoutEmptyTags = RemoveEmptyFormattingTags(withEdges);
            if (withoutEmptyTags != withEdges)
            {
                st = StripEdges(withoutEmptyTags.Trim());
                text = st.StrippedText;
            }

            // Reflow two sentences after speaker removal, but preserve lines
            // deliberately kept separate around an inline custom cue.
            if (!keepCustomLines && noOfNamesRemoved >= 1 && Utilities.GetNumberOfLines(text) == 3)
            {
                var splitChars = new[] { '.', '?', '!' };
                var splitParts = HtmlUtil.RemoveHtmlTags(text).RemoveChar(' ').Split(splitChars, StringSplitOptions.RemoveEmptyEntries);
                if (splitParts.Length == 2)
                {
                    var temp = new StrippableText(text);
                    temp.StrippedText = temp.StrippedText.Replace(Environment.NewLine, " ");
                    var splitIndex = temp.StrippedText.LastIndexOfAny(splitChars);
                    if (splitIndex > 0)
                    {
                        // trim around the split: joining the lines left " - Do you..." with a
                        // leading space, so the dialog check below missed the dash and added a
                        // second one: "- - Do you..." (#17602)
                        text = temp.Pre +
                               temp.StrippedText.Substring(0, splitIndex + 1).TrimEnd() +
                               Environment.NewLine +
                               temp.StrippedText.Substring(splitIndex + 1).TrimStart() +
                               temp.Post;
                    }
                }
            }

            if (!text.StartsWith('-') && noOfNamesRemoved >= 1 && Utilities.GetNumberOfLines(text) == 2)
            {
                if (input.Contains("-") || noOfNamesRemoved > 1)
                {
                    var lines = text.SplitToLines();
                    var part0 = lines[0].Trim().Replace("</i>", string.Empty).Trim();
                    if (!part0.EndsWith(',') && (!part0.EndsWith('-') || noOfNamesRemovedNotInLineOne > 0))
                    {
                        if (part0.Length > 0 && ".?!".Contains(part0[part0.Length - 1]))
                        {
                            if (noOfNamesRemovedNotInLineOne > 0)
                            {
                                if (!st.Pre.Contains('-') && !text.Contains(Environment.NewLine + "-"))
                                {
                                    text = "- " + text;
                                    if (!SecondLineStartsWithDash(text))
                                    {
                                        text = text.Replace(Environment.NewLine, Environment.NewLine + "- ");
                                    }
                                }
                                if (!SecondLineStartsWithDash(text))
                                {
                                    text = text.Replace(Environment.NewLine, Environment.NewLine + "- ");
                                }
                            }
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(text) || (st.Pre.Contains('♪') || st.Post.Contains('♪')))
            {
                text = st.Pre + text + st.Post;
            }

            if ((input.TrimStart().StartsWith('-') || input.TrimStart().StartsWith("<i>-", StringComparison.Ordinal)) &&
                text != null && !text.Contains(Environment.NewLine) &&
                (input.Contains(Environment.NewLine + "-") ||
                 input.Contains(Environment.NewLine + " - ") ||
                 input.Contains(Environment.NewLine + "<i>-") ||
                 input.Contains(Environment.NewLine + "<i> - ")))
            {
                if (text.StartsWith("<i>-", StringComparison.Ordinal))
                {
                    text = "<i>" + text.Remove(0, 4).Trim();
                }
                else
                {
                    text = text.TrimStart().TrimStart('-').TrimStart();
                }
            }
            if (input.TrimStart().StartsWith('-') && !input.TrimStart().StartsWith("--", StringComparison.Ordinal) &&
                text != null && !text.Contains(Environment.NewLine) &&
                (input.Contains(Environment.NewLine + "-") && !input.Contains(Environment.NewLine + "--") ||
                 input.Contains(Environment.NewLine + " - ") ||
                 input.Contains(Environment.NewLine + "<i>- ") ||
                 input.Contains(Environment.NewLine + "<i> - ")))
            {
                text = text.TrimStart().TrimStart('-').TrimStart();
            }

            if (input.TrimStart().StartsWith("<i>- ", StringComparison.Ordinal) &&
                text != null && text.StartsWith("<i>- ", StringComparison.Ordinal) && !text.Contains(Environment.NewLine) &&
                (input.Contains(Environment.NewLine + "- ") ||
                 input.Contains(Environment.NewLine + " - ") ||
                 input.Contains(Environment.NewLine + "<i>- ") ||
                 input.Contains(Environment.NewLine + "<i> - ")))
            {
                text = text.Remove(3, 2);
            }

            if (text != null && !text.Contains(Environment.NewLine) &&
                (input.Contains(':') && !text.Contains(':') ||
                 input.Contains('[') && !text.Contains('[') ||
                 input.Contains('(') && !text.Contains('(') ||
                 input.Contains('（') && !text.Contains('（') ||
                 input.Contains('{') && !text.Contains('{')) &&
                (input.Contains(Environment.NewLine + "- ") ||
                 input.Contains(Environment.NewLine + " - ") ||
                 input.Contains(Environment.NewLine + "<i>- ") ||
                 input.Contains(Environment.NewLine + "<i> - ")))
            {
                text = text.TrimStart().TrimStart('-').TrimStart();
            }

            var removeText = "<i>- </i>" + Environment.NewLine + "-";
            if (text.StartsWith(removeText, StringComparison.Ordinal))
            {
                text = text.Remove(0, removeText.Length).TrimStart(' ');
            }

            removeText = "<i>-</i>" + Environment.NewLine + "-";
            if (text.StartsWith(removeText, StringComparison.Ordinal))
            {
                text = text.Remove(0, removeText.Length).TrimStart(' ');
            }

            removeText = "<i>-</i>" + Environment.NewLine + "<i>-";
            if (text.StartsWith(removeText, StringComparison.Ordinal))
            {
                text = "<i>" + text.Remove(0, removeText.Length).TrimStart(' ');
            }

            removeText = "<i>- </i>" + Environment.NewLine + "<i>-";
            if (text.StartsWith(removeText, StringComparison.Ordinal))
            {
                text = "<i>" + text.Remove(0, removeText.Length).TrimStart(' ');
            }

            // Collapsing double spaces and trimming above is a side effect of rebuilding the text,
            // not an HI fix. A file that centers its lines with leading spaces came out of the
            // rebuild "changed" on every line, which woke the dash fixer below and stripped or
            // added dialog dashes with no option selected (#15157).
            var whiteSpaceOnlyChange = IsWhiteSpaceOnlyChange(originalAfterU2010Replace, text);
            if (input != text && !whiteSpaceOnlyChange)
            {
                // insert spaces before "-"
                text = text.Replace(Environment.NewLine + "- <i>", Environment.NewLine + "<i>- ");
                text = text.Replace(Environment.NewLine + "-<i>", Environment.NewLine + "<i>- ");
                if (text.Length > 2 && text[0] == '-' && text[1] != ' ' && text[1] != '-')
                {
                    text = text.Insert(1, " ");
                }

                // remove/fix dashes
                if (subtitle != null && index >= 0)
                {
                    text = Helper.FixHyphensRemoveForSingleLine(subtitle, text, index);
                }
                var dialogHelper = new DialogSplitMerge { DialogStyle = Configuration.Settings.General.DialogStyle, ContinuationStyle = Configuration.Settings.General.ContinuationStyle };
                if (subtitle != null && index >= 0)
                {
                    var prev = subtitle.GetParagraphOrDefault(index - 1);
                    text = dialogHelper.FixDashesAndSpaces(text, subtitle.Paragraphs[index], prev);
                }
                else
                {
                    text = dialogHelper.FixDashesAndSpaces(text);
                }
            }

            text = text.Trim();

            if (Settings.RemoveIfOnlyMusicSymbols)
            {
                if (HtmlUtil.RemoveHtmlTags(text, true).IsOnlyCharsOrWhiteSpace(MusicSymbols))
                {
                    return string.Empty;
                }
            }

            // keep U2010 dashes (and the original white space) if no changes
            if (originalAfterU2010Replace == text || whiteSpaceOnlyChange)
            {
                return inputWithoutUnicodeReplace;
            }

            if (dialogDash != '\0')
            {
                text = RestoreLeadingDialogDashes(text, dialogDash, dialogDashSpace);
            }

            if (inputWithoutUnicodeReplace.Contains("\u2010") && !inputWithoutUnicodeReplace.Contains("-"))
            {
                text = text.Replace("-", "\u2010"); // try to keep original dashes
            }

            return text.Trim();
        }

        private const char EnDash = '\u2013';
        private const char EmDash = '\u2014';

        /// <summary>
        /// Index of the first char of a line after leading white space, html tags and ASSA tags.
        /// </summary>
        private static int IndexOfLineContentStart(string line)
        {
            var i = 0;
            while (i < line.Length)
            {
                var c = line[i];
                if (c == ' ' || c == '\t')
                {
                    i++;
                }
                else if (c == '<' || c == '{')
                {
                    var end = line.IndexOf(c == '<' ? '>' : '}', i + 1);
                    if (end < 0)
                    {
                        break;
                    }

                    i = end + 1;
                }
                else
                {
                    break;
                }
            }

            return i;
        }

        /// <summary>
        /// When the lines of a text use en or em dashes (and no hyphens) as dialog dashes,
        /// replace those leading dashes with "- ". The dash used and whether it was followed
        /// by a space are returned so <see cref="RestoreLeadingDialogDashes"/> can undo it.
        /// </summary>
        public static string ReplaceLeadingDialogDashes(string text, out char dash, out bool spaceAfter)
        {
            dash = '\0';
            spaceAfter = true;
            if (text.IndexOf(EnDash) < 0 && text.IndexOf(EmDash) < 0)
            {
                return text;
            }

            var lines = text.SplitToLines();
            if (lines.Count < 2)
            {
                return text; // a single line dash is not a dialog
            }

            var dashIndices = new int[lines.Count];
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var idx = IndexOfLineContentStart(line);
                dashIndices[i] = -1;
                if (idx >= line.Length)
                {
                    continue;
                }

                var c = line[idx];
                if (c == '-')
                {
                    return text; // hyphen dialog dashes, leave everything as is
                }

                if (c != EnDash && c != EmDash)
                {
                    continue;
                }

                var next = idx + 1 < line.Length ? line[idx + 1] : '\0';
                if (next == c || next == '-')
                {
                    continue; // "––" or "—-" is not a dialog dash
                }

                if (dash == '\0')
                {
                    dash = c;
                    spaceAfter = next == ' ';
                }
                else if (dash != c)
                {
                    dash = '\0';
                    return text; // mixed dash types
                }

                dashIndices[i] = idx;
            }

            if (dash == '\0')
            {
                return text;
            }

            var sb = new StringBuilder(text.Length + lines.Count);
            for (var i = 0; i < lines.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(Environment.NewLine);
                }

                var line = lines[i];
                var idx = dashIndices[i];
                if (idx < 0)
                {
                    sb.Append(line);
                    continue;
                }

                var rest = line.Substring(idx + 1).TrimStart(' ');
                sb.Append(line, 0, idx).Append("- ").Append(rest);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Turn leading "-" dialog dashes back into the dash style found by
        /// <see cref="ReplaceLeadingDialogDashes"/>.
        /// </summary>
        public static string RestoreLeadingDialogDashes(string text, char dash, bool spaceAfter)
        {
            var lines = text.SplitToLines();
            var changed = false;
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var idx = IndexOfLineContentStart(line);
                if (idx >= line.Length || line[idx] != '-' || (idx + 1 < line.Length && line[idx + 1] == '-'))
                {
                    continue;
                }

                var rest = line.Substring(idx + 1).TrimStart(' ');
                lines[i] = line.Substring(0, idx) + dash + (spaceAfter && rest.Length > 0 ? " " : string.Empty) + rest;
                changed = true;
            }

            return changed ? string.Join(Environment.NewLine, lines) : text;
        }

        /// <summary>
        /// True when the two texts differ only in white space: padding, double spaces, trailing
        /// blanks or line break style.
        /// </summary>
        internal static bool IsWhiteSpaceOnlyChange(string before, string after)
        {
            var i = 0;
            var j = 0;
            while (true)
            {
                while (i < before.Length && char.IsWhiteSpace(before[i]))
                {
                    i++;
                }

                while (j < after.Length && char.IsWhiteSpace(after[j]))
                {
                    j++;
                }

                if (i >= before.Length || j >= after.Length)
                {
                    return i >= before.Length && j >= after.Length;
                }

                if (before[i] != after[j])
                {
                    return false;
                }

                i++;
                j++;
            }
        }

        // Recognize the paired styles stripped from the paragraph edges by StrippableText.
        private static int FormattingTagLength(string text, int start, out char style, out bool closing)
        {
            var rest = text.AsSpan(start);
            closing = rest.Length > 1 && rest[1] == '/';
            var name = closing ? 2 : 1;
            style = rest.Length > name ? char.ToLowerInvariant(rest[name]) : '\0';
            if (style == 'i' || style == 'b' || style == 'u')
            {
                return rest.Length > name + 1 && rest[name + 1] == '>' ? name + 2 : 0;
            }

            if (closing)
            {
                return rest.StartsWith("</font>", StringComparison.OrdinalIgnoreCase) ? "</font>".Length : 0;
            }

            if (rest.StartsWith("<font", StringComparison.OrdinalIgnoreCase))
            {
                var end = FindFontTagEnd(text, start + "<font".Length);
                return end < 0 ? 0 : end - start + 1;
            }

            return 0;
        }

        /// <summary>
        /// Formatting tags opened in the removed text and closed after it, in
        /// <paramref name="content"/> or in the lines from <paramref name="nextLine"/> on. Closing
        /// tags at the start of <paramref name="content"/> that only covered the removed text are cut.
        /// </summary>
        private static string GetTagsStillOpen(string removed, ref string content, List<string> lines, int nextLine)
        {
            if (removed.IndexOf('<') < 0)
            {
                return string.Empty;
            }

            var open = new List<(string Tag, char Style)>();
            for (var i = removed.IndexOf('<'); i >= 0; i = removed.IndexOf('<', i + 1))
            {
                var length = FormattingTagLength(removed, i, out var style, out var closing);
                if (length == 0)
                {
                    continue;
                }

                if (!closing)
                {
                    open.Add((removed.Substring(i, length), style));
                }
                else
                {
                    var match = open.FindLastIndex(p => p.Style == style);
                    if (match >= 0)
                    {
                        open.RemoveAt(match);
                    }
                }

                i += length - 1;
            }

            while (open.Count > 0 && content.StartsWith('<'))
            {
                var length = FormattingTagLength(content, 0, out var style, out var closing);
                var match = length > 0 && closing ? open.FindLastIndex(p => p.Style == style) : -1;
                if (match < 0)
                {
                    break;
                }

                open.RemoveAt(match);
                content = content.Substring(length).TrimStart();
            }

            if (open.Count == 0)
            {
                return string.Empty;
            }

            // Keep only the tags that are closed later, innermost first.
            var kept = new bool[open.Count];
            var openedLater = new List<char>();
            for (var line = nextLine - 1; line < lines.Count; line++)
            {
                var s = line == nextLine - 1 ? content : lines[line];
                for (var i = s.IndexOf('<'); i >= 0; i = s.IndexOf('<', i + 1))
                {
                    var length = FormattingTagLength(s, i, out var style, out var closing);
                    if (length == 0)
                    {
                        continue;
                    }

                    if (!closing)
                    {
                        openedLater.Add(style);
                    }
                    else
                    {
                        var later = openedLater.LastIndexOf(style);
                        if (later >= 0)
                        {
                            openedLater.RemoveAt(later);
                        }
                        else
                        {
                            for (var k = open.Count - 1; k >= 0; k--)
                            {
                                if (!kept[k] && open[k].Style == style)
                                {
                                    kept[k] = true;
                                    break;
                                }
                            }
                        }
                    }

                    i += length - 1;
                }
            }

            return string.Concat(open.Where((_, index) => kept[index]).Select(p => p.Tag));
        }

        private static void AppendFormattingTags(StringBuilder result, string line)
        {
            for (var i = line.IndexOf('<'); i >= 0; i = line.IndexOf('<', i + 1))
            {
                var length = FormattingTagLength(line, i, out _, out _);
                if (length > 0)
                {
                    result.Append(line, i, length);
                    i += length - 1;
                }
            }
        }

        private static string RemoveEmptyFormattingTags(string text)
        {
            var first = text.IndexOf('<');
            if (first < 0)
            {
                return text;
            }

            var result = new StringBuilder(text.Length);
            result.Append(text, 0, first);
            var pending = new Stack<(int Start, int Length, char Style)>();
            var removed = 0;
            for (var i = first; i < text.Length; i++)
            {
                if (text[i] == '<')
                {
                    var length = FormattingTagLength(text, i, out var style, out var closing);
                    if (length > 0 && !closing)
                    {
                        pending.Push((result.Length, length, style));
                        result.Append(text, i, length);
                        i += length - 1;
                        continue;
                    }

                    if (length > 0 && pending.Count > 0 && pending.Peek().Style == style)
                    {
                        // Remove only the opening tag. Its whitespace is already in the output.
                        var tag = pending.Pop();
                        result.Remove(tag.Start, tag.Length);
                        removed++;
                        i += length - 1;
                        continue;
                    }
                }

                // Any real content makes every enclosing style non-empty.
                if (!char.IsWhiteSpace(text[i]))
                {
                    pending.Clear();
                }

                result.Append(text[i]);
            }

            if (removed == 0)
            {
                return text;
            }

            // Adjacent empty tags can leave a run of spaces. Keep the existing
            // limit of one space-reduction pass per removal.
            text = result.ToString();
            while (removed-- > 0 && text.Contains("  "))
            {
                text = text.Replace("  ", " ");
            }

            return text;
        }

        private static int FindFontTagEnd(string text, int start)
        {
            bool IsBoundary(int index) => index < text.Length && (text[index] == '>' || char.IsWhiteSpace(text[index]));

            if (!IsBoundary(start))
            {
                return -1;
            }

            for (var i = start; i < text.Length; i++)
            {
                switch (text[i])
                {
                    case '>':
                        return i;
                    case '<':
                        return -1; // A new tag starts before this one closes.
                    case '"':
                    case '\'':
                        // An apostrophe in an unquoted value must not pair with a later tag.
                        if (!text.AsSpan(start, i - start).TrimEnd().EndsWith("=".AsSpan()))
                        {
                            return -1;
                        }

                        // Skip quoted attribute values, including literal '<' and '>'.
                        i = text.IndexOf(text[i], i + 1);
                        if (i < 0 || !IsBoundary(i + 1))
                        {
                            return -1;
                        }
                        break;
                }
            }

            return -1;
        }

        private void AddWarning()
        {
            if (Warnings != null && WarningIndex >= 0)
            {
                Warnings.Add(WarningIndex);
            }
        }

        private static readonly HashSet<string> HiDescriptionWords = new HashSet<string>(new[]
        {
            "breathes",
            "breathes deeply",
            "cackles",
            "cheers",
            "chitters",
            "chuckles",
            "clears throat",
            "exclaims",
            "exhales",
            "explosion",
            "gasps",
            "groans",
            "growls",
            "grunts",
            "laughs",
            "noise",
            "roars",
            "scoff",
            "screeches",
            "shouts",
            "shrieks",
            "sigh",
            "sighs",
            "snores",
            "stammers",
            "stutters",
            "thuds",
            "trumpets",
            "whisper",
            "whispers",
            "whistles",
        });

        private bool IsHIDescription(string text)
        {
            text = text.Trim(' ', '(', ')', '[', ']', '?', '{', '}').ToLowerInvariant();
            if (text.Trim().Replace("mr. ", string.Empty).Replace("mrs. ", string.Empty).Replace("dr. ", string.Empty).Contains(' '))
            {
                AddWarning();
            }

            return (HiDescriptionWords.Contains(text) ||
                    text.StartsWith("engine ", StringComparison.Ordinal) ||
                    text.EndsWith("on tv", StringComparison.Ordinal) ||
                    text.EndsWith("shatters", StringComparison.Ordinal) ||
                    text.EndsWith("ing", StringComparison.Ordinal));
        }

        private static string GetRemovedString(string oldText, string newText)
        {
            oldText = oldText.ToLowerInvariant();
            newText = newText.ToLowerInvariant();

            var start = oldText.IndexOf(newText, StringComparison.Ordinal);
            string result;
            if (start > 0)
            {
                result = oldText.Substring(0, oldText.Length - newText.Length);
            }
            else
            {
                result = oldText.Substring(newText.Length);
            }

            return result.Trim(' ', '(', ')', '[', ']', '?', '{', '}');
        }

        // In "*music\nplaying* Hello. *door\nshuts*" the stars around Hello
        // close one cue and open another. The per-line pass would delete Hello.
        private bool JoinWrappedCustomCues(List<string> original, string marker, bool trailingQuestion)
        {
            // A note in an enabled cue like [music followed by ♪] belongs to
            // that cue. Work with line indices so the separator width never matters.
            var joinNext = new bool[original.Count];
            if (Settings.RemoveTextBetweenSquares)
            {
                MarkWrappedCues(original, joinNext, '[', ']', marker);
            }
            if (Settings.RemoveTextBetweenBrackets)
            {
                MarkWrappedCues(original, joinNext, '{', '}', marker);
            }
            if (Settings.RemoveTextBetweenParentheses)
            {
                MarkWrappedCues(original, joinNext, '(', ')', marker);
                MarkWrappedCues(original, joinNext, '（', '）', marker);
            }

            var visible = new List<string>(original.Count);
            var firstLine = new List<int>(original.Count + 1);
            var boundaries = new List<int>();
            for (var i = 0; i < original.Count; i++)
            {
                var start = i;
                while (joinNext[i])
                {
                    i++;
                }

                firstLine.Add(start);
                var line = start == i ? original[i] : string.Join(" ", original.GetRange(start, i - start + 1));
                line = RemoveCuePairs(line, includeCustom: false);
                if (CountCueMarkers(line, marker) % 2 != 0)
                {
                    boundaries.Add(visible.Count);
                }

                visible.Add(line);
            }

            firstLine.Add(original.Count);

            if (boundaries.Count < 2)
            {
                return false;
            }

            // Do not guess which marker is missing. A single opener on its
            // own final line may safely be left out of the preceding pairs.
            if (boundaries.Count % 2 != 0)
            {
                var last = WithoutFormattingTags(visible[^1]);
                var opener = last.IndexOf(marker, StringComparison.Ordinal);
                if (opener < 0 || last.Substring(0, opener).TrimStart(TrimStartNoiseChar).Length > 0 ||
                    Utilities.CountTagInText(last, marker) != 1)
                {
                    return false;
                }

                boundaries.RemoveAt(boundaries.Count - 1);
            }

            if (Settings.RemoveTextBetweenQuestionMarks)
            {
                var length = boundaries[^1] + 1;
                var cues = WithoutFormattingTags(string.Join(" ", visible.Take(length)));
                if (AmbiguousQuestionCue(length == visible.Count && trailingQuestion ? cues + "?" : cues, marker))
                {
                    return false;
                }
            }

            var keepCustomLines = false;
            var pairs = new List<(int First, int Count, bool Shared)>();
            // Each pair of lines with an odd marker count encloses line
            // breaks inside cues. Work backwards to keep the indices valid.
            for (var i = boundaries.Count - 1; i > 0; i -= 2)
            {
                var start = boundaries[i - 1];
                var end = boundaries[i];
                var loneStart = IsMarkerOnly(visible[start], marker);
                var loneEnd = IsMarkerOnly(visible[end], marker);
                var framedByNotes = loneStart && loneEnd && marker.All(MusicNotes.Contains);
                var layout = CueLayout.Undetermined;
                for (var j = start + 1; j <= end; j++)
                {
                    var current = ClassifyCueLine(visible[j], marker, loneStart || loneEnd, framedByNotes);
                    if (current == CueLayout.Wrapped)
                    {
                        layout = current;
                        break;
                    }

                    if (current == CueLayout.Inline && j < end)
                    {
                        layout = current;
                    }
                }

                if (layout == CueLayout.Inline)
                {
                    // Pairing the remaining outside markers on a later pass
                    // would swallow the dialogue around this inline cue.
                    keepCustomLines = true;
                }
                else
                {
                    pairs.Add((firstLine[start], firstLine[end + 1] - firstLine[start], layout == CueLayout.Wrapped));
                }
            }

            // When the final pass must stay on individual lines, handle other
            // wrapped cues here too. The ranges are in reverse line order.
            foreach (var pair in pairs)
            {
                if (pair.Shared || keepCustomLines)
                {
                    original[pair.First] = string.Join(" ", original.GetRange(pair.First, pair.Count));
                    original.RemoveRange(pair.First + 1, pair.Count - 1);
                }
            }

            return keepCustomLines;
        }

        private static void MarkWrappedCues(List<string> lines, bool[] joinNext, char open, char close, string marker)
        {
            var depth = 0;
            var start = 0;
            var containsMarker = false;
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                for (var j = 0; j < line.Length; j++)
                {
                    var length = line[j] == '<' ? FormattingTagLength(line, j, out _, out _) : 0;
                    if (length > 0)
                    {
                        j += length - 1;
                    }
                    else if (line[j] == open)
                    {
                        if (depth++ == 0)
                        {
                            start = i;
                            containsMarker = false;
                        }
                    }
                    else if (line[j] == close && depth > 0)
                    {
                        if (--depth == 0 && containsMarker)
                        {
                            for (var k = start; k < i; k++)
                            {
                                joinNext[k] = true;
                            }
                        }
                    }
                    else if (depth > 0 && StartsWithAt(line, j, marker))
                    {
                        containsMarker = true;
                    }
                }
            }
        }

        private static bool AmbiguousQuestionCue(string text, string marker)
        {
            // Inspect each possible opener. The first '?' in "Ready ? ?♪ rain?"
            // is punctuation and must not consume the second one.
            for (var start = text.IndexOf('?'); start >= 0; start = text.IndexOf('?', start + 1))
            {
                if (start > 0 && char.IsLetterOrDigit(text[start - 1]))
                {
                    continue;
                }

                var end = text.IndexOf('?', start + 1);
                if (end < 0)
                {
                    break;
                }

                if (Utilities.CountTagInText(text.Substring(start + 1, end - start - 1), marker) % 2 != 0)
                {
                    return true;
                }
            }

            return false;
        }

        private enum CueLayout { Undetermined, Inline, Wrapped }

        // Two markers on a line can enclose a sound ("Well, *door* come on")
        // or dialogue ("playing* Hello. *knock..."). Inspect the spaces next
        // to the markers, ignoring HTML and ASS overrides in the visible text.
        private static CueLayout ClassifyCueLine(string line, string marker, bool loneMarker, bool framedByNotes)
        {
            var first = IndexOfCueMarker(line, marker, 0);
            if (first <= 0)
            {
                return CueLayout.Undetermined;
            }

            var from = first + marker.Length;
            var second = IndexOfCueMarker(line, marker, from);
            if (second <= from)
            {
                return CueLayout.Undetermined;
            }

            var prefix = WithoutFormattingTags(line.Substring(0, first));
            var between = WithoutFormattingTags(line.Substring(from, second - from));
            var before = prefix.TrimEnd();
            if (before.TrimStart(TrimStartNoiseChar).Length == 0 || between.All(IsCueSeparator))
            {
                return CueLayout.Undetermined;
            }

            // In "wind *</i> Hello. <i>* rain" the style ends with the first sound.
            if (line[from] == '<' && FormattingTagLength(line, from, out _, out var closing) > 0 && closing)
            {
                return CueLayout.Wrapped;
            }

            // In "Well, * door * come on" the comma continues the dialogue.
            // In "wind!* Hello. * rain" the sentence is between the markers.
            var spaceBefore = char.IsWhiteSpace(prefix[^1]);
            var suffix = WithoutFormattingTags(line.Substring(second + marker.Length));
            var separatedAfter = suffix.Length == 0 || char.IsWhiteSpace(suffix[0]) || char.IsPunctuation(suffix[0]);
            var continuation = char.IsPunctuation(before[^1]) && !before.HasSentenceEnding() && before[^1] != '！';
            var separated = spaceBefore && separatedAfter;
            if (suffix.Length > 0 && (spaceBefore || separatedAfter))
            {
                // Standalone notes can frame a line with a punctuated inline
                // sound ("Hello ♪ door! ♪ come on"). Keep the surrounding words.
                if (framedByNotes && separated)
                {
                    return CueLayout.Inline;
                }

                var middle = between.TrimEnd();
                if (!middle.HasSentenceEnding() && !middle.EndsWith('！') &&
                    ((loneMarker && separated) || (continuation && (loneMarker || separated))))
                {
                    return CueLayout.Inline;
                }
            }

            // In "playing *Hello. *knock..." the trailing space belongs to
            // the dialogue. Punctuation inside the next sound is irrelevant.
            if (!spaceBefore || !separatedAfter || char.IsWhiteSpace(between[0]) || char.IsWhiteSpace(between[^1]))
            {
                return CueLayout.Wrapped;
            }

            return char.IsLetterOrDigit(between[0]) ? CueLayout.Inline : CueLayout.Undetermined;
        }

        private static bool IsMarkerOnly(string line, string marker)
        {
            var text = WithoutFormattingTags(line);
            var index = text.IndexOf(marker, StringComparison.Ordinal);
            return index >= 0 && text.Remove(index, marker.Length).All(IsCueSeparator);
        }

        private static bool IsCueSeparator(char c)
        {
            return char.IsWhiteSpace(c) || char.IsPunctuation(c) || c == '+' || MusicNotes.Contains(c);
        }

        private string RemoveStartEndTags(string text)
        {
            var newText = text;
            var s = text;
            int index;
            if (Settings.RemoveTextBetweenSquares && s.StartsWith('[') && (index = s.IndexOf(']', 1)) > 0 ||
                Settings.RemoveTextBetweenBrackets && s.StartsWith('{') && (index = s.IndexOf('}', 1)) > 0 ||
                Settings.RemoveTextBetweenParentheses && s.StartsWith('(') && (index = s.IndexOf(')', 1)) > 0 ||
                Settings.RemoveTextBetweenParentheses && s.StartsWith('（') && (index = FindMatchingEndTag(s, 0, "（", "）")) > 0 ||
                Settings.RemoveTextBetweenQuestionMarks && s.StartsWith('?') && (index = s.IndexOf('?', 1)) > 0)
            {
                if (++index < s.Length && (s[index] == ':' || (s[0] == '（' && s[index] == '：')))
                {
                    index++;
                }

                newText = GetUnpairedTags(s.Substring(0, index)) + s.Substring(index).TrimStart(' ');
            }
            else if (Settings.RemoveTextBetweenCustomTags &&
                     s.Length > 0 && Settings.CustomEnd.Length > 0 && Settings.CustomStart.Length > 0 &&
                     s.StartsWith(Settings.CustomStart, StringComparison.Ordinal) && (index = FindMatchingEndTag(s, 0, Settings.CustomStart, Settings.CustomEnd)) > 0)
            {
                newText = RemoveCueKeepingCrossingTags(s, 0, index, Settings.CustomStart, Settings.CustomEnd, out _);
            }
            if (newText != text)
            {
                newText = newText.TrimStart(' ');
            }

            return newText;
        }

        public string RemoveHearImpairedTags(string text)
        {
            if (Settings.OnlyIfInSeparateLine && !StartsAndEndsWithHearImpairedTags(text))
            {
                return text;
            }

            return RemoveCuePairs(text);
        }

        private string RemoveCuePairs(string text, bool includeCustom = true)
        {
            var preAssTag = string.Empty;
            if (text.StartsWith("{\\", StringComparison.Ordinal) && text.IndexOf('}', 2) > 0)
            {
                int indexOfEndBracketSuccessor = text.IndexOf('}', 3) + 1;
                preAssTag = text.Substring(0, indexOfEndBracketSuccessor);
                text = text.Remove(0, indexOfEndBracketSuccessor).TrimStart();
            }
            var preNewLine = string.Empty;
            if (text.StartsWith(Environment.NewLine, StringComparison.Ordinal))
            {
                preNewLine = Environment.NewLine;
            }

            if (Settings.RemoveTextBetweenSquares)
            {
                text = RemoveTextBetweenTags("[", "]:", text);
                text = RemoveTextBetweenTags("[", "]", text);
            }
            if (Settings.RemoveTextBetweenBrackets)
            {
                text = RemoveTextBetweenTags("{", "}:", text);
                text = RemoveTextBetweenTags("{", "}", text);
            }
            if (Settings.RemoveTextBetweenParentheses)
            {
                if (text.Contains('（'))
                {
                    text = RemoveTextBetweenTags("（", "）", text, includeColon: true);
                }
                text = RemoveTextBetweenTags("(", "):", text);
                text = RemoveTextBetweenTags("(", ")", text);
            }
            if (Settings.RemoveTextBetweenQuestionMarks)
            {
                text = RemoveTextBetweenTags("?", "?:", text);
                text = RemoveTextBetweenTags("?", "?", text);
            }
            if (includeCustom && Settings.RemoveTextBetweenCustomTags && Settings.CustomStart.Length > 0 && Settings.CustomEnd.Length > 0)
            {
                text = RemoveTextBetweenTags(Settings.CustomStart, Settings.CustomEnd, text);
            }
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            return preAssTag + preNewLine + text.TrimStart();
        }

        private bool HasHearImpairedText(string text)
        {
            return RemoveHearImpairedTags(text) != text;
        }

        public bool HasHearImpairedTagsAtStartOrEnd(string text)
        {
            return Settings.OnlyIfInSeparateLine ? StartsAndEndsWithHearImpairedTags(text) : HasHearImpairedText(text);
        }

        private bool StartsAndEndsWithHearImpairedTags(string text)
        {
            if (Settings.RemoveTextBetweenSquares && StartsAndEndsWithHearImpairedTags(text, '[', ']'))
            {
                return true;
            }

            if (Settings.RemoveTextBetweenBrackets && StartsAndEndsWithHearImpairedTags(text, '{', '}'))
            {
                return true;
            }

            if (Settings.RemoveTextBetweenParentheses &&
                (StartsAndEndsWithHearImpairedTags(text, '(', ')') || StartsAndEndsWithHearImpairedTags(text, '（', '）')))
            {
                return true;
            }

            if (Settings.RemoveTextBetweenQuestionMarks && StartsAndEndsWithHearImpairedTags(text, '?', '?'))
            {
                return true;
            }

            if (!Settings.RemoveTextBetweenCustomTags || Settings.CustomStart.Length == 0 || Settings.CustomEnd.Length == 0 ||
                !text.StartsWith(Settings.CustomStart, StringComparison.Ordinal) || !text.EndsWith(Settings.CustomEnd, StringComparison.Ordinal))
            {
                return false;
            }

            // A nested cue can span lines, or two separate cues can surround
            // dialogue. Only discard the whole paragraph if the outer pair spans it.
            var end = FindMatchingEndTag(text, 0, Settings.CustomStart, Settings.CustomEnd);
            if (end == text.Length - Settings.CustomEnd.Length)
            {
                return true;
            }

            // Several cues may share a formatted line. Keep any dialogue between them.
            if (text.CountLines() > 1)
            {
                return false;
            }

            // For an orphan marker, or the tail of a question cue followed
            // by a complete custom cue, keep the original single-line rule.
            if (Settings.CustomStart == Settings.CustomEnd &&
                (end < 0 || (Settings.RemoveTextBetweenQuestionMarks && text.IndexOf('?', 0, end) >= 0 &&
                             CountCueMarkers(text, Settings.CustomStart) % 2 != 0)))
            {
                return true;
            }

            var rest = HtmlUtil.RemoveHtmlTags(RemoveCuePairs(text), true);
            return !rest.Contains(Settings.CustomStart) && !rest.Contains(Settings.CustomEnd) &&
                   rest.All(IsCueSeparator);
        }

        private static bool StartsAndEndsWithHearImpairedTags(string text, char startTag, char endTag)
        {
            if (text.Length > 1 && text.StartsWith(startTag) &&
                (text.EndsWith(endTag) || text.EndsWith(endTag + ":") ||
                 (endTag == '）' && text.EndsWith("）：", StringComparison.Ordinal))))
            {
                var lastIndex = text.LastIndexOf(endTag);
                if (lastIndex <= 0) // A lone '?' in "?:" cannot also close the cue.
                {
                    return false;
                }

                var s = text.Substring(1, lastIndex - 1);
                var restNumberOfStartTags = Utilities.CountTagInText(s, startTag);
                var restNumberOfEndTags = Utilities.CountTagInText(s, endTag);
                if (restNumberOfStartTags == 1 && restNumberOfEndTags == 1)
                {
                    return s.IndexOf(startTag) < s.IndexOf(endTag);
                }
                if (restNumberOfStartTags == 0 && restNumberOfEndTags == 0)
                {
                    return true;
                }
            }
            return false;
        }

        // Colors like #ff0000 and &HFF0000& belong to formatting tags. Skip them when
        // pairing markers across lines and when removing the actual cue.
        private static int IndexOfCueMarker(string text, string marker, int start)
        {
            var match = text.IndexOf(marker, start, StringComparison.Ordinal);
            while (start < match)
            {
                var offset = text.AsSpan(start, match - start).IndexOfAny('<', '{');
                if (offset < 0)
                {
                    break;
                }

                var tag = start + offset;
                if (text[tag] == '{')
                {
                    var end = text[tag + 1] == '\\' ? text.IndexOf('}', tag + 2) : -1;
                    start = end < 0 ? tag + 1 : end + 1;
                }
                else
                {
                    start = tag + Math.Max(1, FormattingTagLength(text, tag, out _, out _));
                }

                if (start > match)
                {
                    match = text.IndexOf(marker, start, StringComparison.Ordinal);
                }
            }

            return match;
        }

        private static int CountCueMarkers(string line, string marker)
        {
            var count = 0;
            for (var i = IndexOfCueMarker(line, marker, 0); i >= 0; i = IndexOfCueMarker(line, marker, i + marker.Length))
            {
                count++;
            }

            return count;
        }

        private static string RemoveTextBetweenTags(string startTag, string endTag, string text, bool includeColon = false)
        {
            text = text.Trim();
            if (startTag == "?" || endTag == "?")
            {
                if (text.StartsWith(startTag, StringComparison.Ordinal) && text.EndsWith(endTag, StringComparison.Ordinal))
                {
                    return string.Empty;
                }

                return text;
            }

            var start = text.IndexOf(startTag, StringComparison.Ordinal);
            if (start < 0 || text.Length - start - startTag.Length < endTag.Length)
            {
                return text;
            }

            while ((start = IndexOfCueMarker(text, startTag, 0)) >= 0)
            {
                var end = FindMatchingEndTag(text, start, startTag, endTag);
                if (end < 0)
                {
                    break;
                }

                // 'end' is the start index of endTag; remove through the whole end tag, not
                // just its first character, so multi-character custom tags (e.g. "<<"/">>",
                // "<i>"/"</i>") are fully stripped instead of leaving the trailing characters.
                var after = end + endTag.Length;
                var closing = includeColon && after < text.Length && (text[after] == ':' || text[after] == '：')
                    ? endTag + text[after]
                    : endTag;
                text = RemoveCueKeepingCrossingTags(text, start, end, startTag, closing, out start);
                if (start > 3 && text.Length - start > 1 &&
                    text[start] == ':' && text[start - 1] == ' ' && ".?!".Contains(text[start - 2]))
                {
                    text = text.Remove(start - 1, 2);
                }
                else if (start == 0 && text.Length > 1 && text[0] == ':')
                {
                    text = text.Remove(0, 1).TrimStart();
                }
                else if (text.Substring(0, start).EndsWith(", ") && text.Remove(0, start).TrimStart().StartsWith(','))
                {
                    text = text.Substring(0, start).TrimEnd() + " " + text.Remove(0, start).TrimStart(' ', ',');
                    text = text.Trim();
                }
            }

            return text.FixExtraSpaces().TrimEnd();
        }

        private static string GetUnpairedTags(string text)
        {
            if (text.IndexOf('<') < 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            AppendFormattingTags(sb, text);
            return RemoveEmptyFormattingTags(sb.ToString());
        }

        private static int LeadingClosingTagsLength(string text)
        {
            var i = 0;
            while (i < text.Length && text[i] == '<')
            {
                var length = FormattingTagLength(text, i, out _, out var closing);
                if (length == 0 || !closing)
                {
                    break;
                }

                i += length;
            }

            return i;
        }

        /// <summary>
        /// Removes the sound cue, but keeps a formatting tag inside it whose partner is outside,
        /// like the "&lt;/i&gt;" in "&lt;i&gt;Hi. [music&lt;/i&gt; playing]".
        /// </summary>
        private static string RemoveCueKeepingCrossingTags(string text, int start, int end, string startTag, string endTag, out int position)
        {
            var before = text.Substring(0, start);
            var after = text.Substring(end + endTag.Length);
            position = start;

            // Custom markers can be formatting tags themselves - then the user wants them gone.
            var innerStart = start + startTag.Length;
            if (startTag.IndexOf('<') >= 0 || endTag.IndexOf('<') >= 0 || text.IndexOf('<', innerStart, end - innerStart) < 0)
            {
                return before + after;
            }

            var tags = GetUnpairedTags(text.Substring(innerStart, end - innerStart));
            if (tags.Length == 0)
            {
                return before + after;
            }

            // Closing tags belong to the text before the cue, opening tags to the text after it.
            var split = LeadingClosingTagsLength(tags);
            var textBefore = before.TrimEnd();
            var textAfter = after.TrimStart();
            before = textBefore + tags.Substring(0, split) + before.Substring(textBefore.Length);
            position = before.Length;
            return before + after.Substring(0, after.Length - textAfter.Length) + tags.Substring(split) + textAfter;
        }

        /// <summary>
        /// Index of the end tag that closes the start tag at <paramref name="start"/>, counting
        /// nesting depth. Taking the first end tag instead cut the wrong span for a nested pair
        /// of the same kind - "(WOMAN (V.O.)) Where are you?" lost "(WOMAN (V.O.)" and left the
        /// outer ")" stranded. Returns -1 when the pair is never closed.
        /// </summary>
        private static int FindMatchingEndTag(string text, int start, string startTag, string endTag)
        {
            // Identical start/end tags (e.g. "#...#") cannot nest - the first one closes it.
            if (startTag == endTag)
            {
                return IndexOfCueMarker(text, endTag, start + startTag.Length);
            }

            var depth = 1;
            var i = start + startTag.Length;
            while (i < text.Length)
            {
                if (string.CompareOrdinal(text, i, startTag, 0, startTag.Length) == 0)
                {
                    depth++;
                    i += startTag.Length;
                    continue;
                }

                if (string.CompareOrdinal(text, i, endTag, 0, endTag.Length) == 0)
                {
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }

                    i += endTag.Length;
                    continue;
                }

                var length = text[i] == '<' ? FormattingTagLength(text, i, out _, out _) : 0;
                i += Math.Max(1, length);
            }

            return -1;
        }

        public string RemoveLineIfAllUppercase(string text)
        {
            if (!Settings.RemoveIfAllUppercase)
            {
                return text;
            }

            var whitelist = GetUppercaseWhitelist();

            var sb = new StringBuilder();
            // Commas, semicolons and quote marks too: IsAllUppercase accepts them, so a
            // whitelisted word punctuated any other way ("OK," / '"OK"') failed the lookup
            // below and the whole line was deleted.
            char[] endTrimChars = { '.', '!', '?', ':', ',', ';', '"', '\'', '\u201d', '\u2019' };
            char[] trimChars = { ' ', '-', '—' };
            foreach (var line in text.SplitToLines())
            {
                var lineNoHtml = HtmlUtil.RemoveHtmlTags(line, true);
                if (Utilities.IsAllUppercase(lineNoHtml) && Utilities.HasUppercase(lineNoHtml))
                {
                    var temp = lineNoHtml.Trim(endTrimChars).Trim().Trim(trimChars);
                    // Single-letter lines (e.g. "I") are always kept; otherwise keep only the
                    // user-configurable whitelist words / acronyms (OK, TV, WWE, ...) - issue #11563.
                    if (temp.Length == 1 || whitelist.Contains(temp))
                    {
                        sb.AppendLine(line);
                    }
                }
                else
                {
                    sb.AppendLine(line);
                }
            }
            return sb.ToString().Trim();
        }

        private string RemoveInterjections(string text, string original)
        {
            var context = _interjectionRemoveContext;
            context.Text = text;
            context.Interjections = _interjections;
            context.OnlySeparatedLines = Settings.RemoveInterjectionsOnlySeparateLine;
            context.InterjectionsSkipIfStartsWith = _interjectionsSkipIfStartsWith;
            context.PunctuationRules = _interjectionPunctuationRules;

            if (text.Contains('\n') && _interjections.Count > 0)
            {
                // Earlier rules may have removed speaker labels from separate lines.
                // Only join a phrase that already covered the entire original cue.
                var lines = WithoutFormattingTags(original).SplitToLines();
                if (lines.Count < 2 || lines.Any(line => DialogueMarkers.StartsWithMarker(line) || TrimInterjectionPunctuation(line).Length == 0))
                {
                    return _removeInterjection.Invoke(context);
                }

                var joined = string.Join(" ", lines).FixExtraSpaces();
                var phrase = TrimInterjectionPunctuation(joined);
                if (phrase.Contains(' ') && _interjections.Contains(phrase))
                {
                    // A shorter entry must not remove just the last line. If punctuation
                    // or the skip list rules out the whole phrase, keep the original cue.
                    context.Text = original;
                    return _removeInterjection.CanRemoveWrappedPhrase(context, joined, phrase) ? string.Empty : text;
                }
            }

            return _removeInterjection.Invoke(context);
        }

        private static string WithoutFormattingTags(string text)
        {
            if (text.Contains(@"{\"))
            {
                text = Utilities.RemoveSsaTags(text);
            }

            if (!text.Contains('<'))
            {
                return text;
            }

            var plain = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                var length = text[i] == '<' ? FormattingTagLength(text, i, out _, out _) : 0;
                if (length > 0)
                {
                    i += length - 1;
                }
                else
                {
                    plain.Append(text[i]);
                }
            }

            return plain.ToString();
        }

        public void ReloadInterjection(List<string> interjections, List<string> skipList)
        {
            var interjectionList = new HashSet<string>();
            var rules = new Dictionary<string, IList<InterjectionPunctuationRule>>(StringComparer.OrdinalIgnoreCase);
            var bareWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in interjections)
            {
                // Matching is on the word itself (with \b word boundaries), and the punctuation
                // around it is cleaned up afterwards, so an entry written the way it appears in a
                // subtitle ("Hein ?", "¡Ay!", "Ben...") could never match: \b next to punctuation
                // needs a letter on the other side. Match on the word (#12065)...
                var s = TrimInterjectionPunctuation(entry);
                if (s.Length <= 0)
                {
                    continue;
                }

                // ...but keep the entry's punctuation as a condition: in many languages a word is
                // only an interjection with certain punctuation, so "hein ?" must not match a bare
                // "hein" or "hein !". An entry without punctuation matches whatever follows.
                var trimmed = entry.Trim(InterjectionSpaceChars);
                var start = trimmed.IndexOf(s, StringComparison.Ordinal);
                var prefix = start > 0 ? RemoveInterjectionSpaces(trimmed.Substring(0, start)) : string.Empty;
                var suffix = start >= 0 ? RemoveInterjectionSpaces(trimmed.Substring(start + s.Length)) : string.Empty;
                if (prefix.Length == 0 && suffix.Length == 0)
                {
                    bareWords.Add(s);
                }
                else
                {
                    if (!rules.TryGetValue(s, out var list))
                    {
                        list = new List<InterjectionPunctuationRule>();
                        rules.Add(s, list);
                    }

                    list.Add(new InterjectionPunctuationRule(prefix, suffix));
                }

                interjectionList.Add(s);
                interjectionList.Add(s.ToUpperInvariant());
                interjectionList.Add(s.ToLowerInvariant());
                interjectionList.Add(s.CapitalizeFirstLetter());
            }

            var sortedList = new List<string>(interjectionList);
            sortedList.Sort((a, b) => b.Length.CompareTo(a.Length));
            _interjections = sortedList;

            foreach (var word in bareWords)
            {
                rules.Remove(word);
            }

            _interjectionPunctuationRules = rules;

            // The skip list is compared from where the interjection starts, so a leading "¡"/"¿"
            // or a trailing "?" in an entry would stop it from ever matching either.
            var skip = new List<string>();
            if (skipList != null)
            {
                foreach (var entry in skipList)
                {
                    var s = TrimInterjectionPunctuation(entry);
                    if (s.Length > 0 && !skip.Contains(s))
                    {
                        skip.Add(s);
                    }
                }
            }

            _interjectionsSkipIfStartsWith = skip;
        }

        private static readonly char[] InterjectionTrimChars = { ' ', '\t', ' ', ' ', '¡', '¿', '!', '?', '.', '…', ',', ';', ':' };

        private static readonly char[] InterjectionSpaceChars = { ' ', '\t', '\u00A0', '\u202F', '\u2009' };

        private static string RemoveInterjectionSpaces(string s)
        {
            foreach (var c in InterjectionSpaceChars)
            {
                s = s.Replace(c.ToString(), string.Empty);
            }

            return s;
        }

        private static string TrimInterjectionPunctuation(string s)
        {
            return s == null ? string.Empty : s.Trim(InterjectionTrimChars);
        }
    }
}
