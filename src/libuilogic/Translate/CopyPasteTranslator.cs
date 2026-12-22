using Nikse.SubtitleEdit.Core.Common;
using System.Net;
using System.Text;

namespace Nikse.SubtitleEdit.UiLogic.Translate
{

    public class CopyPasteTranslator
    {
        private List<Paragraph> _paragraphs;
        private string _separator;

        public CopyPasteTranslator(List<Paragraph> paragraphs, string separator)
        {
            _paragraphs = paragraphs;
            _separator = separator;
        }

        public List<CopyPasteBlock> BuildBlocks(int maxBlockSize, string sourceLanguage, int startIndex)
        {
            var result = new List<CopyPasteBlock>();
            var input = new StringBuilder();
            var delimiter = Environment.NewLine + _separator + Environment.NewLine;
            var paragraphs = new List<Paragraph>();
            var formattings = new List<Formatting>();
            var sourceTexts = new List<string>();
            for (var index = startIndex; index < _paragraphs.Count; index++)
            {
                var p = _paragraphs[index];
                var f = new Formatting();
                var text = f.SetTagsAndReturnTrimmed(TranslationHelper.PreTranslate(p.Text, sourceLanguage), sourceLanguage);
                while (text.Contains(Environment.NewLine + Environment.NewLine))
                    text = text.Replace(Environment.NewLine + Environment.NewLine, Environment.NewLine);
                // A single oversized subtitle still needs its own non-empty block.
                if (input.Length > 0 && input.Length + delimiter.Length + text.Length > maxBlockSize)
                {
                    result.Add(new CopyPasteBlock { TargetText = input.ToString().Trim(), Paragraphs = paragraphs, Formattings = formattings, SourceTexts = sourceTexts });
                    input.Clear();
                    paragraphs = new List<Paragraph>();
                    formattings = new List<Formatting>();
                    sourceTexts = new List<string>();
                }
                if (input.Length > 0)
                    input.Append(delimiter);
                input.Append(text);
                paragraphs.Add(p);
                formattings.Add(f);
                sourceTexts.Add(text);
            }
            if (input.Length > 0 && input.ToString() != Environment.NewLine + _separator + Environment.NewLine)
            {
                result.Add(new CopyPasteBlock { TargetText = input.ToString().Trim(), Paragraphs = paragraphs, Formattings = formattings, SourceTexts = sourceTexts });
            }
            return result;
        }

        public static List<TranslationPair> GetTranslationPairs()
        {
            return new List<TranslationPair>
            {
                MakeLanguage("AFRIKAANS", "af"),
                MakeLanguage("ALBANIAN", "sq"),
                MakeLanguage("AMHARIC", "am"),
                MakeLanguage("ARABIC", "ar"),
                MakeLanguage("ARMENIAN", "hy"),
                MakeLanguage("AZERBAIJANI", "az"),
                MakeLanguage("BASQUE", "eu"),
                MakeLanguage("BELARUSIAN", "be"),
                MakeLanguage("BENGALI", "bn"),
                MakeLanguage("BOSNIAN", "bs"),
                MakeLanguage("BULGARIAN", "bg"),
                MakeLanguage("BURMESE", "my"),
                MakeLanguage("CATALAN", "ca"),
                MakeLanguage("CEBUANO", "ceb"),
                MakeLanguage("CHICHEWA", "ny"),
                MakeLanguage("CHINESE", "zh"),
                MakeLanguage("CHINESE_SIMPLIFIED", "zh-CN"),
                MakeLanguage("CHINESE_TRADITIONAL", "zh-TW"),
                MakeLanguage("CORSICAN", "co"),
                MakeLanguage("CROATIAN", "hr"),
                MakeLanguage("CZECH", "cs"),
                MakeLanguage("DANISH", "da"),
                MakeLanguage("DUTCH", "nl"),
                MakeLanguage("ENGLISH", "en"),
                MakeLanguage("ESPERANTO", "eo"),
                MakeLanguage("ESTONIAN", "et"),
                MakeLanguage("FILIPINO", "tl"),
                MakeLanguage("FINNISH", "fi"),
                MakeLanguage("FRENCH", "fr"),
                MakeLanguage("FRISIAN", "fy"),
                MakeLanguage("GALICIAN", "gl"),
                MakeLanguage("GEORGIAN", "ka"),
                MakeLanguage("GERMAN", "de"),
                MakeLanguage("GREEK", "el"),
                MakeLanguage("GUJARATI", "gu"),
                MakeLanguage("HAITIAN CREOLE", "ht"),
                MakeLanguage("HAUSA", "ha"),
                MakeLanguage("HAWAIIAN", "haw"),
                MakeLanguage("HEBREW", "he"),
                MakeLanguage("HINDI", "hi"),
                MakeLanguage("HMOUNG", "hmn"),
                MakeLanguage("HUNGARIAN", "hu"),
                MakeLanguage("ICELANDIC", "is"),
                MakeLanguage("IGBO", "ig"),
                MakeLanguage("INDONESIAN", "id"),
                MakeLanguage("IRISH", "ga"),
                MakeLanguage("ITALIAN", "it"),
                MakeLanguage("JAPANESE", "ja"),
                MakeLanguage("JAVANESE", "jw"),
                MakeLanguage("KANNADA", "kn"),
                MakeLanguage("KAZAKH", "kk"),
                MakeLanguage("KHMER", "km"),
                MakeLanguage("KOREAN", "ko"),
                MakeLanguage("KURDISH", "ku"),
                MakeLanguage("KYRGYZ", "ky"),
                MakeLanguage("LAO", "lo"),
                MakeLanguage("LATIN", "la"),
                MakeLanguage("LATVIAN", "lv"),
                MakeLanguage("LITHUANIAN", "lt"),
                MakeLanguage("LUXEMBOURGISH", "lb"),
                MakeLanguage("MACEDONIAN", "mk"),
                MakeLanguage("MALAY", "ms"),
                MakeLanguage("MALAGASY", "mg"),
                MakeLanguage("MALAYALAM", "ml"),
                MakeLanguage("MALTESE", "mt"),
                MakeLanguage("MAORI", "mi"),
                MakeLanguage("MARATHI", "mr"),
                MakeLanguage("MONGOLIAN", "mn"),
                MakeLanguage("MYANMAR", "my"),
                MakeLanguage("NEPALI", "ne"),
                MakeLanguage("NORWEGIAN", "no"),
                MakeLanguage("PASHTO", "ps"),
                MakeLanguage("PERSIAN", "fa"),
                MakeLanguage("POLISH", "pl"),
                MakeLanguage("PORTUGUESE", "pt"),
                MakeLanguage("PUNJABI", "pa"),
                MakeLanguage("ROMANIAN", "ro"),
                MakeLanguage("ROMANJI", "romanji"),
                MakeLanguage("RUSSIAN", "ru"),
                MakeLanguage("SAMOAN", "sm"),
                MakeLanguage("SCOTS GAELIC", "gd"),
                MakeLanguage("SERBIAN", "sr"),
                MakeLanguage("SESOTHO", "st"),
                MakeLanguage("SHONA", "sn"),
                MakeLanguage("SINDHI", "sd"),
                MakeLanguage("SINHALA", "si"),
                MakeLanguage("SLOVAK", "sk"),
                MakeLanguage("SLOVENIAN", "sl"),
                MakeLanguage("SOMALI", "so"),
                MakeLanguage("SPANISH", "es"),
                MakeLanguage("SUNDANESE", "su"),
                MakeLanguage("SWAHILI", "sw"),
                MakeLanguage("SWEDISH", "sv"),
                MakeLanguage("TAJIK", "tg"),
                MakeLanguage("TAMIL", "ta"),
                MakeLanguage("TELUGU", "te"),
                MakeLanguage("THAI", "th"),
                MakeLanguage("TURKISH", "tr"),
                MakeLanguage("UKRAINIAN", "uk"),
                MakeLanguage("URDU", "ur"),
                MakeLanguage("UZBEK", "uz"),
                MakeLanguage("VIETNAMESE", "vi"),
                MakeLanguage("WELSH", "cy"),
                MakeLanguage("XHOSA", "xh"),
                MakeLanguage("YIDDISH", "yi"),
                MakeLanguage("YORUBA", "yo"),
                MakeLanguage("ZULU", "zu"),
            };
        }

        private static TranslationPair MakeLanguage(string code, string name)
        {
            return new TranslationPair(name, code, code);
        }

        public static string RemoveDeepLFooter(string text)
        {
            var trimmed = text.TrimEnd();
            var start = trimmed.LastIndexOf('\n');
            var footer = trimmed[(start + 1)..].TrimStart();

            // A truncated paste can put the attribution directly after a separator.
            // Without a blank line, require a known attribution to avoid stripping dialogue.
            if (footer.Equals("Translated with DeepL.com (free version)", StringComparison.OrdinalIgnoreCase) ||
                footer.Equals("Übersetzt mit DeepL.com (kostenlose Version)", StringComparison.OrdinalIgnoreCase))
            {
                return start < 0 ? string.Empty : trimmed[..start].TrimEnd();
            }

            // Other localized attributions are separate paragraphs.
            return start >= 0 && trimmed[..start].TrimEnd('\r', ' ', '\t').EndsWith('\n') &&
                   footer.Contains("DeepL.com (", StringComparison.OrdinalIgnoreCase) && footer.EndsWith(')')
                ? trimmed[..start].TrimEnd()
                : text;
        }

        private List<string> GetSegments(string target) =>
            SplitOnSeparator(RemoveDeepLFooter(target)).Select(CleanSegment).Where(p => p.Length > 0).ToList();

        private static bool IsPlaceholder(string segment) => segment.Trim('.', '…', ' ').Length == 0;

        private static bool CanMapDirectly(List<string> segments, CopyPasteBlock block)
        {
            if (segments.Count != block.Paragraphs.Count)
            {
                return false;
            }

            // ReAddFormatting restores non-dialogue cues verbatim. Mapping dialogue
            // onto one of those rows would silently discard the translation.
            for (var i = 0; i < segments.Count && i < block.Formattings.Count; i++)
            {
                if (block.Formattings[i].KeepsOriginalText && !IsPlaceholder(segments[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public (int Received, int Expected) GetSegmentCounts(string target, CopyPasteBlock block)
        {
            var segments = GetSegments(target);
            if (CanMapDirectly(segments, block) || !block.Formattings.Any(f => f.KeepsOriginalText))
            {
                return (segments.Count, block.Paragraphs.Count);
            }

            // A translator can legitimately omit placeholders for non-dialogue cues.
            return (segments.Count(s => !IsPlaceholder(s)), block.Formattings.Count(f => !f.KeepsOriginalText));
        }

        public List<string> GetTranslationResult(string targetLanguage, string target, CopyPasteBlock block)
        {
            var segments = GetSegments(target);

            var sourceTexts = block.SourceTexts.Count == block.Paragraphs.Count
                ? block.SourceTexts
                : block.Paragraphs.Select(p => HtmlUtil.RemoveHtmlTags(p.Text, true)).ToList();

            // If placeholders moved or disappeared, align only the dialogue.
            var textIndices = Enumerable.Range(0, block.Paragraphs.Count).ToList();
            var aligned = segments;
            if (segments.Count > 0 && !CanMapDirectly(segments, block))
            {
                textIndices = textIndices
                    .Where(i => !(block.Formattings.Count > i && block.Formattings[i].KeepsOriginalText))
                    .ToList();
                var withoutPlaceholders = segments.Where(p => !IsPlaceholder(p)).ToList();
                if (textIndices.Count > 0 && withoutPlaceholders.Count > 0)
                {
                    aligned = AlignToLineCount(withoutPlaceholders, textIndices.Select(i => sourceTexts[i]).ToList());
                }
                else
                {
                    textIndices = Enumerable.Range(0, block.Paragraphs.Count).ToList();
                }
            }

            var resultList = new List<string>();
            for (var i = 0; i < block.Paragraphs.Count; i++)
            {
                // Lines with nothing to translate get their original text back.
                resultList.Add(block.Formattings.Count > i && block.Formattings[i].KeepsOriginalText
                    ? block.Formattings[i].ReAddFormatting(string.Empty)
                    : string.Empty);
            }

            for (var i = 0; i < aligned.Count && i < textIndices.Count; i++)
            {
                var paragraphIndex = textIndices[i];
                var s = TranslationHelper.PostTranslate(aligned[i], targetLanguage);
                s = s.Replace(Environment.NewLine + Environment.NewLine, Environment.NewLine);
                s = s.Replace(Environment.NewLine + " ", Environment.NewLine);
                s = s.Replace(Environment.NewLine + " ", Environment.NewLine);
                s = s.Replace(" " + Environment.NewLine, Environment.NewLine);
                s = s.Replace(" " + Environment.NewLine, Environment.NewLine).Trim();
                if (block.Formattings.Count > paragraphIndex)
                {
                    s = block.Formattings[paragraphIndex].ReAddFormatting(s);
                }

                resultList[paragraphIndex] = s.Replace("  ", " ");
            }

            return resultList;
        }

        /// <summary>
        /// Splits the translated text into one segment per separator line. A separator the
        /// translator turned into its full-width form (e.g. "." into "。") still counts.
        /// </summary>
        private List<string> SplitOnSeparator(string res)
        {
            var separator = _separator.Trim();
            var lines = new List<string>();
            var sb = new StringBuilder();
            foreach (var line in res.SplitToLines())
            {
                if (IsSeparatorLine(line, separator))
                {
                    if (sb.Length > 0)
                    {
                        lines.Add(sb.ToString().Trim());
                    }

                    sb.Clear();
                }
                else
                {
                    sb.AppendLine(line);
                }
            }

            if (sb.Length > 0)
            {
                lines.Add(sb.ToString().Trim());
            }

            return lines;
        }

        private static bool IsSeparatorLine(string line, string separator)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || separator.Length == 0)
            {
                return false;
            }

            if (trimmed == separator)
            {
                return true;
            }

            var normalized = trimmed.Normalize(NormalizationForm.FormKC).Replace('。', '.').Replace('｡', '.');
            return normalized == separator.Normalize(NormalizationForm.FormKC);
        }

        private static string CleanSegment(string line)
        {
            var s = WebUtility.HtmlDecode(line.Trim());
            s = s.Replace("<I>", "<i>");
            s = s.Replace("<I >", "<i>");
            s = s.Replace("< I >", "<i>");
            s = s.Replace("< i >", "<i>");
            s = s.Replace("</I>", "</i>");
            s = s.Replace("</I >", "</i>");
            s = s.Replace("</ I>", "</i>");
            s = s.Replace("</ i>", "</i>");
            s = s.Replace("< / i>", "</i>");
            return string.Join(Environment.NewLine, s.SplitToLines()).Trim();
        }

        /// <summary>
        /// Makes the translated segments match the source paragraphs one to one. Too many
        /// segments are merged and too few are split, choosing the grouping whose share of the
        /// total length is closest to each paragraph's share of the source length.
        /// </summary>
        internal static List<string> AlignToLineCount(List<string> segments, List<string> sources)
        {
            if (segments.Count == sources.Count || sources.Count == 0)
            {
                return segments;
            }

            var segmentWeights = Weights(segments);
            var sourceWeights = Weights(sources);

            if (segments.Count > sources.Count)
            {
                // Group consecutive segments: group i becomes paragraph i.
                var groups = Partition(segmentWeights, sourceWeights);
                var result = new List<string>();
                for (var i = 0; i < groups.Count; i++)
                {
                    var (from, to) = groups[i];
                    var merged = string.Join(" ", segments.Skip(from).Take(to - from).Select(p => p.Replace(Environment.NewLine, " ")));
                    if (sources[i].Contains(Environment.NewLine) || sources[i].Contains('\n'))
                    {
                        merged = Utilities.AutoBreakLine(merged);
                    }

                    result.Add(merged);
                }

                return result;
            }

            // Too few: group consecutive paragraphs, then split each segment over its group.
            var paragraphGroups = Partition(sourceWeights, segmentWeights);
            var splitResult = new List<string>();
            for (var i = 0; i < paragraphGroups.Count; i++)
            {
                var (from, to) = paragraphGroups[i];
                if (to - from == 1)
                {
                    splitResult.Add(segments[i]);
                    continue;
                }

                splitResult.AddRange(SplitText(segments[i], sourceWeights.Skip(from).Take(to - from).ToList()));
            }

            return splitResult;
        }

        private static List<double> Weights(List<string> texts)
        {
            var lengths = texts.Select(p => (double)HtmlUtil.RemoveHtmlTags(p, true).Count(c => !char.IsWhiteSpace(c)) + 1).ToList();
            var total = lengths.Sum();
            return lengths.Select(p => p / total).ToList();
        }

        /// <summary>
        /// Splits the "many" items into one run of consecutive items per "few" item (at least one
        /// each), so each run's share of the weight is as close as possible to its few item's share.
        /// Returns [from, to) per few item.
        /// </summary>
        private static List<(int From, int To)> Partition(List<double> many, List<double> few)
        {
            var n = many.Count;
            var m = few.Count;
            var prefix = new double[n + 1];
            for (var i = 0; i < n; i++)
            {
                prefix[i + 1] = prefix[i] + many[i];
            }

            var cost = new double[m + 1, n + 1];
            var back = new int[m + 1, n + 1];
            for (var g = 0; g <= m; g++)
            {
                for (var j = 0; j <= n; j++)
                {
                    cost[g, j] = double.MaxValue;
                }
            }

            cost[0, 0] = 0;
            for (var g = 1; g <= m; g++)
            {
                for (var j = g; j <= n - (m - g); j++)
                {
                    for (var k = g - 1; k < j; k++)
                    {
                        if (cost[g - 1, k] == double.MaxValue)
                        {
                            continue;
                        }

                        var diff = prefix[j] - prefix[k] - few[g - 1];
                        var c = cost[g - 1, k] + diff * diff;
                        if (c < cost[g, j])
                        {
                            cost[g, j] = c;
                            back[g, j] = k;
                        }
                    }
                }
            }

            var result = new List<(int From, int To)>();
            var end = n;
            for (var g = m; g >= 1; g--)
            {
                var start = back[g, end];
                result.Insert(0, (start, end));
                end = start;
            }

            return result;
        }

        /// <summary>
        /// Splits one translated segment into weights.Count parts, cutting near the weight
        /// proportions and preferring a sentence end, then a line break, a comma and a space.
        /// </summary>
        private static List<string> SplitText(string text, List<double> weights)
        {
            var parts = new List<string>();
            var total = weights.Sum();
            var length = text.Length;
            var hasSpace = text.Any(char.IsWhiteSpace);
            var previousCut = 0;
            var cumulative = 0.0;
            for (var i = 0; i < weights.Count - 1; i++)
            {
                cumulative += weights[i];
                var targetPosition = cumulative / total * length;
                var remainingParts = weights.Count - 1 - i;

                var bestCut = -1;
                var bestScore = double.MaxValue;
                for (var pos = previousCut + 1; pos <= length - remainingParts; pos++)
                {
                    var penalty = CutPenalty(text, pos, hasSpace);
                    if (penalty < 0)
                    {
                        continue;
                    }

                    var score = Math.Abs(pos - targetPosition) / Math.Max(1, length) + penalty;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestCut = pos;
                    }
                }

                if (bestCut < 0)
                {
                    parts.Add(string.Empty);
                    continue;
                }

                parts.Add(text.Substring(previousCut, bestCut - previousCut).Trim());
                previousCut = bestCut;
            }

            parts.Add(text.Substring(previousCut).Trim());
            return parts;
        }

        /// <summary>
        /// The penalty for cutting text before position pos, or -1 when it is not a place to cut.
        /// </summary>
        private static double CutPenalty(string text, int pos, bool hasSpace)
        {
            var before = text[pos - 1];
            var at = text[pos];

            if (before == '\n' || at == '\r')
            {
                return 0.05;
            }

            if (".!?…".Contains(before) && char.IsWhiteSpace(at))
            {
                return 0;
            }

            if ("。！？".Contains(before))
            {
                return 0;
            }

            if (",;:".Contains(before) && char.IsWhiteSpace(at))
            {
                return 0.1;
            }

            if ("，；：、".Contains(before))
            {
                return 0.1;
            }

            if (char.IsWhiteSpace(before) && !char.IsWhiteSpace(at))
            {
                return 0.25;
            }

            if (!hasSpace && !char.IsLowSurrogate(at))
            {
                return 0.5; // e.g. Chinese or Japanese without punctuation: any character
            }

            return -1;
        }
    }
}
