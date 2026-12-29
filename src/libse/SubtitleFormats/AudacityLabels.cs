using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class AudacityLabels : SubtitleFormat
    {
        public override string Extension => ".txt";

        public override string Name => "Audacity labels";

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            _errorCount = 0;
            var afterLabel = false;
            foreach (var line in lines)
            {
                var arr = line.Split('\t');
                if (arr.Length == 3 &&
                    double.TryParse(arr[0], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var start) &&
                    double.TryParse(arr[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var end))
                {
                    subtitle.Paragraphs.Add(new Paragraph(arr[2], start * TimeCode.BaseUnit, end * TimeCode.BaseUnit));
                    afterLabel = true;
                }
                else
                {
                    // Audacity's extended export can add a low/high frequency row after each label.
                    if (!afterLabel || arr.Length != 3 || arr[0] != "\\" ||
                        !IsFrequency(arr[1]) || !IsFrequency(arr[2]))
                    {
                        _errorCount++;
                    }

                    afterLabel = false;
                }
            }

            subtitle.Renumber();
        }

        private static bool IsFrequency(string text)
        {
            // Audacity uses -1 for an undefined lower or upper frequency.
            const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
            return double.TryParse(text, style, CultureInfo.InvariantCulture, out var hz) &&
                   double.IsFinite(hz) && (hz >= 0 || hz == -1);
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            var sb = new StringBuilder();
            foreach (var p in subtitle.Paragraphs)
            {
                var text = HtmlUtil.RemoveHtmlTags(p.Text, true)
                    .Replace(Environment.NewLine, " ")
                    .Replace('\t', ' ');
                sb.AppendLine($"{EncodeTimeCode(p.StartTime)}\t{EncodeTimeCode(p.EndTime)}\t{text}");
            }

            return sb.ToString();
        }

        private static string EncodeTimeCode(TimeCode timeCode)
        {
            return timeCode.TotalSeconds.ToString("0.000000", CultureInfo.InvariantCulture);
        }
    }
}
