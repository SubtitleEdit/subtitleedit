using System;

namespace Nikse.SubtitleEdit.Core.Common
{
    public static class MergeShortLinesUtils
    {
        public static Subtitle MergeShortLinesInSubtitle(Subtitle subtitle, double maxMillisecondsBetweenLines, int maxCharacters, bool onlyContinuousLines)
        {
            var language = LanguageAutoDetect.AutoDetectGoogleLanguage(subtitle);
            var mergedSubtitle = new Subtitle();
            var lastMerged = false;
            Paragraph p = null;
            for (var i = 1; i < subtitle.Paragraphs.Count; i++)
            {
                if (!lastMerged)
                {
                    p = new Paragraph(subtitle.GetParagraphOrDefault(i - 1));
                    mergedSubtitle.Paragraphs.Add(p);
                }
                var next = subtitle.GetParagraphOrDefault(i);
                if (next != null)
                {
                    if (Utilities.QualifiesForMerge(p, next, maxMillisecondsBetweenLines, maxCharacters, onlyContinuousLines))
                    {
                        // Matching first and last tags alone do not prove that the style
                        // covers the whole cue. A partial span must keep both its tags.
                        var left = p.Text.TrimEnd();
                        var right = next.Text.TrimStart();
                        var first = SubtitleMarkup.SplitWrappers(left);
                        var second = SubtitleMarkup.SplitWrappers(right);
                        var joined = first.Prefix.Length > 0 && first.Prefix == second.Prefix && first.Suffix == second.Suffix
                            ? first.Prefix + first.Text + Environment.NewLine + second.Text + first.Suffix
                            : SubtitleMarkup.JoinFontSpans(left, right, Environment.NewLine);
                        p.Text = Utilities.AutoBreakLine(joined, language);
                        p.EndTime = next.EndTime;
                        lastMerged = true;
                    }
                    else
                    {
                        lastMerged = false;
                    }
                }
                else
                {
                    lastMerged = false;
                }
            }

            if (!lastMerged && subtitle.Paragraphs.Count > 0)
            {
                mergedSubtitle.Paragraphs.Add(new Paragraph(subtitle.GetParagraphOrDefault(subtitle.Paragraphs.Count - 1)));
            }

            return mergedSubtitle;
        }

        public static string GetEndTag(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            text = text.Trim();
            if (!text.EndsWith('>'))
            {
                return string.Empty;
            }

            var endTag = string.Empty;
            var start = text.LastIndexOf("</", StringComparison.Ordinal);
            if (start > 0 && start >= text.Length - 8)
            {
                endTag = text.Substring(start);
            }
            return endTag;
        }

        public static string GetStartTag(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            text = text.Trim();
            if (!text.StartsWith('<'))
            {
                return string.Empty;
            }

            var startTag = string.Empty;
            var end = text.IndexOf('>');
            if (end > 0 && end < 25)
            {
                startTag = text.Substring(0, end + 1);
            }

            return startTag;
        }
    }
}
