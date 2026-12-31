using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class AwsTranscribeJson : SubtitleFormat
    {
        public override string Extension => ".json";

        public override string Name => "AWS Transcribe";

        public override string ToText(Subtitle subtitle, string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                title = "untitled";
            }
            var sb = new StringBuilder("{ \"jobName\": \"" + Json.EncodeJsonText(title) + "\", \"accountId\": \"0\", \"results\": { \"items\": [ ");
            for (var index = 0; index < subtitle.Paragraphs.Count; index++)
            {
                Paragraph p = subtitle.Paragraphs[index];
                if (index > 0)
                {
                    sb.Append(',');
                }

                sb.Append("{ \"start_time\":");
                sb.Append(p.StartTime.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.Append(", \"end_time\":");
                sb.Append(p.EndTime.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
                sb.Append(", \"alternatives\": [ { \"confidence\": \"1\", \"content\": \"");
                sb.Append(Json.EncodeJsonText(p.Text) + "\" } ]");
                sb.Append(",\"type\": \"pronunciation\"");
                sb.Append('}');
            }

            sb.Append("]}}");
            return sb.ToString().Trim();
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            _errorCount = 0;

            var text = ConcatLines(lines);
            if (!text.Contains("\"items\"") || !text.Contains("\"alternatives\"", StringComparison.Ordinal))
            {
                return;
            }

            var parser = new SeJsonParser();
            // Segment alternatives can also contain "items" arrays, with different words and timings.
            var results = parser.GetFirstObject(text, "results");
            var items = string.IsNullOrEmpty(results)
                ? null
                : parser.GetArrayElementsByName(results, "items", rootOnly: true);
            if (items == null || items.Count == 0)
            {
                // No primary "results.items" (or no "results" object) - fall back to any "items" array.
                items = parser.GetArrayElementsByName(text, "items");
            }

            // AWS emits punctuation as separate items without timestamps. Keep it on the
            // adjacent word so that the number and timing of the cues stay unchanged.
            Paragraph previousWord = null;
            var punctuation = new StringBuilder();
            var straightDoubleQuoteOpen = false;
            var lowDoubleQuoteOpen = false;
            var lowSingleQuoteOpen = false;

            void FinishWord()
            {
                if (previousWord != null && punctuation.Length > 0)
                {
                    previousWord.Text += punctuation.ToString();
                    punctuation.Clear();
                }

                previousWord = null;
            }

            for (var index = 0; index < items.Count; index++)
            {
                var json = items[index];
                var start = parser.GetAllTagsByNameAsStrings(json, "start_time").FirstOrDefault();
                var end = parser.GetAllTagsByNameAsStrings(json, "end_time").FirstOrDefault();
                var content = parser.GetAllTagsByNameAsStrings(json, "content").FirstOrDefault();
                if (start == null && end == null && !string.IsNullOrEmpty(content) &&
                    parser.GetRootElements(json).Any(e => e.Name == "type" && e.Json == "punctuation"))
                {
                    var mark = Json.DecodeJsonText(content);
                    if (mark.Length == 0)
                    {
                        continue;
                    }

                    // German „…“ and ‚…‘ close with marks that normally open a quote.
                    var closesLowQuote = (mark == "“" && lowDoubleQuoteOpen) ||
                                         (mark == "‘" && lowSingleQuoteOpen);
                    if (mark == "„" || mark == "“" || mark == "”")
                    {
                        lowDoubleQuoteOpen = mark == "„";
                    }
                    else if (mark == "‚" || mark == "‘" || mark == "’")
                    {
                        lowSingleQuoteOpen = mark == "‚";
                    }

                    // Straight quotes use the same character at both ends, including
                    // when the opening quote immediately follows a sentence ending.
                    if (mark == "\"")
                    {
                        // A final mark cannot introduce another word (e.g. 12").
                        straightDoubleQuoteOpen = !straightDoubleQuoteOpen && index + 1 < items.Count;
                    }

                    var category = char.GetUnicodeCategory(mark, 0);
                    if ((mark == "\"" && straightDoubleQuoteOpen) ||
                        mark[0] == '¿' || mark[0] == '¡' || category == UnicodeCategory.OpenPunctuation ||
                        (category == UnicodeCategory.InitialQuotePunctuation && !closesLowQuote))
                    {
                        // An opening mark starts the next word, even just after a sentence ending.
                        FinishWord();
                    }
                    else if (previousWord == null)
                    {
                        continue;
                    }

                    punctuation.Append(mark);
                    continue;
                }

                FinishWord();
                if (start != null && end != null && !string.IsNullOrEmpty(content))
                {
                    if (double.TryParse(start, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var startSeconds) &&
                        double.TryParse(end, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var endSeconds))
                    {
                        var word = Json.DecodeJsonText(content);
                        previousWord = new Paragraph(punctuation.Length == 0 ? word : punctuation.ToString() + word,
                            startSeconds * TimeCode.BaseUnit, endSeconds * TimeCode.BaseUnit);
                        subtitle.Paragraphs.Add(previousWord);
                    }
                    else
                    {
                        _errorCount++;
                    }
                }

                if (previousWord == null)
                {
                    straightDoubleQuoteOpen = false;
                    lowDoubleQuoteOpen = false;
                    lowSingleQuoteOpen = false;
                }

                punctuation.Clear();
            }

            FinishWord();
            subtitle.Renumber();
        }
    }
}
