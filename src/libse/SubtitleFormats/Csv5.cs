using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class Csv5 : SubtitleFormat
    {
        private const string Separator = ",";
        private static readonly Regex TimeCodeRegex = new Regex(@"^\d\d:\d\d:\d\d\.\d\d$", RegexOptions.Compiled);
        private static readonly char[] TimeCodeSplitChars = { ':', '.' };

        public override string Extension => ".csv";

        public override string Name => "Csv5";

        public override bool IsMine(List<string> lines, string fileName)
        {
            if (!string.IsNullOrEmpty(fileName) && !fileName.EndsWith(".csv", StringComparison.InvariantCultureIgnoreCase))
            {
                return false;
            }
            return base.IsMine(lines, fileName);
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            const string format = "{1}{0}{2}{0}{3}";
            var sb = new StringBuilder();
            foreach (var p in subtitle.Paragraphs)
            {
                string text = p.Text.Replace(Environment.NewLine, "///");
                if (text.Contains(',') || text.Contains('"') || (text.Length > 0 && char.IsWhiteSpace(text[text.Length - 1])))
                {
                    text = "\"" + text.Replace("\"", "\"\"") + "\"";
                }
                sb.AppendLine(string.Format(format, Separator, EncodeTimeCode(p.StartTime), EncodeTimeCode(p.EndTime), text));
            }
            return sb.ToString().Trim();
        }

        private static string EncodeTimeCode(TimeCode time)
        {
            return $"{time.Hours:00}:{time.Minutes:00}:{time.Seconds:00}.{MillisecondsToFramesMaxFrameRate(time.Milliseconds):00}";
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            _errorCount = 0;
            foreach (string line in lines)
            {
                var parts = line.Split(',', 3);
                if (parts.Length >= 3)
                {
                    var start = parts[0].RemoveChar(' ', '-');
                    var end = parts[1].RemoveChar(' ', '-');
                    var text = parts[2].TrimEnd();
                    var field = text.TrimStart();
                    if (field.Length >= 2 && field.StartsWith('"') && field.EndsWith('"'))
                    {
                        text = Utilities.FixQuotes(field);
                    }
                    text = text.Replace("///", Environment.NewLine);
                    if (TimeCodeRegex.IsMatch(start) && TimeCodeRegex.IsMatch(end))
                    {
                        try
                        {
                            subtitle.Paragraphs.Add(new Paragraph(DecodeTimeCodeFrames(start, TimeCodeSplitChars), DecodeTimeCodeFrames(end, TimeCodeSplitChars), text));
                        }
                        catch
                        {
                            _errorCount++;
                        }
                    }
                }
                else if (!string.IsNullOrWhiteSpace(line))
                {
                    _errorCount++;
                    if (line.StartsWith('$'))
                    {
                        _errorCount += 500;
                    }
                }
            }
            subtitle.Renumber();
        }

    }
}
