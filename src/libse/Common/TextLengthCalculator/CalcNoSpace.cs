using System.Globalization;

namespace Nikse.SubtitleEdit.Core.Common.TextLengthCalculator
{
    public class CalcNoSpace : ICalcLength
    {
        /// <summary>
        /// Calculate all text excluding space (tags are not counted).
        /// </summary>
        public decimal CountCharacters(string text, bool forCps)
        {
            var s = CalcFactory.RemoveTags(text);

            // Fast path: both chars of the "\r\n" the probe lets through are controls and so
            // are not counted here either way, matching the element != "\r\n" test below.
            if (TextElements.AreAllSingleChar(s, out _))
            {
                var simpleLength = 0;
                foreach (var c in s)
                {
                    if (!char.IsControl(c) && c != ' ')
                    {
                        simpleLength++;
                    }
                }

                return simpleLength;
            }

            const char zeroWidthSpace = '\u200B';
            const char zeroWidthNoBreakSpace = '\uFEFF';
            var length = 0;
            for (var en = StringInfo.GetTextElementEnumerator(s); en.MoveNext();)
            {
                var element = en.GetTextElement();
                if (element.Length == 1)
                {
                    var ch = element[0];
                    if (!char.IsControl(ch) &&
                        ch != zeroWidthSpace &&
                        ch != zeroWidthNoBreakSpace &&
                        ch != ' ' &&
                        ch != '\u200E' &&
                        ch != '\u200F' &&
                        ch != '\u202A' &&
                        ch != '\u202B' &&
                        ch != '\u202C' &&
                        ch != '\u202D' &&
                        ch != '\u202E' &&
                        ch != '\u2060' &&
                        ch != '\u2066' &&
                        ch != '\u2067' &&
                        ch != '\u2068' &&
                        ch != '\u2069')
                    {
                        length++;
                    }
                }
                else
                {
                    if (element != "\r\n")
                    {
                        length++;
                    }
                }
            }

            return length;
        }
    }
}
