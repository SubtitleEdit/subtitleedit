using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class NVivoTranscript : SubtitleFormat
    {
        private const string Fraction = @"[.,][0-9]{1,3}";
        private const string TimePattern = @"^(?:[0-9]{1,2}:)?[0-9]{2}:[0-9]{2}(?:" + Fraction + ")?";
        private const string Speaker = @"\t[A-Z\d]+:\t";
        private static readonly Regex RegexTimeCode = new Regex(TimePattern + Speaker, RegexOptions.Compiled);
        private static readonly Regex RegexStrictTimeCode = new Regex(@"^(?:[0-9]{2}:)?[0-9]{2}:[0-9]{2}" + Speaker, RegexOptions.Compiled);
        private static readonly Regex RegexTimestampOnly = new Regex(TimePattern + "$", RegexOptions.Compiled);
        private static readonly Regex RegexEndTime = new Regex(@"^(?:[0-9]{1,2}:)?[0-5][0-9]:[0-5][0-9](?:" + Fraction + ")?$", RegexOptions.Compiled);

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
            // Without a fraction these rows would all match Unknown 59 on reopening.
            var keepZeroFraction = subtitle.Paragraphs.TrueForAll(p => p.NVivoHasExplicitEndTime &&
                p.StartTime.Hours >= 10 && p.StartTime.Milliseconds == 0 && p.EndTime.Milliseconds == 0);
            var sb = new StringBuilder();
            foreach (var p in subtitle.Paragraphs)
            {
                sb.Append($"{EncodeTimeCode(p.StartTime, keepZeroFraction: keepZeroFraction)}\t{GetActor(p)}\t{p.Text.Replace(Environment.NewLine, " ")}");
                if (p.NVivoHasExplicitEndTime && p.DurationTotalMilliseconds > 0)
                {
                    var minimumEnd = Math.Floor(p.StartTime.TotalMilliseconds) + 1;
                    var end = p.EndTime.TotalMilliseconds < minimumEnd ? new TimeCode(minimumEnd) : p.EndTime;
                    sb.Append('\t').Append(EncodeTimeCode(end, isEnd: true));
                }

                sb.AppendLine();
            }

            return sb.ToString().Trim();
        }

        private static string GetActor(Paragraph paragraph)
        {
            return string.IsNullOrEmpty(paragraph.Actor) ? "UNKNOWN1:" : paragraph.Actor;
        }

        private static string EncodeTimeCode(TimeCode timeCode, bool isEnd = false, bool keepZeroFraction = false)
        {
            var hours = isEnd ? $"{timeCode.Hours:00}:" : timeCode.Hours > 0 ? $"{timeCode.Hours}:" : "";
            var fraction = keepZeroFraction || timeCode.Milliseconds != 0 ? $".{timeCode.Milliseconds:000}" : "";
            return $"{hours}{timeCode.Minutes:00}:{timeCode.Seconds:00}{fraction}";
        }

        private static double ParseTimeCode(string value)
        {
            return value.Contains('.') || value.Contains(',')
                ? TimeCode.ParseToMilliseconds(value)
                : TimeCode.ParseHHMMSSToMilliseconds(value.Length == 5 ? "00:" + value : value);
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            LoadTranscript(subtitle, lines, GetTranscriptLength(lines), strict: false);
        }

        private void LoadTranscript(Subtitle subtitle, List<string> lines, int length, bool strict)
        {
            _errorCount = 0;
            var timeCodePattern = strict ? RegexStrictTimeCode : RegexTimeCode;
            for (var i = 0; i < length; i++)
            {
                var s = lines[i].Trim();
                if (timeCodePattern.IsMatch(s))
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
            var start = ParseTimeCode(timeCode);
            var paragraph = new Paragraph(text, start, 0) { Actor = speaker };
            // Only a separate final column can be an end time. Keep other tabs in the dialogue.
            var tab = text.LastIndexOf('\t');
            if (tab > 0)
            {
                var last = text.Substring(tab + 1).Trim();
                // A bare MM:SS column can be dialogue (e.g. "Meet at" followed by "12:30").
                if (last.Length > 5 && RegexEndTime.IsMatch(last))
                {
                    var end = ParseTimeCode(last);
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
