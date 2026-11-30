using System;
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
    }
}
