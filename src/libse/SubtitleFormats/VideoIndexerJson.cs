using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class VideoIndexerJson : SubtitleFormat
    {
        public override string Extension => ".json";

        public override string Name => "Video Indexer Transcript";

        public override string ToText(Subtitle subtitle, string title)
        {
            var sb = new StringBuilder(@"{
  ""transcript"": [");
            sb.AppendLine();
            var count = 0;
            foreach (var p in subtitle.Paragraphs)
            {
                if (count > 0)
                {
                    sb.AppendLine(",");
                }

                sb.AppendLine("    {");

                sb.Append("      \"id\":");
                sb.Append(count.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine(",");

                sb.Append("      \"text\": \"");
                sb.Append(Json.EncodeJsonText(p.Text));
                sb.AppendLine("\",");

                sb.AppendLine("      \"instances\": [");
                sb.AppendLine("        {");

                sb.Append("          \"start\": \"");
                sb.Append(p.StartTime.ToString(false).Replace(",", "."));
                sb.AppendLine("\",");

                sb.Append("          \"end\": \"");
                sb.Append(p.EndTime.ToString(false).Replace(",", "."));
                sb.AppendLine("\"");
                sb.AppendLine("        }");
                sb.AppendLine("      ]");
                sb.Append("    }");
                count++;
            }

            sb.AppendLine();
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString().Trim();
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            _errorCount = 0;

            var json = ConcatLines(lines);
            if (!json.Contains("\"transcript\"", StringComparison.Ordinal))
            {
                return;
            }

            var parser = new SeJsonParser();
            var transcriptArray = parser.GetArrayElementsByName(json, "transcript");

            foreach (var s in transcriptArray)
            {
                var text = Json.ReadTag(s, "text");

                var instances = parser.GetArrayElementsByName(s, "instances");
                if (text == null || instances.Count == 0 ||
                    !TryReadTimestamp(Json.ReadTag(s, "start"), out var start) ||
                    !TryReadTimestamp(Json.ReadTag(s, "end"), out var end))
                {
                    _errorCount++;
                    continue;
                }

                subtitle.Paragraphs.Add(new Paragraph(Json.DecodeJsonText(text), start, end));
            }

            subtitle.Renumber();
        }

        // Video Indexer omits the fraction at whole seconds. Also accept the colon
        // separator supported by the previous reader.
        private static readonly string[] MinuteSecondFormats = { @"m\:s", @"m\:s\.FFFFFFF", @"m\:s\:FFFFFFF" };

        private static bool TryReadTimestamp(string value, out double milliseconds)
        {
            milliseconds = 0;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            // The hours in an exported transcript can exceed TimeSpan's 23-hour field.
            var colon = value.IndexOf(':');
            if (colon < 1 ||
                !int.TryParse(value.AsSpan(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out var hours) ||
                !TimeSpan.TryParseExact(value.AsSpan(colon + 1), MinuteSecondFormats, CultureInfo.InvariantCulture, out var rest))
            {
                return false;
            }

            milliseconds = hours * 3600.0 * TimeCode.BaseUnit + rest.TotalMilliseconds;
            return milliseconds <= TimeCode.MaxSupportedTotalMilliseconds;
        }
    }
}
