using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Nikse.SubtitleEdit.Core.Common
{
    /// <summary>
    /// A piece of an ASSA line drawn at one horizontal scale. <see cref="Text"/> is the raw text of
    /// the piece with the override blocks removed (html tags and \h are left for the caller's own
    /// tag stripping). <see cref="Scale"/> is the width factor relative to the line's style:
    /// 1 for untagged text, 0.5 for {\fs30} on a size-60 style, and so on.
    /// </summary>
    public readonly struct AssaFontScaleRun
    {
        public AssaFontScaleRun(string text, double scale)
        {
            Text = text;
            Scale = scale;
        }

        public string Text { get; }
        public double Scale { get; }
    }

    /// <summary>
    /// Splits ASSA text into lines of runs, each with the width factor its \fs, \fscx and \r
    /// override tags give it, so a "text too wide" check can measure {\fs30}-shrunk text at its
    /// real size (#17444).
    /// </summary>
    public static class AssaFontScaleRuns
    {
        /// <summary>
        /// True when the text has an override block that may change the size of the text.
        /// Cheap pre-check, so callers can keep their plain measuring for everything else.
        /// </summary>
        public static bool HasSizeTags(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("{\\", StringComparison.Ordinal) < 0)
            {
                return false;
            }

            return text.Contains("\\fs", StringComparison.Ordinal) || text.Contains("\\r", StringComparison.Ordinal);
        }

        /// <summary>
        /// The lines of <paramref name="text"/> (split on real line breaks and \N / \n), each as runs
        /// with their width factor. Tag state carries across line breaks, as it does in a renderer.
        /// </summary>
        /// <param name="text">The raw ASSA text.</param>
        /// <param name="styleFontSize">Font size of the line's style (what \fs and \r reset to).</param>
        /// <param name="styleScaleX">ScaleX of the line's style in percent (what \fscx and \r reset to).</param>
        public static List<List<AssaFontScaleRun>> GetLines(string text, double styleFontSize, double styleScaleX)
        {
            var lines = new List<List<AssaFontScaleRun>>();
            var current = new List<AssaFontScaleRun>();
            lines.Add(current);
            if (string.IsNullOrEmpty(text))
            {
                return lines;
            }

            if (styleFontSize <= 0)
            {
                styleFontSize = 1;
            }

            if (styleScaleX <= 0)
            {
                styleScaleX = 100;
            }

            var fontSize = styleFontSize;
            var scaleX = styleScaleX;
            var sb = new StringBuilder();

            void FlushRun()
            {
                if (sb.Length > 0)
                {
                    current.Add(new AssaFontScaleRun(sb.ToString(), fontSize / styleFontSize * (scaleX / styleScaleX)));
                    sb.Clear();
                }
            }

            void NewLine()
            {
                FlushRun();
                current = new List<AssaFontScaleRun>();
                lines.Add(current);
            }

            var i = 0;
            while (i < text.Length)
            {
                var c = text[i];
                if (c == '{' && i + 1 < text.Length && text[i + 1] == '\\')
                {
                    var end = text.IndexOf('}', i + 1);
                    if (end > 0)
                    {
                        var newFontSize = fontSize;
                        var newScaleX = scaleX;
                        ApplyOverrideBlock(text.Substring(i + 1, end - i - 1), styleFontSize, styleScaleX, ref newFontSize, ref newScaleX);
                        if (newFontSize != fontSize || newScaleX != scaleX)
                        {
                            FlushRun();
                            fontSize = newFontSize;
                            scaleX = newScaleX;
                        }

                        i = end + 1;
                        continue;
                    }
                }

                if (c == '\\' && i + 1 < text.Length && (text[i + 1] == 'N' || text[i + 1] == 'n'))
                {
                    NewLine();
                    i += 2;
                    continue;
                }

                if (c == '\r' || c == '\n')
                {
                    NewLine();
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    i++;
                    continue;
                }

                sb.Append(c);
                i++;
            }

            FlushRun();
            return lines;
        }

        /// <summary>
        /// Applies the size tags of one override block (the text between '{' and '}').
        /// Tags inside \t(...) animate towards a value and are ignored - the start size is what
        /// a static width check can use.
        /// </summary>
        private static void ApplyOverrideBlock(string block, double styleFontSize, double styleScaleX, ref double fontSize, ref double scaleX)
        {
            var i = 0;
            while (i < block.Length)
            {
                if (block[i] != '\\')
                {
                    i++;
                    continue;
                }

                // The tag runs to the next backslash outside parentheses.
                var start = i + 1;
                var j = start;
                var depth = 0;
                while (j < block.Length && (depth > 0 || block[j] != '\\'))
                {
                    if (block[j] == '(')
                    {
                        depth++;
                    }
                    else if (block[j] == ')' && depth > 0)
                    {
                        depth--;
                    }

                    j++;
                }

                ApplyTag(block.Substring(start, j - start).Trim(), styleFontSize, styleScaleX, ref fontSize, ref scaleX);
                i = j;
            }
        }

        private static void ApplyTag(string tag, double styleFontSize, double styleScaleX, ref double fontSize, ref double scaleX)
        {
            if (tag.Length == 0)
            {
                return;
            }

            if (tag.StartsWith("fscx", StringComparison.Ordinal))
            {
                scaleX = TryParsePositive(tag.Substring(4), out var value) ? value : styleScaleX;
                return;
            }

            // \fscy (height only), \fsp (letter spacing), \fsvp... do not change the font size.
            if (tag.StartsWith("fsc", StringComparison.Ordinal) || tag.StartsWith("fsp", StringComparison.Ordinal) || tag.StartsWith("fsv", StringComparison.Ordinal))
            {
                return;
            }

            if (tag.StartsWith("fs", StringComparison.Ordinal))
            {
                var arg = tag.Substring(2);
                if (arg.Length == 0)
                {
                    fontSize = styleFontSize;
                }
                else if ((arg[0] == '+' || arg[0] == '-') && double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var delta))
                {
                    // VSFilter's relative \fs+n / \fs-n
                    var size = fontSize + delta;
                    if (size > 0)
                    {
                        fontSize = size;
                    }
                }
                else if (TryParsePositive(arg, out var size))
                {
                    fontSize = size;
                }

                return;
            }

            // \r or \rStyleName - the style's size is the best guess for a named style too.
            if (tag[0] == 'r')
            {
                fontSize = styleFontSize;
                scaleX = styleScaleX;
            }
        }

        private static bool TryParsePositive(string s, out double value)
        {
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value > 0;
        }
    }
}
