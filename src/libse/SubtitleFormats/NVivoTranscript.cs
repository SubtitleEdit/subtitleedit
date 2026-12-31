using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class NVivoTranscript : SubtitleFormat
    {
        private const string TimePattern = @"^(?:[0-9]{1,2}:)?[0-9]{2}:[0-9]{2}";
        private static readonly Regex RegexTimeCode = new Regex(TimePattern + @"\t[A-Z\d]+:\t", RegexOptions.Compiled);
        private static readonly Regex RegexTimestampOnly = new Regex(TimePattern + "$", RegexOptions.Compiled);

        public override string Extension => ".txt";

        public override string Name => "nVivo transcript";

        private static int GetTranscriptLength(List<string> lines)
        {
            // A final timestamp without a speaker or dialogue can mark the end of the transcript.
            var last = lines.FindLastIndex(line => !string.IsNullOrWhiteSpace(line));
            return last >= 0 && RegexTimestampOnly.IsMatch(lines[last].Trim()) ? last : lines.Count;
        }

        public override bool IsMine(List<string> lines, string fileName)
        {
            // Use the original detection rules for mixed transcripts and for rows
            // that might have an explicit end time in the last column (Unknown 59).
            var length = GetTranscriptLength(lines);
            var strict = lines.FindIndex(0, length, line =>
            {
                var s = line.Trim();
                return s.Length > 0 && (!RegexTimeCode.IsMatch(s) || UnknownSubtitle59.RegexTimeCodes.IsMatch(s));
            }) >= 0;
            var subtitle = new Subtitle();
            LoadTranscript(subtitle, lines, strict ? lines.Count : length, strict);
            return subtitle.Paragraphs.Count > _errorCount;
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            var sb = new StringBuilder();
            foreach (var p in subtitle.Paragraphs)
            {
                sb.AppendLine($"{EncodeTimeCode(p.StartTime)}\t{GetActor(p)}\t{p.Text.Replace(Environment.NewLine, " ")}");
            }

            return sb.ToString().Trim();
        }

        private static string GetActor(Paragraph paragraph)
        {
            return string.IsNullOrEmpty(paragraph.Actor) ? "UNKNOWN1:" : paragraph.Actor;
        }

        private static string EncodeTimeCode(TimeCode timeCode)
        {
            if (timeCode.Hours > 0)
            {
                return $"{timeCode.Hours}:{timeCode.Minutes:00}:{timeCode.Seconds:00}";
            }

            return $"{timeCode.Minutes:00}:{timeCode.Seconds:00}";
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            LoadTranscript(subtitle, lines, GetTranscriptLength(lines), strict: false);
        }

        private void LoadTranscript(Subtitle subtitle, List<string> lines, int length, bool strict)
        {
            _errorCount = 0;
            for (var i = 0; i < length; i++)
            {
                var s = lines[i].Trim();
                if (RegexTimeCode.IsMatch(s) && (!strict || s[1] != ':'))
                {
                    // The writer leaves tabs in the dialogue and does not pad hours.
                    var fields = strict ? s.Split('\t') : s.Split('\t', 3);
                    if (fields.Length == 3)
                    {
                        var time = fields[0].Length == 5 ? "00:" + fields[0] : fields[0];
                        subtitle.Paragraphs.Add(GetParagraph(time + ":00", fields[1], fields[2].Trim()));
                    }
                }
                else if (s.Length > 0)
                {
                    _errorCount++;
                }

                if (_errorCount > 10)
                {
                    return;
                }
            }

            var index = 1;
            var language = LanguageAutoDetect.AutoDetectGoogleLanguage(subtitle);
            foreach (var paragraph in subtitle.Paragraphs)
            {
                paragraph.Text = Utilities.RemoveUnneededSpaces(paragraph.Text, language);
                paragraph.Text = Utilities.AutoBreakLine(paragraph.Text, language);
                paragraph.EndTime.TotalMilliseconds = paragraph.StartTime.TotalMilliseconds + Utilities.GetOptimalDisplayMilliseconds(paragraph.Text);

                var next = subtitle.GetParagraphOrDefault(index);
                if (next != null)
                {
                    paragraph.EndTime.TotalMilliseconds = next.StartTime.TotalMilliseconds - 1;
                }
                else
                {
                    paragraph.EndTime.TotalMilliseconds = paragraph.StartTime.TotalMilliseconds + Configuration.Settings.General.NewEmptyDefaultMs;
                }

                if (paragraph.DurationTotalMilliseconds > Configuration.Settings.General.SubtitleMaximumDisplayMilliseconds)
                {
                    paragraph.EndTime.TotalMilliseconds = paragraph.StartTime.TotalMilliseconds + Utilities.GetOptimalDisplayMilliseconds(paragraph.Text);
                }

                index++;
            }

            subtitle.RemoveEmptyLines();
            subtitle.Renumber();
        }

        private static Paragraph GetParagraph(string timeCode, string speaker, string text)
        {
            var tc = DecodeTimeCodeFramesFourParts(timeCode.Split(':'));
            return new Paragraph
            {
                StartTime = tc,
                Text = text,
                Actor = speaker,
            };
        }
    }
}
