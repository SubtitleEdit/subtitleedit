using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Enums;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class WhisperRaw : SubtitleFormat
    {
        // Whisper omits zero hours on each timestamp independently, even within one segment.
        private const string Timestamp = @"(?:\d\d:)?\d\d:\d\d[.,]\d\d\d";
        private static readonly Regex TimeRegex = new Regex(@"^\[(" + Timestamp + ") --> (" + Timestamp + @")\]", RegexOptions.Compiled);

        public override string Extension => ".txt";
        public override string Name => "Whisper Raw";

        public override string ToText(Subtitle subtitle, string title)
        {
            var sb = new StringBuilder();
            const string writeFormat = "[{0} --> {1}]   {2}";
            foreach (var p in subtitle.Paragraphs)
            {
                sb.AppendLine(string.Format(writeFormat, EncodeEndTimeCode(p.StartTime), EncodeEndTimeCode(p.EndTime), HtmlUtil.RemoveHtmlTags(p.Text.Replace(Environment.NewLine, " "), true)));
                sb.AppendLine();
            }

            return sb.ToString();
        }

        private static string EncodeEndTimeCode(TimeCode time)
        {
            return $"{time}";
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            subtitle.Paragraphs.Clear();
            _errorCount = 0;
            foreach (var line in lines)
            {
                var trimmedLine = line.Trim();
                if (trimmedLine.StartsWith('['))
                {
                    var match = TimeRegex.Match(trimmedLine);
                    if (match.Success)
                    {
                        var text = trimmedLine.Substring(match.Length).Trim();
                        if (!string.IsNullOrEmpty(text))
                        {
                            subtitle.Paragraphs.Add(new Paragraph(text, GetMs(match.Groups[1].Value), GetMs(match.Groups[2].Value)));
                        }
                    }
                }
            }

            subtitle.Sort(SubtitleSortCriteria.StartTime);
            subtitle.Renumber();
        }

        private static double GetMs(string timeCode)
        {
            return TimeCode.ParseToMilliseconds(timeCode);
        }
    }
}
