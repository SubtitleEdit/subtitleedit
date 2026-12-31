using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class NVivoTranscript : SubtitleFormat
    {
        private const string Header = "Timespan\tSpeaker\tContent";
        private const string Fraction = @"[.,][0-9]{1,3}";
        private const string TimePattern = @"(?:[0-9]{1,4}:)?[0-9]{2}:[0-9]{2}(?:" + Fraction + ")?";
        private const string SpanPattern = TimePattern + @" *[-/] *" + TimePattern;
        private const string Speaker = @"[A-Z\d]+:";
        private static readonly Regex RegexSpeaker = new Regex("^" + Speaker + "$", RegexOptions.Compiled);
        private static readonly Regex RegexTimeCode = new Regex("^(?:" + TimePattern + @"\t" + Speaker + "|" + SpanPattern + @"\t[^\t]*)\t", RegexOptions.Compiled);
        private static readonly Regex RegexHeaderRow = new Regex("^(?:" + TimePattern + "|" + SpanPattern + @")\t[^\t]*\t", RegexOptions.Compiled);
        private static readonly Regex RegexStrictTimeCode = new Regex(@"^(?:[0-9]{2}:)?[0-9]{2}:[0-9]{2}\t" + Speaker + @"\t", RegexOptions.Compiled);
        private static readonly Regex RegexTimestampOnly = new Regex("^" + TimePattern + "$", RegexOptions.Compiled);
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
            var header = FindHeader(lines);
            var strict = header < 0 && UseStrictDetection(lines, length);
            var subtitle = new Subtitle();
            LoadTranscript(subtitle, lines, strict ? lines.Count : length, header, strict);
            return subtitle.Paragraphs.Count > _errorCount;
        }

        private static int FindHeader(List<string> lines)
        {
            var first = lines.FindIndex(line => !string.IsNullOrWhiteSpace(line));
            return first >= 0 && string.Equals(lines[first].Trim(), Header, StringComparison.OrdinalIgnoreCase) ? first : -1;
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
            var tenths = Configuration.Settings.SubtitleSettings.NVivoExportTenths;
            var sb = new StringBuilder();
            var hasHeader = subtitle.Header == Header ||
                            subtitle.Paragraphs.Exists(p => !string.IsNullOrEmpty(p.Actor) && !RegexSpeaker.IsMatch(p.Actor));
            if (hasHeader)
            {
                sb.AppendLine(Header);
            }

            foreach (var p in subtitle.Paragraphs)
            {
                // NVivo maps a single timespan field and expects the same column count on every row.
                var hasSpan = p.NVivoHasExplicitEndTime && p.DurationTotalMilliseconds > 0;
                var start = tenths ? RoundToTenth(p.StartTime, reserveEnd: hasSpan) : p.StartTime;
                sb.Append(EncodeTimeCode(start, hasSpan || hasHeader, tenths));
                if (hasSpan)
                {
                    // Keep a positive span even when both endpoints round to the same tick.
                    var minimumEnd = Math.Floor(start.TotalMilliseconds) + (tenths ? 100 : 1);
                    var end = tenths ? RoundToTenth(p.EndTime) : p.EndTime;
                    if (end.TotalMilliseconds < minimumEnd)
                    {
                        end = new TimeCode(minimumEnd);
                    }

                    sb.Append('-').Append(EncodeTimeCode(end, true, tenths));
                }

                var actor = !hasHeader && !hasSpan && string.IsNullOrEmpty(p.Actor) ? "UNKNOWN1:" : p.Actor ?? "";
                sb.Append('\t').Append(SingleField(actor)).Append('\t').AppendLine(SingleField(p.Text));
            }

            return sb.ToString().TrimEnd('\r', '\n');
        }

        private static string SingleField(string value)
        {
            return value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }

        private static TimeCode RoundToTenth(TimeCode timeCode, bool reserveEnd = false)
        {
            // Going past the last representable tenth would format as 00:00:00.0.
            var lastTenth = Math.Floor(TimeCode.MaxSupportedTotalMilliseconds / 100) - (reserveEnd ? 1 : 0);
            var tenths = Math.Round(timeCode.TotalMilliseconds / 100, MidpointRounding.AwayFromZero);
            return new TimeCode(Math.Min(tenths, lastTenth) * 100);
        }

        private static string EncodeTimeCode(TimeCode timeCode, bool fullHours, bool tenths)
        {
            if (tenths)
            {
                return $"{timeCode.Hours:00}:{timeCode.Minutes:00}:{timeCode.Seconds:00}.{timeCode.Milliseconds / 100}";
            }

            var hours = fullHours ? $"{timeCode.Hours:00}:" : timeCode.Hours > 0 ? $"{timeCode.Hours}:" : "";
            var fraction = timeCode.Milliseconds != 0 ? $".{timeCode.Milliseconds:000}" : "";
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
            LoadTranscript(subtitle, lines, GetTranscriptLength(lines), FindHeader(lines), strict: false);
        }

        private void LoadTranscript(Subtitle subtitle, List<string> lines, int length, int header, bool strict)
        {
            _errorCount = 0;
            if (header >= 0)
            {
                subtitle.Header = Header;
            }

            var timeCodePattern = header >= 0 ? RegexHeaderRow : strict ? RegexStrictTimeCode : RegexTimeCode;
            for (var i = header + 1; i < length; i++)
            {
                var s = lines[i].Trim();
                if (timeCodePattern.IsMatch(s))
                {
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
            // Speakers can share a timestamp. Infer their ends from the next distinct start.
            Paragraph next = null;
            for (var i = subtitle.Paragraphs.Count - 1; i >= 0; i--)
            {
                var paragraph = subtitle.Paragraphs[i];
                var following = subtitle.GetParagraphOrDefault(i + 1);
                if (following != null && following.StartTime.TotalMilliseconds != paragraph.StartTime.TotalMilliseconds)
                {
                    next = following;
                }

                // Preserve transcript punctuation spacing while discarding invisible padding.
                paragraph.Text = paragraph.Text.Replace('\t', ' ').Trim('\u200B', '\uFEFF', '\u009D');
                paragraph.Text = Utilities.AutoBreakLine(paragraph.Text, language);
                if (paragraph.NVivoHasExplicitEndTime)
                {
                    continue;
                }

                if (next != null && next.StartTime.TotalMilliseconds > paragraph.StartTime.TotalMilliseconds)
                {
                    paragraph.EndTime.TotalMilliseconds = Math.Max(paragraph.StartTime.TotalMilliseconds + 1, next.StartTime.TotalMilliseconds - 1);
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
            var separator = timeCode.IndexOf('-');
            if (separator < 0)
            {
                separator = timeCode.IndexOf('/');
            }

            var start = ParseTimeCode(separator < 0 ? timeCode : timeCode.Substring(0, separator).TrimEnd());
            if (separator >= 0)
            {
                var end = ParseTimeCode(timeCode.Substring(separator + 1).TrimStart());
                return new Paragraph(text, start, end) { Actor = speaker, NVivoHasExplicitEndTime = end > start };
            }

            // Older Subtitle Edit exports stored explicit ends in a fourth column.
            var paragraph = new Paragraph(text, start, 0) { Actor = speaker };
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
