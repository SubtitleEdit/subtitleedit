using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class AdobeEncoreLineTabNewLine : SubtitleFormat
    {
        private static readonly Regex RegexTimeCodes = new Regex(@"^\d\d\d\d \d\d:\d\d:\d\d:\d\d \d\d:\d\d:\d\d:\d\d\t", RegexOptions.Compiled);

        public override string Extension => ".txt";

        public override string Name => "Adobe Encore (line#/tabs/n)";

        public override bool IsMine(List<string> lines, string fileName)
        {
            var allText = JoinLines(lines);

            if (allText.Contains(Environment.NewLine + "SP_NUMBER\tSTART\tEND\tFILE_NAME"))
            {
                return false; // SON
            }

            if (allText.Contains(Environment.NewLine + "SP_NUMBER     START        END       FILE_NAME"))
            {
                return false; // SON
            }

            return base.IsMine(lines, fileName);
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            var sb = new StringBuilder();
            int index = 0;
            var language = LanguageAutoDetect.AutoDetectGoogleLanguage(subtitle);
            foreach (Paragraph p in subtitle.Paragraphs)
            {
                index++;
                //0002       00:01:48:22       00:01:52:17      - I need those samples, fast!
                //                                              - Yes, professor.
                string text = p.Text;
                text = text.Replace("<i>", "@Italic@");
                text = text.Replace("</i>", "@Italic@");
                text = HtmlUtil.RemoveHtmlTags(text, true);
                if (Utilities.CountTagInText(text, Environment.NewLine) > 1)
                {
                    text = Utilities.AutoBreakLineMoreThanTwoLines(text, Configuration.Settings.General.SubtitleLineMaximumLength, Configuration.Settings.General.MergeLinesShorterThan, language);
                }

                text = text.Replace(Environment.NewLine, Environment.NewLine + "\t\t\t\t");
                sb.AppendLine($"{index:0000} {EncodeTimeCode(p.StartTime)} {EncodeTimeCode(p.EndTime)}\t{text}");
            }
            return sb.ToString();
        }

        private static string EncodeTimeCode(TimeCode time)
        {
            //00:03:15:22 (last is frame)
            return time.ToHHMMSSFF();
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            //0002       00:01:48:22       00:01:52:17      - I need those samples, fast!
            //                                              - Yes, professor.
            Paragraph p = null;
            string continuationText = string.Empty;
            subtitle.Paragraphs.Clear();
            _errorCount = 0;
            foreach (string line in lines)
            {
                string s = line;
                if (RegexTimeCodes.IsMatch(s))
                {
                    var temp = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (temp.Length > 1)
                    {
                        string start = temp[1];
                        string end = temp[2];

                        string[] startParts = start.Split(SplitCharColon, StringSplitOptions.RemoveEmptyEntries);
                        string[] endParts = end.Split(SplitCharColon, StringSplitOptions.RemoveEmptyEntries);
                        if (startParts.Length == 4 && endParts.Length == 4)
                        {
                            try
                            {
                                string text = s.Remove(0, RegexTimeCodes.Match(s).Length - 1).Trim();
                                if (!text.Contains(Environment.NewLine))
                                {
                                    text = text.Replace("//", Environment.NewLine);
                                }

                                p = new Paragraph(DecodeTimeCodeFramesFourParts(startParts), DecodeTimeCodeFramesFourParts(endParts), text);
                                // The continuation limit historically counts the decoded first line
                                // and the raw text of any subsequent lines.
                                continuationText = DecodeItalicTags(text, true);
                                subtitle.Paragraphs.Add(p);
                            }
                            catch (Exception exception)
                            {
                                _errorCount++;
                                System.Diagnostics.Debug.WriteLine(exception.Message);
                            }
                        }
                    }
                }
                else if (line == "\t\t\t" || line == "\t\t\t\t" || line == "\t\t\t\t\t")
                {
                    // skip empty lines
                }
                else if (line.StartsWith("\t\t\t\t", StringComparison.Ordinal) && p != null)
                {
                    if (continuationText.Length < 200)
                    {
                        var continuation = Environment.NewLine + line.Trim();
                        continuationText = (continuationText + continuation).Trim();
                        p.Text = (p.Text + continuation).Trim();
                    }
                }
                else if (!string.IsNullOrWhiteSpace(line) && p != null)
                {
                    _errorCount++;
                }
            }

            // The closing marker can be on a continuation line.
            foreach (var paragraph in subtitle.Paragraphs)
            {
                paragraph.Text = DecodeItalicTags(paragraph.Text, false);
            }
            subtitle.Renumber();
        }

        private static string DecodeItalicTags(string text, bool firstLine)
        {
            if (!text.Contains("@Italic@"))
            {
                return text;
            }

            bool italicOn = false;
            text = Regex.Replace(text, "@Italic@", _ =>
            {
                italicOn = !italicOn;
                return italicOn ? "<i>" : "</i>";
            });
            if (firstLine)
            {
                return HtmlUtil.FixInvalidItalicTags(text);
            }

            if (!italicOn)
            {
                return text;
            }

            // Only the last opening marker is unmatched. Keep the repair on its line.
            var start = text.LastIndexOf("<i>", StringComparison.Ordinal);
            var end = text.IndexOf(Environment.NewLine, start, StringComparison.Ordinal);
            if (end < 0)
            {
                end = text.Length;
            }

            return end == start + 3 ? text.Remove(start, 3).Trim() : text.Insert(end, "</i>");
        }

    }
}
