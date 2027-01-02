using Avalonia.Media;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Dictionaries;
using Nikse.SubtitleEdit.Core.Forms;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Features.Tools.ChangeFormatting;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.AutoCast;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText
{
    public class SpeechToTextPostProcessor
    {
        public enum Engine
        {
            Whisper,
            Vosk,
        }

        /// <summary>
        /// Set period if distance to next subtitle is more than this value in milliseconds.
        /// </summary>
        public double SetPeriodIfDistanceToNextIsMoreThan { get; set; } = 600;
        public double SetPeriodIfDistanceToNextIsMoreThanAlways { get; set; } = 1250;

        public int ParagraphMaxChars { get; set; }

        /// <summary>
        /// The command line the engine actually ran with, used to detect word-level output
        /// (--highlight_words / --one_word) that merging and splitting would destroy.
        /// SE 5 stores these per engine (engine.CommandLineParameter) - the old global
        /// setting this used to read is never written, so the guard never fired.
        /// </summary>
        public string EngineCommandLineArguments { get; set; } = string.Empty;

        private const int AudioToTextLineMaxChars = 86;
        private const int AudioToTextLineMaxCharsJp = 32;
        private const int AudioToTextLineMaxCharsCn = 36;

        public string TwoLetterLanguageCode { get; }

        private NameListIndex? _casingNames;
        private GermanNouns? _germanNouns;

        /// <summary>
        /// Drop lines that are only a sound/music description ("[Music]", "(waves)").
        /// Whisper emits these on long stretches without speech (issue #13973).
        /// </summary>
        public bool RemoveNonSpeechLines { get; set; }

        /// <summary>
        /// Drop lines whose text repeats the previous line - the classic whisper
        /// hallucination loop (issue #13973).
        /// </summary>
        public bool RemoveRepeatedLines { get; set; }

        /// <summary>
        /// What was found (and removed) during the last <see cref="Fix(Engine, Subtitle, bool, bool, bool, bool, bool, bool, bool, Color)"/> call.
        /// Always populated, even when post-processing is off, so the user is told
        /// when a transcription went badly instead of finding out later (issue #13973).
        /// </summary>
        public SpeechToTextQualityReport QualityReport { get; private set; } = new();

        public SpeechToTextPostProcessor(string twoLetterLanguageCode)
        {
            var primary = twoLetterLanguageCode.Split('-', '_')[0].ToLowerInvariant();
            if (IsNonStandardLineTerminationLanguage(primary))
            {
                twoLetterLanguageCode = primary;
            }

            TwoLetterLanguageCode = twoLetterLanguageCode == "no" ? "nb" : twoLetterLanguageCode;

            ParagraphMaxChars = AudioToTextLineMaxChars;
            if (ParagraphMaxChars < 10 || ParagraphMaxChars > 1_000_000)
            {
                ParagraphMaxChars = 86;
            }
        }

        public Subtitle Fix(
            Engine engine,
            List<ResultText> input,
            bool usePostProcessing,
            bool addPeriods,
            bool mergeLines,
            bool fixCasing,
            bool fixShortDuration,
            bool splitLines,
            bool changeUnderlineToColor,
            Color changeUnderlineToColorColor)
        {
            var subtitle = new Subtitle();
            subtitle.Paragraphs.AddRange(input.Select(p => new Paragraph(p.Text, (double)p.Start * 1000.0, (double)p.End * 1000.0)).ToList());

            return Fix(engine, subtitle, usePostProcessing, addPeriods, mergeLines, fixCasing, fixShortDuration, splitLines, changeUnderlineToColor, changeUnderlineToColorColor);
        }

        public Subtitle Fix(
            Engine engine,
            Subtitle input,
            bool usePostProcessing,
            bool addPeriods,
            bool mergeLines,
            bool fixCasing,
            bool fixShortDuration,
            bool splitLines,
            bool changeUnderlineToColor,
            Color changeUnderlineToColorColor)
        {
            var subtitle = new Subtitle();
            QualityReport = new SpeechToTextQualityReport();

            // Input line number (1-based) of the last paragraph added to the output, so the
            // "repeated" detail can name the line actually duplicated - which is not index
            // when non-speech or repeated lines were dropped in between.
            var lastKeptNumber = 0;
            for (var index = 0; index < input.Paragraphs.Count; index++)
            {
                var paragraph = input.Paragraphs[index];

                if (usePostProcessing && RemoveNonSpeechLines && SpeechToTextQualityReport.IsNonSpeechLine(paragraph.Text))
                {
                    QualityReport.Removed.Add(SpeechToTextQualityReport.MakeIssue(SpeechToTextQualityIssueType.NonSpeech, paragraph, index + 1, string.Empty));
                    continue;
                }

                // Compare against the last line we kept, so a run of five identical
                // lines collapses to one rather than to every other line.
                // One word per cue: a word said twice ("no, no") is speech, not a loop.
                var lastKept = subtitle.GetParagraphOrDefault(subtitle.Paragraphs.Count - 1);
                if (usePostProcessing && RemoveRepeatedLines && lastKept != null && !IsCrispAsrSingleWords(engine) && SpeechToTextQualityReport.IsRepeatOf(paragraph.Text, lastKept.Text))
                {
                    QualityReport.Removed.Add(SpeechToTextQualityReport.MakeIssue(SpeechToTextQualityIssueType.Repeated, paragraph, index + 1, $"= #{lastKeptNumber}"));
                    continue;
                }

                if (usePostProcessing && engine == Engine.Vosk && TwoLetterLanguageCode == "en" && paragraph.Text == "the" && paragraph.EndTime.TotalSeconds - paragraph.StartTime.TotalSeconds > 1)
                {
                    continue;
                }

                if (usePostProcessing && engine == Engine.Whisper)
                {
                    if (new[] { "(.", "(" }.Contains(paragraph.Text))
                    {
                        continue;
                    }

                    if (TwoLetterLanguageCode == "da")
                    {
                        if (paragraph.Text.Contains("Danske tekster af nicolai winther", StringComparison.OrdinalIgnoreCase))
                        {
                            continue; // from some training data...
                        }
                    }

                    paragraph.Text = Utilities.RemoveUnneededSpaces(paragraph.Text, TwoLetterLanguageCode);

                    if (paragraph.Text.StartsWith('.') && paragraph.Text.EndsWith(").", StringComparison.Ordinal))
                    {
                        paragraph.Text = paragraph.Text.TrimEnd('.');
                    }

                    var next = input.GetParagraphOrDefault(index + 1);
                    if (next != null && Math.Abs(paragraph.EndTime.TotalMilliseconds - next.StartTime.TotalMilliseconds) < 0.01)
                    {
                        if (next.EndTime.TotalMilliseconds - next.StartTime.TotalMilliseconds > 1)
                        {
                            next.StartTime.TotalMilliseconds++;
                        }
                    }
                }

                subtitle.Paragraphs.Add(paragraph);
                lastKeptNumber = index + 1;
            }

            if (usePostProcessing && engine == Engine.Whisper && TwoLetterLanguageCode == "da")
            {
                new FixDanishLetterI().Fix(subtitle, new EmptyFixCallback());
            }

            var postProcessed = FixPerSpeaker(subtitle, usePostProcessing, addPeriods, mergeLines, fixCasing, fixShortDuration, splitLines, engine);
            if (usePostProcessing && changeUnderlineToColor)
            {
                foreach (var paragraph in postProcessed.Paragraphs)
                {
                    paragraph.Text = FormattingReplacer.Replace(paragraph.Text, ChangeFormattingType.Underline, ChangeFormattingType.Color, changeUnderlineToColorColor, subtitle.OriginalFormat);
                }
            }

            var general = Configuration.Settings.General;
            QualityReport.Analyze(postProcessed, general.SubtitleMinimumDisplayMilliseconds, general.SubtitleMaximumDisplayMilliseconds, general.SubtitleMaximumCharactersPerSeconds);

            return postProcessed;
        }

        /// <summary>
        /// <see cref="Fix(Subtitle, bool, bool, bool, bool, bool, bool, Engine)"/> for a diarized
        /// transcript ("(speaker 0) Hello."): each run of lines by one speaker is post-processed on
        /// its own, without its label, and gets the label back afterwards.
        /// </summary>
        /// <remarks>
        /// The merge and split steps treat a label as words, so on the whole transcript they moved
        /// labels into the middle of lines and merged two speakers into one line - after which the
        /// second speaker's words were credited to the first.
        /// </remarks>
        private Subtitle FixPerSpeaker(Subtitle subtitle, bool usePostProcessing, bool addPeriods, bool mergeLines, bool fixCasing, bool fixShortDuration, bool splitLines, Engine engine)
        {
            if (!usePostProcessing || !subtitle.Paragraphs.Any(p => SpeakerLabelParser.TrySplit(p.Text, out _, out _)))
            {
                return Fix(subtitle, usePostProcessing, addPeriods, mergeLines, fixCasing, fixShortDuration, splitLines, engine);
            }

            var result = new Subtitle();
            var index = 0;
            while (index < subtitle.Paragraphs.Count)
            {
                var label = GetSpeakerLabel(subtitle.Paragraphs[index].Text, out var speaker);
                var run = new Subtitle();
                while (index < subtitle.Paragraphs.Count)
                {
                    var paragraph = subtitle.Paragraphs[index];
                    GetSpeakerLabel(paragraph.Text, out var paragraphSpeaker);
                    if (paragraphSpeaker != speaker)
                    {
                        break;
                    }

                    SpeakerLabelParser.TrySplit(paragraph.Text, out _, out var spokenText);
                    run.Paragraphs.Add(new Paragraph(paragraph) { Text = spokenText });
                    index++;
                }

                var nextRunStart = index < subtitle.Paragraphs.Count ? subtitle.Paragraphs[index].StartTime.TotalMilliseconds : double.MaxValue;
                var fixedRun = Fix(run, usePostProcessing, addPeriods, mergeLines, fixCasing, fixShortDuration, splitLines, engine);
                foreach (var paragraph in fixedRun.Paragraphs)
                {
                    if (label.Length > 0)
                    {
                        paragraph.Text = label + " " + paragraph.Text;
                    }

                    result.Paragraphs.Add(paragraph);
                }

                // A run cannot see the next speaker, so lengthening its last short line could
                // run it into their first one.
                var last = fixedRun.Paragraphs.LastOrDefault();
                var latestEnd = nextRunStart - Configuration.Settings.General.MinimumMillisecondsBetweenLines;
                if (last != null && last.EndTime.TotalMilliseconds > latestEnd && latestEnd > last.StartTime.TotalMilliseconds)
                {
                    last.EndTime.TotalMilliseconds = latestEnd;
                }
            }

            result.Renumber();
            return result;
        }

        /// <returns>The label as the engine wrote it ("(speaker 0)"), or empty for an unlabelled line.</returns>
        private static string GetSpeakerLabel(string text, out string speaker)
        {
            if (!SpeakerLabelParser.TrySplit(text, out speaker, out var spokenText))
            {
                return string.Empty;
            }

            return text[..(text.Length - spokenText.Length)].Trim();
        }

        /// <summary>
        /// Longest text a merged cue may hold: the rule profile's line length times its
        /// number of lines. A fixed "times two" merged one-line profiles (TikTok/Shorts)
        /// back into two-line cues (issue #15295).
        /// </summary>
        public static int GetParagraphMaxChars()
        {
            var general = Configuration.Settings.General;
            return general.SubtitleLineMaximumLength * Math.Max(1, general.MaxNumberOfLines);
        }

        internal static bool IsNonStandardLineTerminationLanguage(string language)
        {
            return language is "jp" or "ja" or "zh" or "cn" or "yue";
        }

        public Subtitle Fix(Subtitle subtitle, bool usePostProcessing, bool addPeriods, bool mergeLines, bool fixCasing, bool fixShortDuration, bool splitLines, Engine engine)
        {
            if (usePostProcessing && IsCrispAsrSingleWords(engine))
            {
                // Crisp ASR "Single words": each cue is one word with crispasr's exact timing
                // (#17518). Periods, splitting, merging and stretching short durations would all
                // change those words or times, and casing works per line - with one word per line
                // it would treat every word as a line start - so the words are kept as written.
                subtitle.Renumber();
                return subtitle;
            }

            if (usePostProcessing)
            {
                // Crisp ASR's highlighted lines repeat one cue per word - a period added to the
                // copy before a pause only would make the line jump as the last word lights up.
                if (addPeriods && !(engine == Engine.Whisper && CrispAsrHighlightWords.IsActive(EngineCommandLineArguments)))
                {
                    subtitle = AddPeriods(subtitle, TwoLetterLanguageCode);
                }

                if (fixCasing)
                {
                    subtitle = FixCasing(subtitle, TwoLetterLanguageCode, engine, GetCasingNames(), TwoLetterLanguageCode == "de" ? GetGermanNouns() : null);
                }

                if (splitLines && !IsNonStandardLineTerminationLanguage(TwoLetterLanguageCode) && AllowLineContentMove(engine))
                {
                    var totalMaxChars = Configuration.Settings.General.SubtitleLineMaximumLength * Configuration.Settings.General.MaxNumberOfLines;
                    subtitle = SplitLongLinesHelper.SplitLongLinesInSubtitle(subtitle, totalMaxChars, Configuration.Settings.General.SubtitleLineMaximumLength);
                    subtitle = TextSplit.TryForWholeSentences(subtitle, TwoLetterLanguageCode, Configuration.Settings.General.SubtitleLineMaximumLength);
                    subtitle = TextSplit.TryForWholeSentences(subtitle, TwoLetterLanguageCode, Configuration.Settings.General.SubtitleLineMaximumLength);
                }

                if (mergeLines && AllowLineContentMove(engine))
                {
                    subtitle = MergeShortLines(subtitle, TwoLetterLanguageCode);
                    subtitle = AutoBalanceLines(subtitle, TwoLetterLanguageCode);
                }

                // Runs last: splitting long lines divides their time and creates
                // new short lines, so fixing durations before split/merge left
                // those untouched (discussion #12929).
                if (fixShortDuration)
                {
                    subtitle = FixShortDuration(subtitle);

                    // Engines hand back overlapping segments, and extending short
                    // lines can create more - straighten them out so the result
                    // does not arrive in the grid full of red overlaps (issue #13973).
                    subtitle = FixOverlaps(subtitle);
                }
            }

            subtitle.Renumber();
            return subtitle;
        }

        private bool IsCrispAsrSingleWords(Engine engine)
        {
            return engine == Engine.Whisper && CrispAsrHighlightWords.IsSingleWordsActive(EngineCommandLineArguments);
        }

        private bool AllowLineContentMove(Engine engine)
        {
            if (engine != Engine.Whisper)
            {
                return true;
            }

            if (string.IsNullOrEmpty(EngineCommandLineArguments))
            {
                return true;
            }

            var es = EngineCommandLineArguments.ToLowerInvariant();
            return !es.Contains("--highlight_words", StringComparison.OrdinalIgnoreCase) &&
                   !es.Contains("-hw ", StringComparison.OrdinalIgnoreCase) &&
                   !es.Contains("-hw=true", StringComparison.OrdinalIgnoreCase) &&
                   !es.Contains("--one_word", StringComparison.OrdinalIgnoreCase) &&
                   !CrispAsrHighlightWords.IsActive(es);
        }

        // Characters that already terminate a line, so no period should be appended.
        // Includes Latin punctuation plus Arabic (\u061F ? \u060C , \u061B ;), Urdu
        // full stop (\u06D4), ellipsis, CJK terminators, and closing quotes/brackets.
        private static readonly char[] LineTerminationChars =
            ".!?,:;)]}\"'\u061F\u060C\u061B\u06D4\u2026\u3002\uFF01\uFF1F\uFF0C\uFF1A\u3001\u00BB\u201D".ToCharArray();

        private static bool EndsWithLineTerminationChar(string text)
        {
            return text.Length > 0 && LineTerminationChars.Contains(text[text.Length - 1]);
        }

        public Subtitle AddPeriods(Subtitle inputSubtitle, string language)
        {
            if (IsNonStandardLineTerminationLanguage(language))
            {
                return new Subtitle(inputSubtitle);
            }

            var englishSkipLastWords = new[] { "with", "however", "a" };
            var englishSkipFirstWords = new[] { "to", "and", "but", "and", "with", "off", "have" };

            var subtitle = new Subtitle(inputSubtitle);
            for (var index = 0; index < subtitle.Paragraphs.Count - 1; index++)
            {
                var paragraph = subtitle.Paragraphs[index];
                var next = subtitle.Paragraphs[index + 1];
                if (next.StartTime.TotalMilliseconds - paragraph.EndTime.TotalMilliseconds > SetPeriodIfDistanceToNextIsMoreThan &&
                    !EndsWithLineTerminationChar(paragraph.Text))
                {
                    var gap = next.StartTime.TotalMilliseconds - paragraph.EndTime.TotalMilliseconds;
                    if (gap > SetPeriodIfDistanceToNextIsMoreThanAlways)
                    {
                        paragraph.Text += ".";
                    }
                    else
                    {
                        var lastWord = GetLastWord(paragraph.Text);
                        var nextFirstWord = GetFirstWord(next.Text);
                        if (TwoLetterLanguageCode == "en" && (englishSkipLastWords.Contains(lastWord) || englishSkipFirstWords.Contains(nextFirstWord)))
                        {
                            continue;
                        }

                        paragraph.Text += ".";
                    }
                }
            }

            var last = subtitle.GetParagraphOrDefault(subtitle.Paragraphs.Count - 1);
            if (last != null &&
                !EndsWithLineTerminationChar(last.Text))
            {
                subtitle.Paragraphs[subtitle.Paragraphs.Count - 1].Text += ".";
            }

            return subtitle;
        }

        private static string GetFirstWord(string text)
        {
            var arr = text.Split(' ', '\r', '\n', '\t', ',');
            return arr.Length == 0 ? string.Empty : arr[0];
        }

        private static string GetLastWord(string text)
        {
            var arr = text.Split(' ', '\r', '\n', '\t', ',');
            return arr.Length == 0 ? string.Empty : arr[arr.Length - 1];
        }

        public Subtitle MergeShortLines(Subtitle subtitle, string language)
        {
            const int maxMillisecondsBetweenLines = 100;
            const bool onlyContinuousLines = true;

            // Both the Vosk-style codes ("jp"/"cn") and the Whisper codes
            // ("ja"/"zh") must be handled - engines that report the Whisper
            // code used to silently fall through to the 86-char Latin cap
            // (issue #13548).
            if (language is "jp" or "ja")
            {
                ParagraphMaxChars = Math.Min(ParagraphMaxChars, AudioToTextLineMaxCharsJp);
            }

            if (language is "cn" or "zh" or "yue")
            {
                ParagraphMaxChars = Math.Min(ParagraphMaxChars, AudioToTextLineMaxCharsCn);
            }

            var mergedSubtitle = new Subtitle();
            var lastMerged = false;
            Paragraph? p = null;
            for (var i = 1; i < subtitle.Paragraphs.Count; i++)
            {
                if (!lastMerged)
                {
                    p = new Paragraph(subtitle.GetParagraphOrDefault(i - 1));
                    mergedSubtitle.Paragraphs.Add(p);
                }

                var next = subtitle.GetParagraphOrDefault(i);
                var nextNext = subtitle.GetParagraphOrDefault(i + 1);
                if (next != null && p != null)
                {
                    if (Utilities.QualifiesForMerge(p, next, maxMillisecondsBetweenLines, ParagraphMaxChars, onlyContinuousLines))
                    {
                        MergeNextIntoP(language, p, next);
                        lastMerged = true;
                    }
                    else if (IsNextCloseAndAlone(p, next, nextNext, maxMillisecondsBetweenLines, onlyContinuousLines, language))
                    {
                        var splitDone = false;
                        if (!IsNonStandardLineTerminationLanguage(language))
                        {
                            var pNew = new Paragraph(p);
                            MergeNextIntoP(language, pNew, next);
                            var textNoHtml = HtmlUtil.RemoveHtmlTags(pNew.Text, true);
                            var arr = textNoHtml.SplitToLines();
                            var tooManyLines = arr.Count > Math.Max(1, Configuration.Settings.General.MaxNumberOfLines);
                            foreach (var line in arr)
                            {
                                if (tooManyLines || line.Length > Configuration.Settings.General.SubtitleLineMaximumLength)
                                {
                                    var text = Utilities.AutoBreakLine(pNew.Text, language);
                                    arr = text.SplitToLines();
                                    if (arr.Count == 2)
                                    {
                                        var oldP = new Paragraph(p);

                                        p.Text = Utilities.AutoBreakLine(arr[0], language);
                                        next.Text = Utilities.AutoBreakLine(arr[1], language);

                                        var durationToMove = TextSplit.CalcDurationToMove(oldP, p, next);
                                        p.EndTime.TotalMilliseconds += durationToMove;
                                        next.StartTime.TotalMilliseconds += durationToMove;

                                        splitDone = true;
                                    }

                                    break;
                                }
                            }
                        }

                        if (splitDone)
                        {
                            lastMerged = false;
                        }
                        else
                        {
                            MergeNextIntoP(language, p, next);
                            lastMerged = true;
                        }
                    }
                    else
                    {
                        lastMerged = false;
                    }
                }
                else
                {
                    lastMerged = false;
                }
            }

            if (lastMerged)
            {
                return mergedSubtitle;
            }

            var last = subtitle.GetParagraphOrDefault(subtitle.Paragraphs.Count - 1);
            if (last != null && !string.IsNullOrWhiteSpace(last.Text))
            {
                mergedSubtitle.Paragraphs.Add(new Paragraph(last));
            }

            return mergedSubtitle;
        }

        public Subtitle AutoBalanceLines(Subtitle subtitle, string language)
        {
            if (IsNonStandardLineTerminationLanguage(language))
            {
                return subtitle;
            }

            const int maxMillisecondsBetweenLines = 100;
            var shortLineCharsCount = Configuration.Settings.General.SubtitleLineMaximumLength;
            var deleteItems = new HashSet<Paragraph>(ReferenceEqualityComparer.Instance);

            var s = new Subtitle(subtitle);
            for (var i = 0; i < s.Paragraphs.Count - 1; i++)
            {
                var p = s.GetParagraphOrDefault(i);
                var next = s.GetParagraphOrDefault(i + 1);

                if (p == null || next == null || deleteItems.Contains(p))
                {
                    continue;
                }

                var gapToNext = next.StartTime.TotalMilliseconds - p.EndTime.TotalMilliseconds;
                if (gapToNext > maxMillisecondsBetweenLines || p.Text.HasSentenceEnding(language))
                {
                    continue;
                }

                if (next.Text.Contains(Environment.NewLine) || next.Text.Length > shortLineCharsCount)
                {
                    continue;
                }

                var text = Utilities.UnbreakLine(p.Text + " " + next.Text);
                var newText = Utilities.AutoBreakLine(text, language);
                var arr = newText.SplitToLines();
                if (arr.Count == 2)
                {
                    // Joining into one two-line cue is only allowed when the profile has two lines.
                    if (Configuration.Settings.General.MaxNumberOfLines >= 2 &&
                        arr[0].CountCharacters(false) < Configuration.Settings.General.SubtitleLineMaximumLength &&
                        arr[1].CountCharacters(false) < Configuration.Settings.General.SubtitleLineMaximumLength)
                    {
                        p.Text = newText;
                        p.EndTime.TotalMilliseconds = next.EndTime.TotalMilliseconds;
                        deleteItems.Add(next);
                    }
                    else
                    {
                        var oldP = new Paragraph(p);

                        p.Text = Utilities.AutoBreakLine(arr[0], language);
                        next.Text = Utilities.AutoBreakLine(arr[1], language);

                        var durationToMove = TextSplit.CalcDurationToMove(oldP, p, next);
                        p.EndTime.TotalMilliseconds += durationToMove;
                        next.StartTime.TotalMilliseconds += durationToMove;
                    }
                }
            }

            if (deleteItems.Count > 0)
            {
                s.Paragraphs.RemoveAll(deleteItems.Contains);
            }

            s.Renumber();
            return s;
        }

        private bool IsNextCloseAndAlone(Paragraph p, Paragraph next, Paragraph nextNext, int maxMillisecondsBetweenLines, bool onlyContinuousLines, string language)
        {
            if (nextNext == null || next.Text.Length > 12)
            {
                return false;
            }

            // Only allow extra characters when the merged text can be rebalanced.
            var maxChars = ParagraphMaxChars + (IsNonStandardLineTerminationLanguage(language) ? 0 : 5);
            if (!Utilities.QualifiesForMerge(p, next, maxMillisecondsBetweenLines, maxChars, onlyContinuousLines))
            {
                return false;
            }

            if (nextNext.StartTime.TotalMilliseconds - next.EndTime.TotalMilliseconds < maxMillisecondsBetweenLines + 100)
            {
                return false;
            }

            return true;
        }

        private static void MergeNextIntoP(string language, Paragraph p, Paragraph next)
        {
            if (GetStartTag(p.Text) == GetStartTag(next.Text) &&
                GetEndTag(p.Text) == GetEndTag(next.Text))
            {
                var s1 = p.Text.Trim();
                s1 = s1.Substring(0, s1.Length - GetEndTag(s1).Length);
                var s2 = next.Text.Trim();
                s2 = s2.Substring(GetStartTag(s2).Length);
                p.Text = Utilities.AutoBreakLine(s1 + Environment.NewLine + s2, language);
            }
            else
            {
                p.Text = Utilities.AutoBreakLine(p.Text + Environment.NewLine + next.Text, language);
            }

            p.EndTime = next.EndTime;

            if (IsNonStandardLineTerminationLanguage(language))
            {
                p.Text = p.Text.RemoveChar('\r').RemoveChar('\n').RemoveChar(' ');
            }
        }

        public static Subtitle FixCasing(Subtitle inputSubtitle, string language, Engine engine)
        {
            return FixCasing(inputSubtitle, language, engine, LoadCasingNames(language), language == "de" ? new GermanNouns() : null);
        }

        /// <summary>
        /// The names for the casing pass. A diarized transcript is post-processed once per speaker
        /// turn, so the name list (and the German nouns) are loaded once per post-processor
        /// instead of parsing the dictionary files again for every turn.
        /// </summary>
        private NameListIndex GetCasingNames() => _casingNames ??= LoadCasingNames(TwoLetterLanguageCode);

        private GermanNouns GetGermanNouns() => _germanNouns ??= new GermanNouns();

        private static NameListIndex LoadCasingNames(string language)
        {
            var nameList = new NameList(Configuration.DictionariesDirectory, language, false, string.Empty);
            var nameListInclMulti = nameList.GetAllNames();
            if (nameListInclMulti.Contains("US") && language == "en")
            {
                nameListInclMulti.Remove("US");
            }

            return new NameListIndex(nameListInclMulti);
        }

        private static Subtitle FixCasing(Subtitle inputSubtitle, string language, Engine engine, NameListIndex names, GermanNouns? germanNouns)
        {
            var subtitle = new Subtitle(inputSubtitle);

            // fix casing for names
            var lastLine = string.Empty;
            foreach (var paragraph in subtitle.Paragraphs)
            {
                var text = paragraph.Text;
                var textNoTags = HtmlUtil.RemoveHtmlTags(text, true);
                if (textNoTags != textNoTags.ToUpperInvariant() && !string.IsNullOrEmpty(text))
                {
                    var st = new StrippableText(text);
                    st.FixCasing(names, true, engine == Engine.Vosk, engine == Engine.Vosk, lastLine);
                    paragraph.Text = st.MergedString;
                }

                lastLine = text;
            }

            // fix german nouns
            if (language == "de" && germanNouns != null)
            {
                foreach (var paragraph in subtitle.Paragraphs)
                {
                    paragraph.Text = germanNouns.UppercaseNouns(paragraph.Text);
                }
            }

            return subtitle;
        }

        private static string GetEndTag(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            text = text.Trim();
            if (!text.EndsWith('>'))
            {
                return string.Empty;
            }

            var endTag = string.Empty;
            var start = text.LastIndexOf("</", StringComparison.Ordinal);
            if (start > 0 && start >= text.Length - 8)
            {
                endTag = text.Substring(start);
            }
            return endTag;
        }

        private static string GetStartTag(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            text = text.Trim();
            if (!text.StartsWith('<'))
            {
                return string.Empty;
            }

            var startTag = string.Empty;
            var end = text.IndexOf('>');
            if (end > 0 && end < 25)
            {
                startTag = text.Substring(0, end + 1);
            }

            return startTag;
        }

        private static Subtitle FixShortDuration(Subtitle inputSubtitle)
        {
            var subtitle = new Subtitle(inputSubtitle);
            new FixShortDisplayTimes().Fix(subtitle, new EmptyFixCallback());
            return subtitle;
        }

        private static Subtitle FixOverlaps(Subtitle inputSubtitle)
        {
            var subtitle = new Subtitle(inputSubtitle);
            new FixOverlappingDisplayTimes().Fix(subtitle, new EmptyFixCallback());
            return subtitle;
        }
    }
}
