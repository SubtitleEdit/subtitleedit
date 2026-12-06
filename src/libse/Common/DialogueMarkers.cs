using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.Common
{
    /// <summary>
    /// Speaker markers in subtitle text: a dialog dash, a speaker name with a colon, or a bracketed
    /// name at the start of a line. Shared by the auto-break (<see cref="TextSplit"/>) and the
    /// translate engines, which compare a two-speaker source cue with its translation.
    /// </summary>
    public static class DialogueMarkers
    {
        /// <summary>
        /// A speaker name at the start of a line: one or two capitalised words, a colon and a space
        /// ("Erik: ...", "Dr. Jones: ...", "MAN: ..."). Translation models often hand a two-speaker
        /// cue back on one line with both names kept. The second word must be capitalised too, so
        /// "The truth is:" or "Then he said:" never counts; no digit, so a time ("10:30") does not
        /// either, and the space after the colon rules out "http://". A word may end with a period
        /// only as a title ("Dr.", "Mrs.") before a name, so a short sentence such as "Ok." in
        /// "Ok. Inspector: ..." is not taken for the first word of a name.
        /// </summary>
        public static bool StartsWithSpeakerName(ReadOnlySpan<char> line)
        {
            // The pattern is anchored and short, so only the start of the line is copied for it.
            return line.Length > 0 && char.IsUpper(line[0]) &&
                   SpeakerNameRegex.IsMatch(line.Slice(0, Math.Min(line.Length, MarkerMaxLength)).ToString());
        }

        /// <summary>
        /// A speaker marker at the start of a line, in any script: a dialog dash, a speaker name and a
        /// colon (also a CJK name or the full-width colon: "探长：..."), or a bracketed name ("[Anna]
        /// ...", "【安娜】..."). Wider than <see cref="StartsWithSpeakerName"/>, as it is meant for a
        /// source cue: a sound tag in brackets counts too, since the source has a line break there
        /// either way.
        /// </summary>
        public static bool StartsWithMarker(string line)
        {
            var trimmed = (line ?? string.Empty).TrimStart();
            if (trimmed.Length == 0)
            {
                return false;
            }

            if (Dashes.IndexOf(trimmed[0]) >= 0)
            {
                return true;
            }

            return MarkerRegex.IsMatch(trimmed.Length > MarkerMaxLength ? trimmed.Substring(0, MarkerMaxLength) : trimmed);
        }

        /// <summary>
        /// True for a cue of two or more lines that each start with a speaker marker
        /// (<see cref="StartsWithMarker"/>): several speakers, one per line.
        /// </summary>
        public static bool IsDialogue(string text)
        {
            if (string.IsNullOrEmpty(text) || text.CountLines() < 2)
            {
                return false;
            }

            foreach (var line in text.SplitToLines())
            {
                if (!StartsWithMarker(line))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// A translation of a dialogue cue (<paramref name="source"/>, see <see cref="IsDialogue"/>) laid out
        /// like its source, one speaker per line: as it is when it already is, else joined and broken before
        /// each speaker marker that follows a space or a CJK sentence end. The source confirms the change of
        /// speaker, so no sentence end is needed before it, unlike in the auto-break. Null when that does not
        /// give one line per source line, each starting with a marker (a speaker the model dropped, a marker
        /// inside a speaker's line), when it gives two such layouts, or when a line break that would have to
        /// go has Chinese or Japanese text on both sides, which joining would part with a space.
        /// </summary>
        public static string SpeakerPerLine(string translation, string source)
        {
            var sourceText = HtmlUtil.RemoveHtmlTags(source ?? string.Empty, true);
            if (string.IsNullOrWhiteSpace(translation) || !IsDialogue(sourceText))
            {
                return null;
            }

            var lineCount = sourceText.CountLines();
            if (HasSpeakerPerLine(translation, lineCount))
            {
                return translation;
            }

            if (HasBreakInUnspacedText(translation))
            {
                return null;
            }

            var joined = Utilities.UnbreakLine(translation);
            var markers = SpeakerInTextRegex.Matches(joined);
            if (markers.Count != lineCount - 1)
            {
                return null;
            }

            var lines = new List<string>(lineCount);
            var start = 0;
            foreach (Match marker in markers)
            {
                // "Erik: Yes Inspector: Sit down" holds the two-word name "Yes Inspector", so a two-word name
                // may also be the last word of a line and a name. Only one of the two may give a line that
                // starts with a marker: in "Did you see Erik Anna: No" both do, and the speaker is not known.
                var next = marker.Index;
                var secondWord = SecondWordIndex(joined, marker);
                if (secondWord >= 0)
                {
                    var asName = StartsWithMarker(HtmlUtil.RemoveHtmlTags(joined.Substring(start, next - start), true).TrimEnd());
                    var asWord = StartsWithMarker(HtmlUtil.RemoveHtmlTags(joined.Substring(start, secondWord - start), true).TrimEnd());
                    if (asName == asWord)
                    {
                        return null;
                    }

                    next = asName ? next : secondWord;
                }

                lines.Add(joined.Substring(start, next - start).TrimEnd());
                start = next;
            }

            lines.Add(joined.Substring(start));
            var split = string.Join(Environment.NewLine, lines);
            return HasSpeakerPerLine(split, lineCount) ? split : null;
        }

        private static bool HasSpeakerPerLine(string text, int lineCount)
        {
            var lines = HtmlUtil.RemoveHtmlTags(text, true).SplitToLines();
            return lines.Count == lineCount && lines.TrueForAll(StartsWithMarker);
        }

        // A line break with Chinese or Japanese text on both sides: joining the lines would put a space there.
        private static bool HasBreakInUnspacedText(string text)
        {
            var lines = HtmlUtil.RemoveHtmlTags(text, true).SplitToLines();
            for (var i = 1; i < lines.Count; i++)
            {
                var end = lines[i - 1].TrimEnd();
                var start = lines[i].TrimStart();
                if (end.Length > 0 && start.Length > 0 && IsUnspaced(end[end.Length - 1]) && IsUnspaced(start[0]))
                {
                    return true;
                }
            }

            return false;
        }

        // CJK script, Katakana (not in CalcCjk.IsCjk) or a full-width form ("？", "："), which is written
        // without spaces around it.
        private static bool IsUnspaced(char c) => CalcCjk.IsCjk(c) || c >= '\u30A0' && c <= '\u30FF' || c >= '\uFF00' && c <= '\uFFEF';

        // Where the second word of a two-word name starts ("Yes Inspector: "), or -1: a one-word name, a
        // title and a name ("Dr. Jones: "), a bracketed or CJK name, a dash, or two words after a sentence
        // end, which start a line ("Where were you? Officer Wang: ").
        private static int SecondWordIndex(string text, Match marker)
        {
            var value = marker.Value;
            var space = value.IndexOf(' ');
            var colon = value.IndexOfAny(Colons);
            var before = text.Substring(0, marker.Index).TrimEnd();
            return value.IndexOf('.') < 0 && space > 0 && space < colon &&
                   (before.Length == 0 || SentenceEnds.IndexOf(before[before.Length - 1]) < 0)
                ? marker.Index + space + 1
                : -1;
        }

        private static readonly char[] Colons = { ':', '：' };

        private const string SentenceEnds = ".?!…。？！";

        /// <summary>
        /// The number of speaker names and bracketed names in a translated line: at its start and
        /// after a space or a CJK sentence end. A model that puts two speakers on one line mostly
        /// keeps both names; a line with fewer names than the cue has speakers may have lost one.
        /// </summary>
        public static int CountSpeakerNames(string text)
        {
            return string.IsNullOrEmpty(text) ? 0 : NameInTextRegex.Matches(text).Count;
        }

        /// <summary>
        /// True when <see cref="CountSpeakerNames"/> and <see cref="StartsWithMarker"/> can see the
        /// names in a translated text: its first letter is a capital, or Chinese, Japanese or Korean.
        /// Names in Arabic, Hebrew, Persian, Thai, Hindi or Georgian have no capitals, so a name
        /// count there says nothing about a missing speaker.
        /// </summary>
        public static bool CanCountSpeakerNames(string text)
        {
            foreach (var c in text ?? string.Empty)
            {
                if (char.IsLetter(c))
                {
                    return char.IsUpper(c) ||
                           c >= 0x4E00 && c <= 0x9FFF || // CJK unified ideographs
                           c >= 0x3040 && c <= 0x30FF || // Hiragana, Katakana
                           c >= 0xAC00 && c <= 0xD7AF;   // Hangul syllables
                }
            }

            return false;
        }

        private const string Dashes = "-–—−";

        // Two words of up to 15 characters, the space between them, the colon and the space after it.
        private const int MarkerMaxLength = 33;

        // Either a title with a period and a name ("Dr. Jones"), or one or two words without a period.
        private const string LatinName =
            @"(?:(?i:Dr|Mr|Mrs|Ms|Mme|Mlle|Prof|St|Sr|Jr|Sgt|Lt|Capt|Col|Gen|Rev|Fr|Hr)\. \p{Lu}[\p{L}'’\-]{0,14}" +
            @"|\p{Lu}[\p{L}'’\-]{0,14}(?: \p{Lu}[\p{L}'’\-]{0,14})?)";

        // A name in Chinese, Japanese or Korean script (no digits), with either colon; no space follows it.
        private const string CjkName = @"[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}·]{1,8}[：:]";

        private const string Bracketed = @"(?:【[^】\d]{1,12}】|\[[^\]\d]{1,20}\])";

        private static readonly Regex SpeakerNameRegex = new Regex(
            "^" + LatinName + @":\s",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex MarkerRegex = new Regex(
            "^(?:" + LatinName + @"(?::\s|：)|" + CjkName + "|" + Bracketed + ")",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // At the start, or after white space or a CJK sentence end.
        private static readonly Regex NameInTextRegex = new Regex(
            @"(?<![^\s。？！…」』])(?:" + LatinName + @"(?::\s|：)|" + CjkName + "|" + Bracketed + ")",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // A marker after white space or a CJK sentence end, never at the start: a dialog dash or a name before a
        // word that is not lowercase ("- to the store" and "told Erik: go home" go on with the same sentence),
        // a CJK name, or a bracketed name. A dash counts only when it is written against the next word ("-Then")
        // or follows a sentence end ("car. – Then"): one with a space on both sides and no sentence end before it
        // is punctuation ("I was going to – Never mind", the German and Danish dash), and a dash before a digit
        // is a range ("5 - 10").
        private static readonly Regex SpeakerInTextRegex = new Regex(
            @"(?<=[\s。？！…」』])(?:(?:(?<=[.?!…。？！」』]\s*)[-–—−] ?|[-–—−])(?=[^\s\p{Ll}\p{Nd}\-–—−])|" + LatinName + @"(?::\s|：)(?!\s*\p{Ll})|" + CjkName + "|" + Bracketed + ")",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }
}
