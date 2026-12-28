using Nikse.SubtitleEdit.Core.Common;
using System;

namespace Nikse.SubtitleEdit.Core.Forms.FixCommonErrors
{
    public static class DialogDashStyle
    {
        // Count only two speakers with matching markers and letter-initial speech.
        // Numeric lines must never supply evidence for removing their own sign.
        public static bool UsesNoSpace(Subtitle subtitle)
        {
            var spaced = 0;
            var unspaced = 0;
            foreach (var p in subtitle.Paragraphs)
            {
                if (string.IsNullOrEmpty(p.Text) || !p.Text.Contains('\n'))
                {
                    continue;
                }

                var lines = HtmlUtil.RemoveHtmlTags(p.Text, true).SplitToLines();
                if (lines.Count != 2)
                {
                    continue;
                }

                var first = lines[0].AsSpan().TrimStart();
                var second = lines[1].AsSpan().TrimStart();
                if (first.Length < 2 || second.Length < 2 || first[0] != second[0] ||
                    "-‐‑‒–—―".IndexOf(first[0]) < 0)
                {
                    continue;
                }

                if (char.IsLetter(first[1]) && char.IsLetter(second[1]))
                {
                    unspaced++;
                }
                else if (StartsWithSpacedWord(first) && StartsWithSpacedWord(second))
                {
                    spaced++;
                }
            }

            // Require at least two examples and a clear preference before risking a sign change.
            return unspaced >= 2 && unspaced >= 2 * spaced;
        }

        private static bool StartsWithSpacedWord(ReadOnlySpan<char> line)
        {
            var word = line.Slice(1).TrimStart();
            return char.IsWhiteSpace(line[1]) && !word.IsEmpty && char.IsLetter(word[0]);
        }

        internal static bool KeepMinus(ReadOnlySpan<char> line, bool noSpace)
        {
            if (line.Length < 2)
            {
                return false;
            }

            if (char.IsDigit(line[1]))
            {
                return line[0] == '−' || !noSpace && "-‐‑‒–".IndexOf(line[0]) >= 0;
            }

            // In unspaced dialogue, removing the outer dash of "- -10" would expose
            // the sign to removal by the next rule or pass. Leave both intact.
            var rest = line.Slice(1).TrimStart();
            return noSpace && rest.Length >= 2 && "-‐‑‒–".IndexOf(rest[0]) >= 0 && char.IsDigit(rest[1]);
        }
    }
}
