using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Interfaces;
using System;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.Forms.FixCommonErrors
{
    public class FixMusicNotation : IFixCommonError
    {
        public static class Language
        {
            public static string FixMusicNotation { get; set; } = "Replace music symbols (e.g. âTª) with preferred symbol";
        }

        // Music is one or two asterisks with a free side: "* La la *", "*La*", "** MUSIC **".
        // Inside a word ("sh*t") or three and more ("f***") they are a censored word.
        private static readonly Regex MusicAsterisks = new Regex(@"(?<![\w*])\*{1,2}(?!\*)|(?<!\*)\*{1,2}(?![\w*])", RegexOptions.Compiled);

        public void Fix(Subtitle subtitle, IFixCallbacks callbacks)
        {
            string fixAction = Language.FixMusicNotation;
            int fixCount = 0;
            string[] musicSymbols = Configuration.Settings.Tools.MusicSymbolReplace.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

            // Trimmed and upper-cased once per run instead of once per symbol per line.
            var trimmedSymbols = new string[musicSymbols.Length];
            var upperSymbols = new string[musicSymbols.Length];
            for (var k = 0; k < musicSymbols.Length; k++)
            {
                trimmedSymbols[k] = musicSymbols[k].Trim();
                upperSymbols[k] = trimmedSymbols[k].ToUpperInvariant();
            }

            for (int i = 0; i < subtitle.Paragraphs.Count; i++)
            {
                Paragraph p = subtitle.Paragraphs[i];
                if (callbacks.AllowFix(p, fixAction))
                {
                    var oldText = p.Text;
                    var newText = oldText;
                    bool containsFontTag = oldText.Contains("<font ", StringComparison.OrdinalIgnoreCase);
                    for (var k = 0; k < trimmedSymbols.Length; k++)
                    {
                        var ms = trimmedSymbols[k];
                        if (ms.Length == 0)
                        {
                            continue;
                        }

                        if (containsFontTag && ms == "#")
                        {
                            var idx = newText.IndexOf('#');
                            while (idx >= 0)
                            {
                                // <font color="#808080">NATIVE HAWAIIAN CHANTING</font>
                                var isInsideFontTag = idx >= 13 && (newText[idx - 1] == '"' && newText.Length > idx + 2 && Uri.IsHexDigit(newText[idx + 1]) && Uri.IsHexDigit(newText[idx + 2]));
                                if (!isInsideFontTag)
                                {
                                    newText = newText.Remove(idx, 1);
                                    newText = newText.Insert(idx, Configuration.Settings.Tools.MusicSymbol);
                                }

                                idx = newText.IndexOf('#', idx + 1);
                            }
                        }
                        else if (ms == "*")
                        {
                            newText = MusicAsterisks.Replace(newText, m => m.Value.Replace("*", Configuration.Settings.Tools.MusicSymbol));
                        }
                        else
                        {
                            var fix = true;
                            if (ms == "#" && newText.Contains("#") && !newText.Contains("# "))
                            {
                                int count = Utilities.CountTagInText(newText, '#');
                                if (count == 1)
                                {
                                    var idx = newText.IndexOf('#');
                                    // newText[idx + 1] only needs idx + 1 <= Length - 1. With
                                    // "- 2" a '#' as the second-to-last character skipped the
                                    // chord guard entirely, so "F#m" became "F(music note)m".
                                    if (idx < newText.Length - 1)
                                    {
                                        if (char.IsLetterOrDigit(newText[idx + 1]))
                                        {
                                            fix = false;
                                        }
                                    }
                                }
                                else if (!newText.EndsWith('#'))
                                {
                                    var idx = newText.IndexOf('#');
                                    int hashTagCount = 0;
                                    while (idx >= 0)
                                    {
                                        if (char.IsLetterOrDigit(newText[idx + 1]))
                                        {
                                            hashTagCount++;
                                        }
                                        idx = newText.IndexOf('#', idx + 1);
                                    }
                                    fix = hashTagCount == 0;
                                }
                            }

                            if (fix)
                            {
                                newText = newText.Replace(ms, Configuration.Settings.Tools.MusicSymbol);
                                newText = newText.Replace(upperSymbols[k], Configuration.Settings.Tools.MusicSymbol);
                            }
                        }
                    }

                    // convert line start & ends with question marks into music symbol
                    if (newText.Contains('?'))
                    {
                        newText = HandleQuestionMarks(newText);
                    }

                    if (newText != oldText && HtmlUtil.RemoveHtmlTags(newText) != HtmlUtil.RemoveHtmlTags(oldText))
                    {
                        p.Text = newText;
                        fixCount++;
                        callbacks.AddFixToListView(p, fixAction, oldText, p.Text);
                    }
                }
            }
            callbacks.UpdateFixStatus(fixCount, Language.FixMusicNotation);
        }

        private static string HandleQuestionMarks(string input)
        {
            var narrator = string.Empty;
            var text = input;

            // jump narrator
            var colonIdx = text.IndexOf(':');
            if (colonIdx > 0 && colonIdx + 1 < text.Length && (text[colonIdx + 1] == ' ' || text[colonIdx + 1] == '?'))
            {
                // jump white space
                narrator = text.Substring(0, colonIdx + 1);
                text = text.Substring(colonIdx + 1).TrimStart();
            }

            if (Utilities.CountTagInText(text, '?') == 1 &&
                Utilities.CountTagInText(input, '?') == 2)
            {
                narrator = string.Empty;
                text = input; // don't skip narrator
            }

            // be stub when looking for question marks
            var noTagsText = HtmlUtil.RemoveHtmlTags(text, true);

            // check if text starts and ends with?
            if (noTagsText.StartsWith('?') && noTagsText.EndsWith('?') && text.Length > 1)
            {
                // find correct start & end question mark position taking tags in consideration
                var startIdx = text.IndexOf('?');
                var endIdx = text.LastIndexOf('?');

                if (startIdx != endIdx)
                {
                    // get pre and post text excluding question marks
                    var preText = text.Substring(0, startIdx);
                    var postText = text.Substring(endIdx + 1);

                    text = text.Substring(startIdx + 1, endIdx - (startIdx + 1));

                    // construct music text and restore preText/postText (mostly tags)
                    text = preText + WrapInMusic(text) + postText;
                }
            }

            // restore narrator
            return (narrator + " " + text).TrimStart();
        }

        private static string WrapInMusic(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return Configuration.Settings.Tools.MusicSymbol + Configuration.Settings.Tools.MusicSymbol;
            }
            return $"{Configuration.Settings.Tools.MusicSymbol} {input.Trim()} {Configuration.Settings.Tools.MusicSymbol}";
        }
    }

}
