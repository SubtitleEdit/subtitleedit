using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Interfaces;
using System;
using System.Text.RegularExpressions;
#if NET8_0_OR_GREATER
using System.Buffers;
#endif

namespace Nikse.SubtitleEdit.Core.Forms.FixCommonErrors
{
    public class FixMissingSpaces : IFixCommonError
    {
        public static class Language
        {
            public static string FixMissingSpace { get; set; } = "Fix missing space";
            public static string FixMissingSpaces { get; set; } = "Fix missing spaces";
        }

        // FixSpaceAfter asks "is this character in that little set?" for every occurrence of the
        // fix character in the file. Both sets used to be probed with
        // `"...".Contains(text[i].ToString())`, which allocates a one-character string per probe.
        private const string SpaceAfterSkipChars = " \r\n\":;()[]<>.؟!\u060C»”’؛…";
#if NET8_0_OR_GREATER
        private static readonly SearchValues<char> SpaceAfterSkipSearch = SearchValues.Create(SpaceAfterSkipChars);
#endif

        private static readonly Regex FixMissingSpacesReComma = new Regex(@"[^\s\d],[^\s]", RegexOptions.Compiled);
        private static readonly Regex FixMissingSpacesRePeriod = new Regex(@"\p{Ll}\p{Ll}[.][\p{Ll}\p{Lu}]", RegexOptions.Compiled);
        private static readonly Regex FixMissingSpacesReQuestionMark = new Regex(@"[^\s\d]\?[\p{Ll}\p{Lu}\-\d]", RegexOptions.Compiled);
        private static readonly Regex FixMissingSpacesReExclamation = new Regex(@"[^\s\d]\![\p{Ll}\p{Lu}\-\d]", RegexOptions.Compiled);
        private static readonly Regex FixMissingSpacesReColon = new Regex(@"[^\s\d]\:[\p{Ll}\p{Lu}]", RegexOptions.Compiled);
        private static readonly Regex FixMissingSpacesReColonWithAfter = new Regex(@"[^\s\d]\:[\p{Ll}\p{Lu}]+", RegexOptions.Compiled);
        private static readonly Regex Url = new Regex(@"\w\.(?:com|net|org)\b", RegexOptions.Compiled);
        private static readonly Regex FixMissingSpacesReFontStart = new Regex("[!\\.,?]<font[ colrsizeabcdef#0123456789\"=]+>\\p{L}", RegexOptions.Compiled);

        public void Fix(Subtitle subtitle, IFixCallbacks callbacks)
        {
            var languageCode = callbacks.Language;
            var fixAction = Language.FixMissingSpace;
            var missingSpaces = 0;
            var dialogHelper = new DialogSplitMerge
            {
                DialogStyle = Configuration.Settings.General.DialogStyle,
                TwoLetterLanguageCode = callbacks.Language,
                ContinuationStyle = Configuration.Settings.General.ContinuationStyle
            };
            const string expectedChars = @"""”<.";
            for (var i = 0; i < subtitle.Paragraphs.Count; i++)
            {
                var p = subtitle.Paragraphs[i];

                // Arabic
                if (callbacks.Language == "ar") // special rules for Arabic
                {
                    if (!p.Text.Contains("www.", StringComparison.OrdinalIgnoreCase) &&
                        !p.Text.Contains("http://", StringComparison.OrdinalIgnoreCase) &&
                        !p.Text.Contains("https://", StringComparison.OrdinalIgnoreCase) &&
                        !Url.IsMatch(p.Text)) // Skip urls.
                    {
                        var newText = FixSpaceAfter(p.Text, '؟');
                        newText = FixSpaceAfter(newText, '\u060C'); // Arabic comma
                        newText = FixSpaceAfter(newText, '؛');
                        newText = FixSpaceAfter(newText, '.');
                        newText = FixSpaceAfter(newText, '!');
                        if (newText != p.Text && callbacks.AllowFix(p, fixAction))
                        {
                            missingSpaces++;
                            var oldText = p.Text;
                            p.Text = newText;
                            callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                        }
                    }

                    continue;
                }


                // missing space after comma ","
                var match = FixMissingSpacesReComma.Match(p.Text);
                while (match.Success)
                {
                    var doFix = !expectedChars.Contains(p.Text[match.Index + 2]);

                    if (doFix && languageCode == "el" &&
                        (p.Text.Substring(match.Index).StartsWith("ό,τι", StringComparison.Ordinal) ||
                         p.Text.Substring(match.Index).StartsWith("O,τι", StringComparison.Ordinal) ||
                         p.Text.Substring(match.Index).StartsWith("Ό,τι", StringComparison.Ordinal) ||
                         p.Text.Substring(match.Index).StartsWith("Ο,ΤΙ", StringComparison.Ordinal) ||
                         p.Text.Substring(match.Index).StartsWith("ο,τι", StringComparison.Ordinal)))
                    {
                        doFix = false;
                    }

                    if (doFix && callbacks.AllowFix(p, fixAction))
                    {
                        missingSpaces++;
                        var oldText = p.Text;
                        p.Text = p.Text.Replace(match.Value, match.Value[0] + ", " + match.Value[match.Value.Length - 1]);
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }

                    // Re-match against the UPDATED text as the "?", "!" and ":" loops do.
                    // NextMatch() walks the pre-replacement string, so after the first fix every
                    // later match.Index was one short and "p.Text[match.Index + 2]" read the
                    // comma itself - defeating the expectedChars exclusion for every comma after
                    // the first ("Well,I know,<i>maybe</i>." gained a space before the tag).
                    match = FixMissingSpacesReComma.Match(p.Text, match.Index + 1);
                }

                var allowFix = callbacks.AllowFix(p, fixAction);

                // missing space after "?"
                match = FixMissingSpacesReQuestionMark.Match(p.Text);
                while (match.Success)
                {
                    if (allowFix && !@"""<".Contains(p.Text[match.Index + 2]))
                    {
                        missingSpaces++;
                        var oldText = p.Text;
                        p.Text = p.Text.Replace(match.Value, match.Value[0] + "? " + match.Value[match.Value.Length - 1]);
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                    match = FixMissingSpacesReQuestionMark.Match(p.Text, match.Index + 1);
                }

                // missing space after "!"
                match = FixMissingSpacesReExclamation.Match(p.Text);
                while (match.Success)
                {
                    if (allowFix && !@"""<".Contains(p.Text[match.Index + 2]))
                    {
                        missingSpaces++;
                        var oldText = p.Text;
                        p.Text = p.Text.Replace(match.Value, match.Value[0] + "! " + match.Value[match.Value.Length - 1]);
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                    match = FixMissingSpacesReExclamation.Match(p.Text, match.Index + 1);
                }

                // missing space after ":"
                match = FixMissingSpacesReColon.Match(p.Text);
                while (match.Success)
                {
                    var start = match.Index;
                    start -= 4;
                    if (start < 0)
                    {
                        start = 0;
                    }

                    var indexOfStartCodeTag = p.Text.IndexOf('{', start);
                    var indexOfEndCodeTag = p.Text.IndexOf('}', start);
                    if (indexOfStartCodeTag >= 0 && indexOfEndCodeTag >= 0 && indexOfStartCodeTag < match.Index)
                    {
                        // we are inside a tag: like indexOfEndCodeTag "{y:i}Is this italic?"
                    }
                    else if (allowFix && !@"""<".Contains(p.Text[match.Index + 2]))
                    {
                        var skipSwedishOrFinish = false;
                        if (languageCode == "sv" || languageCode == "fi")
                        {
                            var m = FixMissingSpacesReColonWithAfter.Match(p.Text, match.Index);
                            skipSwedishOrFinish = IsSwedishSkipValue(languageCode, m) || IsFinnishSkipValue(languageCode, m);
                        }
                        if (!skipSwedishOrFinish)
                        {
                            missingSpaces++;
                            var oldText = p.Text;
                            p.Text = p.Text.Replace(match.Value, match.Value[0] + ": " + match.Value[match.Value.Length - 1]);
                            callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                        }
                    }
                    match = FixMissingSpacesReColon.Match(p.Text, match.Index + 1);
                }

                // missing space after period "."
                match = FixMissingSpacesRePeriod.Match(p.Text);
                while (match.Success)
                {
                    if (!p.Text.Contains("www.", StringComparison.OrdinalIgnoreCase) &&
                        !p.Text.Contains("http://", StringComparison.OrdinalIgnoreCase) &&
                        !Url.IsMatch(p.Text)) // Skip urls.
                    {
                        var isMatchAbbreviation = false;

                        var word = GetWordFromIndex(p.Text, match.Index);
                        if (Utilities.CountTagInText(word, '.') > 1)
                        {
                            isMatchAbbreviation = true;
                        }

                        if (!isMatchAbbreviation && word.Contains('@')) // skip emails
                        {
                            isMatchAbbreviation = true;
                        }

                        // FixMissingSpacesRePeriod matches exactly four characters, so
                        // match.Value can never equal the three-character "h.d" - the guard was
                        // left over from an earlier three-character pattern and never fired, so
                        // "his ph.d yesterday" was split into "ph. d". The leading letter is
                        // inside the match now, so test it directly.
                        if (match.Value.Equals("ph.d", StringComparison.OrdinalIgnoreCase))
                        {
                            isMatchAbbreviation = true;
                        }

                        if (!isMatchAbbreviation && callbacks.AllowFix(p, fixAction))
                        {
                            missingSpaces++;
                            var oldText = p.Text;
                            p.Text = p.Text.Replace(match.Value, match.Value.Replace(".", ". "));
                            callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                        }
                    }

                    // Same as the comma loop above: continue over the updated text.
                    match = FixMissingSpacesRePeriod.Match(p.Text, match.Index + 1);
                }

                if (!p.Text.StartsWith("--", StringComparison.Ordinal))
                {
                    var newText = dialogHelper.AddSpaces(p.Text);
                    if (newText != p.Text && callbacks.AllowFix(p, fixAction))
                    {
                        missingSpaces++;
                        var oldText = p.Text;
                        p.Text = newText;
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                }

                //fix missing spaces before/after quotes - Get a"get out of jail free"card. -> Get a "get out of jail free" card.
                if (Utilities.CountTagInText(p.Text, '"') == 2)
                {
                    var start = p.Text.IndexOf('"');
                    var end = p.Text.LastIndexOf('"');
                    var quote = p.Text.Substring(start, end - start + 1);
                    if (!quote.Contains(Environment.NewLine))
                    {
                        var newText = p.Text;
                        var indexOfFontTag = newText.IndexOf("<font ", StringComparison.OrdinalIgnoreCase);
                        var isAfterAssTag = newText.Contains("{\\") && start > 0 && newText[start - 1] == '}';
                        var isAfterHyphen = start > 0 && newText[start - 1] == '-';
                        var isAfterEllipsis = start >= 3 && newText.Substring(start - 3, 3) == "...";
                        if (!isAfterAssTag && !isAfterEllipsis && !isAfterHyphen && start > 0 && !(Environment.NewLine + @" >[(♪♫¿").Contains(p.Text[start - 1]))
                        {
                            if (indexOfFontTag < 0 || start > newText.IndexOf('>', indexOfFontTag)) // font tags can contain "
                            {
                                newText = newText.Insert(start, " ");
                                end++;
                            }
                        }
                        if (end < newText.Length - 2 && !(Environment.NewLine + @" <,.!?:;])♪♫¿").Contains(newText[end + 1]))
                        {
                            if (indexOfFontTag < 0 || end > newText.IndexOf('>', indexOfFontTag)) // font tags can contain "
                            {
                                newText = newText.Insert(end + 1, " ");
                            }
                        }
                        if (newText != p.Text && callbacks.AllowFix(p, fixAction))
                        {
                            missingSpaces++;
                            var oldText = p.Text;
                            p.Text = newText;
                            callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                        }
                    }
                }

                //fix missing spaces before/after music quotes - #He's so happy# -> #He's so happy#
                var musicSymbols = new[] { '#', '♪', '♫' };
                if (p.Text.Length > 5 && p.Text.Contains(musicSymbols))
                {
                    var lines = p.Text.SplitToLines();
                    for (var lineIndex = 0; lineIndex < lines.Count; lineIndex++)
                    {
                        var lineNoHtmlAndMusicTags = HtmlUtil.RemoveHtmlTags(lines[lineIndex], true)
                            .RemoveChar('#', '♪', '♫');
                        if (lineNoHtmlAndMusicTags.Length > 1)
                        {
                            foreach (var musicSymbol in musicSymbols)
                            {
                                var fix = !(musicSymbol == '#' && Utilities.CountTagInText(lines[lineIndex], musicSymbol) == 1 && !lines[lineIndex].EndsWith(musicSymbol));
                                if (fix)
                                {
                                    lines[lineIndex] = FixMissingSpaceBeforeAfterMusicQuotes(lines[lineIndex], musicSymbol);
                                }
                            }
                        }
                    }
                    var newText = string.Join(Environment.NewLine, lines);
                    if (newText != p.Text && callbacks.AllowFix(p, fixAction))
                    {
                        missingSpaces++;
                        string oldText = p.Text;
                        p.Text = newText;
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                }

                //fix missing spaces in "Hey...move it!" to "Hey... move it!"
                var index = p.Text.IndexOf("...", StringComparison.Ordinal);
                if (index > 0 && p.Text.Length > 5)
                {
                    var newText = p.Text;
                    while (index != -1)
                    {
                        if (newText.Length > index + 4 && index >= 1)
                        {
                            if ((Utilities.AllLettersAndNumbers + "$").Contains(newText[index + 3]) &&
                                Utilities.AllLettersAndNumbers.Contains(newText[index - 1]))
                            {
                                newText = newText.Insert(index + 3, " ");
                            }
                        }
                        index = newText.IndexOf("...", index + 2, StringComparison.Ordinal);
                    }
                    if (newText != p.Text && callbacks.AllowFix(p, fixAction))
                    {
                        missingSpaces++;
                        var oldText = p.Text;
                        p.Text = newText;
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                }

                //fix missing spaces in "The<i>Bombshell</i> will gone." to "The <i>Bombshell</i> will gone."
                index = p.Text.IndexOf("<i>", StringComparison.OrdinalIgnoreCase);
                if (index >= 0 && p.Text.Length > 5)
                {
                    var newText = p.Text;
                    while (index != -1)
                    {
                        if (newText.Length > index + 6 && index > 1)
                        {
                            if (Utilities.AllLettersAndNumbers.Contains(newText[index + 3]) &&
                                Utilities.AllLettersAndNumbers.Contains(newText[index - 1]))
                            {
                                newText = newText.Insert(index, " ");
                            }
                        }
                        index = newText.IndexOf("<i>", index + 3, StringComparison.OrdinalIgnoreCase);
                    }
                    if (newText != p.Text && callbacks.AllowFix(p, fixAction))
                    {
                        missingSpaces++;
                        var oldText = p.Text;
                        p.Text = newText;
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                }

                //fix missing spaces in "The <i>Bombshell</i>will gone." to "The <i>Bombshell</i> will gone."
                index = p.Text.IndexOf("</i>", StringComparison.OrdinalIgnoreCase);
                if (index > 3 && p.Text.Length > 5)
                {
                    var newText = p.Text;
                    while (index != -1)
                    {
                        if (newText.Length > index + 6 && index > 1)
                        {
                            if (Utilities.AllLettersAndNumbers.Contains(newText[index + 4]) &&
                                Utilities.AllLettersAndNumbers.Contains(newText[index - 1]))
                            {
                                newText = newText.Insert(index + 4, " ");
                            }
                        }
                        index = newText.IndexOf("</i>", index + 4, StringComparison.OrdinalIgnoreCase);
                    }
                    if (newText != p.Text && callbacks.AllowFix(p, fixAction))
                    {
                        missingSpaces++;
                        var oldText = p.Text;
                        p.Text = newText;
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                }

                if (p.Text.Contains('<')) // fix: You!<font color="#ffff00">Well, bye!</font>
                {
                    var matchFontStart = FixMissingSpacesReFontStart.Match(p.Text);
                    var jumpOut = 0;
                    var oldText = p.Text;
                    while (matchFontStart.Success && jumpOut < 10)
                    {
                        p.Text = p.Text.Insert(matchFontStart.Index + 1, " ");
                        matchFontStart = FixMissingSpacesReFontStart.Match(p.Text, matchFontStart.Index + 1);
                        jumpOut++;
                    }

                    if (oldText != p.Text)
                    {
                        missingSpaces++;
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                }

                if (callbacks.Language == "fr") // special rules for French
                {
                    var newText = Utilities.AddSpaceBeforeFrenchPunctuation(p.Text);
                    if (newText != p.Text && callbacks.AllowFix(p, fixAction))
                    {
                        missingSpaces++;
                        var oldText = p.Text;
                        p.Text = newText;
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                }
            }
            callbacks.UpdateFixStatus(missingSpaces, Language.FixMissingSpaces);
        }

        private static string FixSpaceAfter(string input, char fixSpaceAfterChar)
        {
            var text = input;
            var idx = text.IndexOf(fixSpaceAfterChar);
            while (idx >= 0)
            {
                if (idx >= text.Length - 1)
                {
                    return text;
                }

                var skip = false;
                if (fixSpaceAfterChar == '.')
                {
                    var word = GetWordFromIndex(text, idx);
                    if (word.Contains('@')) // skip emails
                    {
                        skip = true;
                    }

                    if (!skip && CharUtils.IsAsciiDigit(text[idx + 1]))
                    {
                        skip = true;
                    }

                    if (idx == 2 && idx >= 2 && text.Substring(idx - 2, 3) == "...")
                    {
                        skip = true;
                    }
                }

                if (!skip && NeedsSpaceBefore(text, idx + 1))
                {
                    text = text.Insert(idx + 1, " ");
                }

                idx = text.IndexOf(fixSpaceAfterChar, idx + 1);
            }

            return text;
        }

        private static bool NeedsSpaceBefore(string text, int index)
        {
            // Look past ASS overrides so trailing tags stay attached, but a formatted
            // word still gets its space before the first tag.
            while (index + 1 < text.Length && text[index] == '{' && text[index + 1] == '\\')
            {
                var end = text.IndexOf('}', index + 2);
                if (end < 0)
                {
                    break;
                }

                index = end + 1;
            }

            if (index == text.Length || IsSpaceAfterSkipChar(text[index]) || char.IsWhiteSpace(text[index]) ||
                char.GetUnicodeCategory(text[index]) == System.Globalization.UnicodeCategory.Format)
            {
                return false;
            }

            // ASS line breaks and hard spaces already separate the words.
            if (text[index] == '\\' && index + 1 < text.Length && "Nnh".Contains(text[index + 1]))
            {
                return false;
            }

            // “ can close „…“ or open a quote that starts with punctuation, e.g. “…نعم”.
            if (text[index] == '“')
            {
                return index + 1 < text.Length && !char.IsWhiteSpace(text[index + 1]) &&
                       (!char.IsPunctuation(text[index + 1]) || text.IndexOf('”', index + 1) >= 0);
            }

            return true;
        }

        private static bool IsSpaceAfterSkipChar(char c)
        {
#if NET8_0_OR_GREATER
            return SpaceAfterSkipSearch.Contains(c);
#else
            return SpaceAfterSkipChars.IndexOf(c) >= 0;
#endif
        }

        private static string FixMissingSpaceBeforeAfterMusicQuotes(string input, char musicSymbol)
        {
            var text = input;

            // start
            if (text.Length > 2 && text.StartsWith(musicSymbol) && !" \r\n#♪♫".Contains(text[1]))
            {
                text = text.Insert(1, " ");
            }
            else if (text.Length > 4 && text.StartsWith("<i>" + musicSymbol, StringComparison.Ordinal) && !" \r\n#♪♫<".Contains(text[4]))
            {
                text = text.Insert(4, " ");
            }

            // end
            if (text.Length > 2 && text.EndsWith(musicSymbol) && !" \n\n#♪♫".Contains(text[text.Length - 2]))
            {
                text = text.Insert(text.Length - 1, " ");
            }
            if (text.Length > 5 && text.EndsWith(musicSymbol + "</i>", StringComparison.Ordinal) && !" \r\n#♪♫>".Contains(text[text.Length - 6]))
            {
                text = text.Insert(text.Length - 5, " ");
            }

            return text;
        }

        private static bool IsSwedishSkipValue(string languageCode, Match match)
        {
            return languageCode == "sv" && (match.Value.EndsWith(":e", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":a", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":et", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":en", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":n", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":s", StringComparison.Ordinal));
        }
        private static bool IsFinnishSkipValue(string languageCode, Match match)
        {
            return languageCode == "fi" && (match.Value.EndsWith(":aa", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":aan", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":een", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ia", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ien", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":iksi", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ille", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":in", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ina", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":inä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":itta", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ittä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":iä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ksi", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":lta", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ltä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":n", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":nä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ssa", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ssä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":sta", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":stä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":t", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ta", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":tta", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ttä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":tä", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ää", StringComparison.Ordinal) ||
                                            match.Value.EndsWith(":ään", StringComparison.Ordinal));
        }

        private static string GetWordFromIndex(string text, int index)
        {
            if (string.IsNullOrEmpty(text) || index < 0 || index >= text.Length)
            {
                return string.Empty;
            }

            var endIndex = index;
            for (var i = index; i < text.Length; i++)
            {
                if ((@" " + Environment.NewLine).Contains(text[i]))
                {
                    break;
                }

                endIndex = i;
            }

            var startIndex = index;
            for (var i = index; i >= 0; i--)
            {
                if ((@" " + Environment.NewLine).Contains(text[i]))
                {
                    break;
                }

                startIndex = i;
            }

            return text.Substring(startIndex, endIndex - startIndex + 1);
        }
    }
}
