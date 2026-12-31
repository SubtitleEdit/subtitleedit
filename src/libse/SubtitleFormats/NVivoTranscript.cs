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
        private static readonly Regex RegexEndTime = new Regex(@"^[0-9]{1,2}:[0-5][0-9]:[0-5][0-9]$", RegexOptions.Compiled);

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
            var length = GetTranscriptLength(lines);
            var strict = UseStrictDetection(lines, length);
            var subtitle = new Subtitle();
            LoadTranscript(subtitle, lines, strict ? lines.Count : length, strict);
            return subtitle.Paragraphs.Count > _errorCount;
        }

        private static bool UseStrictDetection(List<string> lines, int length)
        {
            var allUnknown59 = true;
            for (var i = 0; i < length; i++)
            {
                var s = lines[i].Trim();
                if (s.Length == 0)
                {
                    continue;
                }

                if (!RegexTimeCode.IsMatch(s))
                {
                    // Keep the original detection rules for mixed formats.
                    return true;
                }

                allUnknown59 = allUnknown59 && UnknownSubtitle59.RegexTimeCodes.IsMatch(s);
            }

            // Defer to Unknown 59 only when every cue matches its two-timestamp layout.
            return allUnknown59;
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            var sb = new StringBuilder();
            foreach (var p in subtitle.Paragraphs)
            {
                sb.Append($"{EncodeTimeCode(p.StartTime)}\t{GetActor(p)}\t{p.Text.Replace(Environment.NewLine, " ")}");
                if (p.NVivoHasExplicitEndTime && p.DurationTotalMilliseconds > 0)
                {
                    // The reader requires an hour field and an end later than the exported start.
                    var minimumEnd = Math.Floor(p.StartTime.TotalSeconds) + 1;
                    var end = p.EndTime.TotalSeconds < minimumEnd ? TimeCode.FromSeconds(minimumEnd) : p.EndTime;
                    sb.Append($"\t{end.Hours:00}:{end.Minutes:00}:{end.Seconds:00}");
                }

                sb.AppendLine();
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
                        subtitle.Paragraphs.Add(GetParagraph(fields[0], fields[1], fields[2].Trim()));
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

            var language = LanguageAutoDetect.AutoDetectGoogleLanguage(subtitle);
            for (var i = 0; i < subtitle.Paragraphs.Count; i++)
            {
                var paragraph = subtitle.Paragraphs[i];
                paragraph.Text = Utilities.RemoveUnneededSpaces(paragraph.Text, language);
                paragraph.Text = Utilities.AutoBreakLine(paragraph.Text, language);
                if (paragraph.NVivoHasExplicitEndTime)
                {
                    continue;
                }

                var next = subtitle.GetParagraphOrDefault(i + 1);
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
            }

            subtitle.RemoveEmptyLines();
            subtitle.Renumber();
        }

        private static Paragraph GetParagraph(string timeCode, string speaker, string text)
        {
            var start = TimeCode.ParseHHMMSSToMilliseconds(timeCode.Length == 5 ? "00:" + timeCode : timeCode);
            var paragraph = new Paragraph(text, start, 0) { Actor = speaker };
            // Only a separate final column can be an end time. Keep other tabs in the dialogue.
            var tab = text.LastIndexOf('\t');
            if (tab > 0)
            {
                var last = text.Substring(tab + 1).Trim();
                if (RegexEndTime.IsMatch(last))
                {
                    var end = TimeCode.ParseHHMMSSToMilliseconds(last);
                    if (end > start)
                    {
                        paragraph.NVivoHasExplicitEndTime = true;
                        paragraph.EndTime.TotalMilliseconds = end;
                        paragraph.Text = text.Substring(0, tab).TrimEnd();
                    }
                }
            }

            return paragraph;
        }
    }
}
