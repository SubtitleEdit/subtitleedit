using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;
using Nikse.SubtitleEdit.Core.Dictionaries;
using Nikse.SubtitleEdit.Core.Settings;

namespace Nikse.SubtitleEdit.UiLogic.Translate;

public static partial class MergeAndSplitHelper
{
    private const int MinCharsForHalving = 500;
    private const int MaxGapBetweenContinuousLinesMs = 1000;
    private static readonly TimeSpan PreferredCutPause = TimeSpan.FromSeconds(30);
    private const double PreferredCutMinShare = 0.9;
    private const char PeriodPlaceholder = '¤';
    private static readonly char[] SentenceEndChars = ['.', '?', '!'];

    private static DateTime _lastTranslateCompletedUtc = DateTime.MinValue;

    public static bool MergeSplitProblems { get; set; }

    /// <summary>
    /// Abbreviations ("Mrs.", "Dr.", "usw.") for a language code, each with its trailing period.
    /// A period that closes one of them ends a word, not a sentence, so the merge/split
    /// bookkeeping skips it: an engine that renders "Frau Meier." as "Mrs. Meier." otherwise
    /// cuts that row off at "Mrs." and shifts every following row by a sentence (#14484).
    /// Replaceable so tests can supply a fixed list instead of the dictionary folder.
    /// </summary>
    public static Func<string, HashSet<string>> AbbreviationsForLanguage { get; set; } = LoadAbbreviations;

    private static readonly ConcurrentDictionary<string, HashSet<string>> AbbreviationCache = new();

    private static HashSet<string> LoadAbbreviations(string languageCode)
    {
        // AbbreviationList.Load takes the first two letters for the base list, so "en",
        // "eng_Latn" and "en-US" all map to en_abbreviations.xml.
        var key = languageCode ?? string.Empty;
        return AbbreviationCache.GetOrAdd(key, code => AbbreviationList.Load(Configuration.DictionariesDirectory, code));
    }

    /// <param name="applyRowUpdate">Optional marshaller invoked around every write to the
    /// UI-bound rows. The Avalonia caller passes a dispatcher invoke so bindings update on
    /// the UI thread; headless callers (seconv) omit it and rows are written directly.</param>
    public static async Task<int> MergeAndTranslateIfPossible(
        ObservableCollection<TranslateRow> rows,
        TranslationPair source,
        TranslationPair target,
        int index,
        IAutoTranslator autoTranslator,
        bool forceSingleLineMode,
        CancellationToken cancellationToken,
        Action<Action>? applyRowUpdate = null)
    {
        applyRowUpdate ??= action => action();

        if (index < rows.Count &&
            (IsKeptUntranslated(rows[index].Text) ||
             (autoTranslator is ChatGptTranslate && string.IsNullOrWhiteSpace(rows[index].Text))))
        {
            var row = rows[index];
            applyRowUpdate(() => row.TranslatedText = row.Text);
            return 1;
        }

        var noSentenceEndingSource = IsNonMergeLanguage(source);
        var noSentenceEndingTarget = IsNonMergeLanguage(target);

        var maxChars = CalculateMaxChars(autoTranslator, forceSingleLineMode);
        if (!forceSingleLineMode && autoTranslator is ChatGptTranslate chatGpt)
        {
            var translatedCount = await TranslateChatGptBatch(rows, source, target, index, chatGpt, maxChars,
                cancellationToken, applyRowUpdate);
            if (translatedCount > 0)
            {
                return translatedCount;
            }

            forceSingleLineMode = true;
            maxChars = 0;
        }

        var joinContinuousRowsWithLineBreak = autoTranslator is ILineBreakPreservingTranslator;

        var preferNaturalCut = !forceSingleLineMode;
        var sourceLanguage = TextRulesLanguage(source.TwoLetterIsoLanguageName ?? source.Code);

        // Only the rows from index up to where the merge stops are used, so copy and format a
        // window of rows (indexes relative to it) instead of every remaining row per request -
        // that was O(N^2) over a run, and per line in single-line mode. The merge is sequential,
        // so when it runs to the end of a window that is not the end of the file, redo it with a
        // bigger window: the result is the same as with all remaining rows.
        var initialNoSentenceEndingSource = noSentenceEndingSource;
        var windowSize = InitialWindowSize;
        TranslateRow[] tempSubtitle;
        List<Formatting> formattingList;
        MergeResult mergeResult;
        while (true)
        {
            var count = Math.Max(0, Math.Min(windowSize, rows.Count - index));
            tempSubtitle = CreateTempSubtitle(rows, index, count);
            // source.Code, not target.Code: HandleFormatting feeds this to PreTranslate (whose
            // rules are guarded by source == "en") and to Formatting.SetTagsAndReturnTrimmed,
            // which decides un-breaking from LanguagesAllowingLineMerging - both are properties
            // of the text being sent, not of the language being requested.
            formattingList = HandleFormatting(tempSubtitle, 0, TextRulesLanguage(source.Code));
            // Engines may return an empty reply for punctuation or the "..." placeholder
            // used for drawings and music symbols. There is no dialogue to retry in these cues.
            if (HasNoDialogue(tempSubtitle[0].Text, formattingList[0]))
            {
                var row = rows[index];
                applyRowUpdate(() => row.TranslatedText = row.Text);
                return 1;
            }

            // Any font markup left after extraction is local to part of a cue. Never
            // let a sentence split move it (or half of an opening tag) to another cue.
            if (Formatting.HasFontMarkup(tempSubtitle[0].Text))
            {
                return await TranslateFontRuns(tempSubtitle[0].Text, formattingList[0], rows[index], source, target,
                    autoTranslator, cancellationToken, applyRowUpdate);
            }

            // Stop before a cue that needs separate handling. Blank rows can still
            // participate in the existing merge/split alignment.
            for (var i = 1; i < count; i++)
            {
                if (Formatting.HasFontMarkup(tempSubtitle[i].Text) ||
                    (!string.IsNullOrWhiteSpace(rows[index + i].Text) && HasNoDialogue(tempSubtitle[i].Text, formattingList[i])))
                {
                    tempSubtitle = tempSubtitle[..i];
                    break;
                }
            }

            noSentenceEndingSource = initialNoSentenceEndingSource;
            mergeResult = TryMergeLines(tempSubtitle, 0, maxChars, ref noSentenceEndingSource, noSentenceEndingTarget,
                sourceLanguage, joinContinuousRowsWithLineBreak);
            if (tempSubtitle.Length < count || !mergeResult.ReachedEndOfRows || index + count >= rows.Count)
            {
                break;
            }

            windowSize *= 2;
        }

        if (mergeResult.HasError)
        {
            return 0;
        }

        if (preferNaturalCut && mergeResult.ReachedSizeLimit)
        {
            var cut = FindPreferredCut(rows, index, mergeResult);
            if (cut > 0)
            {
                // Merge the shorter window and measure that text: it is exactly what is sent. Only
                // cut when the boundary is very close to the end - the shorter request keeps at
                // least 90% of the text - so the cut never costs much context.
                var cutSubtitle = tempSubtitle[..cut];
                var cutResult = MergeMultipleLines(cutSubtitle, 0, maxChars, noSentenceEndingSource, noSentenceEndingTarget,
                    sourceLanguage, joinContinuousRowsWithLineBreak);
                if (!cutResult.HasError &&
                    Utilities.UrlEncodeLength(cutResult.Text) >= Utilities.UrlEncodeLength(mergeResult.Text) * PreferredCutMinShare)
                {
                    tempSubtitle = cutSubtitle;
                    mergeResult = cutResult;
                }
            }
        }

        await DelayBetweenRequestsIfNeeded(cancellationToken);
        var mergedTranslation = await autoTranslator.Translate(mergeResult.Text, source.Code, target.Code, cancellationToken);
        _lastTranslateCompletedUtc = DateTime.UtcNow;

        if (forceSingleLineMode || mergeResult.ParagraphCount == 1)
        {
            return ApplySingleLineTranslation(rows, target, index, formattingList, mergedTranslation, applyRowUpdate);
        }

        return TrySplitStrategies(rows, target, index, tempSubtitle, formattingList, mergeResult, mergedTranslation, applyRowUpdate);
    }

    // Decode only for classification. Preserve the original spelling of entities in the cue.
    internal static bool HasNoDialogue(string input, Formatting? formatting = null) =>
        formatting?.KeepsOriginalText == true ||
        !WebUtility.HtmlDecode(HtmlUtil.RemoveHtmlTags(input, true)).EnumerateRunes().Any(Rune.IsLetterOrDigit);

    [GeneratedRegex(@"(</font>|<font [^>]+>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FontTags();

    private static async Task<int> TranslateFontRuns(string text, Formatting outer, TranslateRow row,
        TranslationPair source, TranslationPair target, IAutoTranslator translator,
        CancellationToken cancellationToken, Action<Action> applyRowUpdate)
    {
        // Captured tags stay at odd indexes. Keep them and the whitespace between speakers
        // verbatim, and publish the cue only after every text run has translated successfully.
        var parts = FontTags().Split(text);
        for (var i = 0; i < parts.Length; i += 2)
        {
            var spoken = parts[i].Trim();
            // A model translating an isolated reply can drop its speaker dash (#17860).
            if (spoken.Length > 1 && DialogDashes.Contains(spoken[0]) && char.IsWhiteSpace(spoken[1]))
            {
                spoken = spoken[1..].TrimStart();
            }

            if (spoken.Length == 0)
            {
                continue;
            }

            var formatting = new Formatting();
            var input = formatting.SetTagsAndReturnTrimmed(spoken, TextRulesLanguage(source.Code));
            // Dashes and punctuation outside a font tag form separate runs. Keep them
            // in place even when the engine returns nothing for punctuation alone.
            if (HasNoDialogue(input, formatting))
            {
                continue;
            }

            await DelayBetweenRequestsIfNeeded(cancellationToken);
            var result = await translator.Translate(input, source.Code, target.Code, cancellationToken);
            _lastTranslateCompletedUtc = DateTime.UtcNow;
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(result))
            {
                return 0;
            }

            var start = parts[i].TrimEnd().Length - spoken.Length;
            parts[i] = parts[i][..start] + formatting.ReAddFormatting(result) + parts[i][(start + spoken.Length)..];
        }

        var translated = outer.ReAddFormatting(string.Concat(parts));
        applyRowUpdate(() => row.TranslatedText = translated);
        return 1;
    }

    private static async Task<int> TranslateChatGptBatch(
        ObservableCollection<TranslateRow> rows, TranslationPair source, TranslationPair target,
        int index, ChatGptTranslate translator, int maxBytes, CancellationToken cancellationToken,
        Action<Action> applyRowUpdate)
    {
        const int maxBatchCues = 20;
        var count = Math.Min(maxBatchCues, rows.Count - index);
        var batchRows = CreateTempSubtitle(rows, index, count);
        var formatting = HandleFormatting(batchRows, 0, TextRulesLanguage(source.Code));
        var cues = new List<ChatGptTranslate.Cue>();
        for (var offset = 0; offset < count; offset++)
        {
            var original = rows[index + offset];
            if (IsKeptUntranslated(original.Text) || HasNoDialogue(batchRows[offset].Text, formatting[offset]) ||
                Formatting.HasFontMarkup(batchRows[offset].Text))
            {
                break;
            }

            // Use stable row positions: imported subtitle numbering can be missing or duplicated.
            cues.Add(new ChatGptTranslate.Cue(index + offset + 1, batchRows[offset].Text));
            if (ChatGptTranslate.GetSerializedCuesByteCount(cues) > maxBytes)
            {
                cues.RemoveAt(cues.Count - 1);
                break;
            }
        }

        while (cues.Count > 1)
        {
            await DelayBetweenRequestsIfNeeded(cancellationToken);
            var results = await translator.TranslateCues(cues, source.Code, target.Code, cancellationToken);
            _lastTranslateCompletedUtc = DateTime.UtcNow;
            if (results != null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                applyRowUpdate(() =>
                {
                    for (var offset = 0; offset < cues.Count; offset++)
                    {
                        var text = results[cues[offset].Id];
                        rows[index + offset].TranslatedText = RebalanceLines(formatting[offset].ReAddFormatting(text), target, rows[index + offset].Text);
                    }
                });
                return cues.Count;
            }

            var smallerCount = cues.Count / 2;
            cues.RemoveRange(smallerCount, cues.Count - smallerCount);
        }

        return 0;
    }

    /// <summary>
    /// True when the "do not translate lines in music symbols" setting is on and the text is a
    /// music line, see <see cref="IsMusicLine"/>. Such a row is copied as-is instead of being sent
    /// to the translator, so lyrics stay in the original language and do not use up the engine's
    /// quota (#9969).
    /// </summary>
    public static bool IsKeptUntranslated(string? text)
    {
        return Configuration.Settings.Tools.AutoTranslateKeepMusicLines && IsMusicLine(text);
    }

    /// <summary>
    /// True when, once tags are removed, the text both starts and ends with a music symbol, or
    /// every line starts or ends with one. The latter covers lyrics marked per line ("♪ One\n♪ Two")
    /// and rows that open or close a verse ("♪ Still singing"), also after a dialog dash. A line
    /// without any symbol is speech, so the row still goes to the translator (#16546).
    /// </summary>
    public static bool IsMusicLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var s = HtmlUtil.RemoveHtmlTags(text, true).Trim();
        if (s.Length == 0)
        {
            return false;
        }

        if (StartsWithMusicSymbol(s) && EndsWithMusicSymbol(s))
        {
            return true;
        }

        var hasMusicLine = false;
        foreach (var rawLine in s.SplitToLines())
        {
            var line = rawLine.Trim().TrimStart(DialogDashes).TrimStart();
            if (line.Length == 0)
            {
                continue;
            }

            if (!StartsWithMusicSymbol(line) && !EndsWithMusicSymbol(line))
            {
                return false;
            }

            hasMusicLine = true;
        }

        return hasMusicLine;
    }

    // Strings, not chars: 🎵 and 🎶 are surrogate pairs.
    private static readonly string[] MusicSymbols = ["♩", "♪", "♫", "♬", "🎵", "🎶"];

    private static readonly char[] DialogDashes = ['-', '‐', '–', '—'];

    private static bool StartsWithMusicSymbol(string s)
    {
        foreach (var symbol in MusicSymbols)
        {
            if (s.StartsWith(symbol, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EndsWithMusicSymbol(string s)
    {
        foreach (var symbol in MusicSymbols)
        {
            if (s.EndsWith(symbol, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Honours the user's "delay in seconds between requests" setting by waiting until that delay
    /// has passed since the previous request finished. Cloud engines enforce strict requests-per-second
    /// limits and answer with 429 when they are exceeded (#12921).
    /// </summary>
    /// <remarks>
    /// The timestamp is not reset between runs on purpose: an idle period longer than the delay
    /// already satisfies it, so the first request of a run never waits.
    /// </remarks>
    private static async Task DelayBetweenRequestsIfNeeded(CancellationToken cancellationToken)
    {
        var delaySeconds = Configuration.Settings.Tools.AutoTranslateDelaySeconds;
        if (delaySeconds <= 0)
        {
            return;
        }

        var remaining = TimeSpan.FromSeconds(delaySeconds) - (DateTime.UtcNow - _lastTranslateCompletedUtc);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, cancellationToken);
        }
    }

    private const int InitialWindowSize = 64;

    /// <summary>
    /// The latest completed merge item boundary that falls at a speaker change or a long pause,
    /// as a row count from <paramref name="index"/>; 0 when there is none or the size limit
    /// already falls at one. The caller checks the cut is close enough to the end.
    /// </summary>
    private static int FindPreferredCut(ObservableCollection<TranslateRow> rows, int index, MergeResult merge)
    {
        var preferred = new HashSet<int>();
        var latestEnd = rows[index].Hide;
        var speaker = GetSpeakerTurn(rows[index].Text).Speaker;
        for (var offset = 1; offset <= merge.ParagraphCount; offset++)
        {
            var row = rows[index + offset];
            var turn = GetSpeakerTurn(row.Text);
            if (row.Show - latestEnd > PreferredCutPause || turn.StartsDialogue ||
                (turn.Speaker.Length > 0 && turn.Speaker != speaker))
            {
                preferred.Add(offset);
            }

            if (row.Hide > latestEnd)
            {
                latestEnd = row.Hide;
            }

            if (turn.Speaker.Length > 0 || turn.StartsDialogue)
            {
                speaker = turn.Speaker;
            }
        }

        if (preferred.Contains(merge.ParagraphCount))
        {
            return 0; // The size limit already falls at a natural boundary.
        }

        // Only back up at completed merge items (all but the last). Count rows per item, as
        // FinalizeResult does for ParagraphCount: an empty row's item does not carry its own
        // row index. Only the latest boundary is worth trying - an earlier one sends less text,
        // so if the latest misses the budget check, every earlier one does too.
        var end = 0;
        var latestPreferred = 0;
        for (var i = 0; i < merge.MergeResultItems.Count - 1; i++)
        {
            var item = merge.MergeResultItems[i];
            end += item.EndIndex - item.StartIndex + 1;
            if (preferred.Contains(end))
            {
                latestPreferred = end;
            }
        }

        return latestPreferred;
    }

    private static (string Speaker, bool StartsDialogue) GetSpeakerTurn(string text)
    {
        var plain = HtmlUtil.RemoveHtmlTags(text, true).TrimStart();
        var match = SpeakerLabelPrefix.Regex().Match(plain);
        // "[SPEAKER_01]", "Speaker 1:" and "(speaker-001)" are one speaker: compare the number.
        var speaker = string.Empty;
        if (match.Success)
        {
            speaker = match.Groups["name"].Value["speaker".Length..].TrimStart(' ', '_', '-').TrimStart('0');
            if (speaker.Length == 0)
            {
                speaker = "0";
            }
        }
        var dialogue = plain.AsSpan(match.Length);
        var startsDialogue = dialogue.Length > 0 && Array.IndexOf(DialogDashes, dialogue[0]) >= 0 &&
            (dialogue.Length == 1 || char.IsWhiteSpace(dialogue[1]) || dialogue[0] is '—' or '–');
        return (speaker, startsDialogue);
    }

    private static TranslateRow[] CreateTempSubtitle(ObservableCollection<TranslateRow> rows, int start, int count)
    {
        var result = new TranslateRow[count];
        for (var i = 0; i < count; i++)
        {
            var p = rows[start + i];
            result[i] = new TranslateRow
            {
                Number = p.Number,
                Show = p.Show,
                Hide = p.Hide,
                Duration = p.Duration,
                Text = p.Text
            };
        }

        return result;
    }

    private static int CalculateMaxChars(IAutoTranslator autoTranslator, bool forceSingleLineMode)
    {
        if (Configuration.Settings.Tools.AutoTranslateMaxBytes <= 0)
        {
            Configuration.Settings.Tools.AutoTranslateMaxBytes = new ToolsSettings().AutoTranslateMaxBytes;
        }

        var maxChars = Math.Min(autoTranslator.MaxCharacters, Configuration.Settings.Tools.AutoTranslateMaxBytes);

        if (forceSingleLineMode)
        {
            return 0;
        }

        if (MergeSplitProblems)
        {
            MergeSplitProblems = false;
            if (maxChars > MinCharsForHalving)
            {
                maxChars /= 2;
            }
        }

        return maxChars;
    }

    private static MergeResult TryMergeLines(
        TranslateRow[] tempSubtitle,
        int index,
        int maxChars,
        ref bool noSentenceEndingSource,
        bool noSentenceEndingTarget,
        string sourceLanguage,
        bool joinContinuousRowsWithLineBreak)
    {
        var mergeResult = MergeMultipleLines(tempSubtitle, index, maxChars, noSentenceEndingSource, noSentenceEndingTarget, sourceLanguage, joinContinuousRowsWithLineBreak);

        if (mergeResult.HasError)
        {
            MergeSplitProblems = true;

            if (!noSentenceEndingSource)
            {
                noSentenceEndingSource = true;
                mergeResult = MergeMultipleLines(tempSubtitle, index, maxChars, noSentenceEndingSource, noSentenceEndingTarget, sourceLanguage, joinContinuousRowsWithLineBreak);
            }
        }

        return mergeResult;
    }

    private static int ApplySingleLineTranslation(
        ObservableCollection<TranslateRow> rows,
        TranslationPair target,
        int index,
        List<Formatting> formattingList,
        string mergedTranslation,
        Action<Action> applyRowUpdate)
    {
        // An engine that returns nothing has not translated the line: reporting 1 reset the
        // caller's no-progress counter, so the retry never fired and the row was left blank.
        if (index < rows.Count && formattingList.Count > 0 && !string.IsNullOrWhiteSpace(mergedTranslation))
        {
            applyRowUpdate(() => rows[index].TranslatedText = RebalanceLines(formattingList[0].ReAddFormatting(mergedTranslation), target, rows[index].Text));
            return 1;
        }
        return 0;
    }

    private static int TrySplitStrategies(
        ObservableCollection<TranslateRow> rows,
        TranslationPair target,
        int index,
        TranslateRow[] tempSubtitle,
        List<Formatting> formattingList,
        MergeResult mergeResult,
        string mergedTranslation,
        Action<Action> applyRowUpdate)
    {
        // tempSubtitle is the window starting at rows[index]
        var sourceTexts = tempSubtitle.Select(p => p.Text).ToList();
        var mergeCount = mergeResult.ParagraphCount;
        var sourceAbbreviations = AbbreviationsForLanguage(mergeResult.SourceLanguage);
        var targetAbbreviations = AbbreviationsForLanguage(TextRulesLanguage(target.TwoLetterIsoLanguageName ?? target.Code));

        // Strategy 1: Split by line ending chars where period count matches
        var splitResult = SplitMultipleLines(mergeResult, mergedTranslation, TextRulesLanguage(target.Code));
        if (IsSplitValid(splitResult, mergeCount, sourceTexts, 0) &&
            (mergeResult.NoSentenceEndingSource || HasMatchingPeriodCount(mergeResult.Text, mergedTranslation, sourceAbbreviations, targetAbbreviations)))
        {
            return ApplySplitResult(rows, target, index, formattingList, splitResult, applyRowUpdate);
        }

        // Strategy 2: Split per number of lines
        var lineCountResult = TrySplitByLineCount(rows, target, index, formattingList, mergeResult, mergedTranslation, splitResult, applyRowUpdate);
        if (lineCountResult > 0)
        {
            return lineCountResult;
        }

        // Strategy 3: Split with periods in numbers normalized
        var noPeriodsInNumbersTranslation = FixPeriodInNumbers(mergedTranslation);
        splitResult = SplitMultipleLines(mergeResult, noPeriodsInNumbersTranslation, TextRulesLanguage(target.Code));
        if (IsSplitValid(splitResult, mergeCount, sourceTexts, 0) &&
            (mergeResult.NoSentenceEndingSource || HasMatchingPeriodCount(mergeResult.Text, noPeriodsInNumbersTranslation, sourceAbbreviations, targetAbbreviations)))
        {
            return ApplySplitResult(rows, target, index, formattingList, splitResult, applyRowUpdate, restorePeriodPlaceholder: true);
        }

        // Strategy 4: Split by line ending chars (relaxed - no period count check). Without
        // that check a stray period the engine introduced (an abbreviation not in the list)
        // shifts every following row by a sentence, and when the block ends in a rarer
        // character like '?' the final row swallows the rest so the split still "succeeds"
        // (#14484). The proportion check catches that shape: a row cut off at "Mrs." is far
        // shorter than its source, and the final row is far longer.
        splitResult = SplitMultipleLines(mergeResult, mergedTranslation, TextRulesLanguage(target.Code));
        if (IsSplitValid(splitResult, mergeCount, sourceTexts, 0) &&
            HasPlausibleProportions(mergeResult, splitResult))
        {
            return ApplySplitResult(rows, target, index, formattingList, splitResult, applyRowUpdate);
        }

        MergeSplitProblems = true;
        return 0;
    }

    private static bool IsSplitValid(List<string> splitResult, int expectedCount, List<string> sourceTexts, int index)
    {
        return splitResult.Count == expectedCount && HasSameEmptyLines(splitResult, sourceTexts, index) &&
               !HasDuplicatedTranslation(splitResult, sourceTexts, index);
    }

    /// <summary>
    /// True when a row got the same translation as an earlier row of a different source: the
    /// engine merged two rows and padded the end with a copy, so every row in between holds its
    /// neighbour's translation while the row count still matches (#16555).
    /// </summary>
    private static bool HasDuplicatedTranslation(List<string> translations, List<string> sourceTexts, int index)
    {
        var sources = sourceTexts.Skip(index).Take(translations.Count).ToList();
        return TranslationShiftGuard.FindDuplicatedTranslation(sources, translations) >= 0;
    }

    private static bool HasMatchingPeriodCount(string source, string translation, HashSet<string> sourceAbbreviations, HashSet<string> targetAbbreviations)
    {
        return CountSentencePeriods(source, sourceAbbreviations) == CountSentencePeriods(translation, targetAbbreviations);
    }

    /// <summary>
    /// Counts the periods in <paramref name="text"/> that can end a sentence: a period closing a
    /// known abbreviation ("Mrs." in "Mrs. Meier") is skipped, unless it is also the last thing
    /// in the text, where it ends the row whatever the word ("Apples, pears, etc.").
    /// </summary>
    public static int CountSentencePeriods(string text, HashSet<string> abbreviations)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '.' && !IsAbbreviationPeriod(text, i, abbreviations))
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsAbbreviationPeriod(string text, int periodIndex, HashSet<string> abbreviations)
    {
        // Only a period followed by more text on the same line can be an abbreviation's:
        // at the end of the text or before a line break it ends the row either way.
        if (periodIndex + 1 >= text.Length)
        {
            return false;
        }

        // A period between two letters is an inner abbreviation period ("p.m.", "e.g.").
        if (periodIndex > 0 && char.IsLetter(text[periodIndex - 1]) && char.IsLetter(text[periodIndex + 1]))
        {
            return true;
        }

        if (text[periodIndex + 1] != ' ')
        {
            return false;
        }

        var start = periodIndex;
        while (start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] == '.'))
        {
            start--;
        }

        var word = text.Substring(start, periodIndex - start + 1);
        if (word.Length == 1 || word.Contains("..", StringComparison.Ordinal))
        {
            return false; // a lone period, or an ellipsis "Wait..." - both end a sentence
        }

        // "a.m.", "e.g.", "U.S.": an inner period marks an abbreviation without a list entry.
        return word.IndexOf('.') < word.Length - 1 || abbreviations.Contains(word);
    }

    private const int MinSourceLengthForProportionCheck = 10;
    private const double MinPlausibleProportion = 0.5;
    private const double MaxPlausibleProportion = 3.0;

    /// <summary>
    /// A row's share of the reply should be roughly its share of the request. Short source rows
    /// are exempt ("Wer?" may legitimately come back as "Who is that?"), and the band is wide
    /// because engines rephrase freely; the shape this rejects is a row reduced to a fragment or
    /// a row that swallowed its neighbours' sentences.
    /// </summary>
    private static bool HasPlausibleProportions(MergeResult mergeResult, List<string> splitResult)
    {
        var pairs = new List<(int SourceLength, int ReplyLength)>();
        var lineIndex = 0;
        foreach (var item in mergeResult.MergeResultItems)
        {
            var rowCount = item.IsEmpty ? 1 : item.EndIndex - item.StartIndex + 1;
            var replyLength = 0;
            for (var i = 0; i < rowCount && lineIndex < splitResult.Count; i++, lineIndex++)
            {
                replyLength += CountNonWhiteSpace(splitResult[lineIndex]);
            }

            if (!item.IsEmpty)
            {
                pairs.Add((CountNonWhiteSpace(item.Text), replyLength));
            }
        }

        var sourceTotal = pairs.Sum(p => p.SourceLength);
        var replyTotal = pairs.Sum(p => p.ReplyLength);
        if (sourceTotal == 0 || replyTotal == 0)
        {
            return true;
        }

        var overallRatio = (double)replyTotal / sourceTotal;
        foreach (var (sourceLength, replyLength) in pairs)
        {
            if (sourceLength < MinSourceLengthForProportionCheck)
            {
                continue;
            }

            var proportion = replyLength / (sourceLength * overallRatio);
            if (proportion < MinPlausibleProportion || proportion > MaxPlausibleProportion)
            {
                return false;
            }
        }

        return true;
    }

    private static int CountNonWhiteSpace(string text)
    {
        var count = 0;
        foreach (var ch in text)
        {
            if (!char.IsWhiteSpace(ch))
            {
                count++;
            }
        }

        return count;
    }

    private static int ApplySplitResult(
        ObservableCollection<TranslateRow> rows,
        TranslationPair target,
        int index,
        List<Formatting> formattingList,
        List<string> splitResult,
        Action<Action> applyRowUpdate,
        bool restorePeriodPlaceholder = false)
    {
        var linesTranslated = 0;
        var idx = 0;

        applyRowUpdate(() =>
        {
            foreach (var line in splitResult)
            {
                if (index >= rows.Count || idx >= formattingList.Count)
                {
                    break;
                }

                var text = restorePeriodPlaceholder ? line.Replace(PeriodPlaceholder, '.') : line;
                rows[index].TranslatedText = RebalanceLines(formattingList[idx].ReAddFormatting(text), target, rows[index].Text);
                index++;
                linesTranslated++;
                idx++;
            }
        });

        return linesTranslated;
    }

    private static int TrySplitByLineCount(
        ObservableCollection<TranslateRow> rows,
        TranslationPair target,
        int index,
        List<Formatting> formattingList,
        MergeResult mergeResult,
        string mergedTranslation,
        List<string> splitResult,
        Action<Action> applyRowUpdate)
    {
        var translatedLines = mergedTranslation.SplitToLines();
        if (mergeResult.NoSentenceEndingSource)
        {
            // Sources without sentence endings (Chinese/Japanese) are sent with "." separator lines.
            // Models often drop some or all of them and reply with one line per row (#16386), so
            // only the content lines are compared and dealt out - the separators carry nothing.
            translatedLines = translatedLines.Where(line => line.Trim() != ".").ToList();
            if (translatedLines.Count != CountContentLines(mergeResult.Text))
            {
                return 0;
            }
        }
        else if (translatedLines.Count != mergeResult.Text.CountLines())
        {
            return 0;
        }

        var translatedLinesIdx = 0;

        // Build the candidate result in a scratch list first - the rows are live and
        // UI-bound, so nothing may be written to them until the split has validated.
        var pending = new List<string>();
        var itemSources = new List<string>(mergeResult.MergeResultItems.Count);
        var itemTranslations = new List<string>(mergeResult.MergeResultItems.Count);
        foreach (var mergeItem in mergeResult.MergeResultItems)
        {
            var numberOfParagraphs = mergeItem.EndIndex - mergeItem.StartIndex + 1;
            var numberOfLines = mergeResult.NoSentenceEndingSource ? CountContentLines(mergeItem.Text) : mergeItem.Text.CountLines();

            var translatedText = BuildTranslatedText(translatedLines, ref translatedLinesIdx, numberOfLines);
            itemSources.Add(mergeItem.Text);
            itemTranslations.Add(translatedText);

            // The rows of a sentence were sent as lines: deal the reply's lines back out to them
            // instead of re-cutting the sentence by length, which moved words into the
            // neighbouring row (#15602).
            var splitParts = mergeResult.ContinuousRowsJoinedWithLineBreak && mergeItem.Continuous
                ? SplitByPreservedLineBreaks(translatedText, mergeItem) ?? TextSplit.SplitMulti(translatedText, numberOfParagraphs, TextRulesLanguage(target.TwoLetterIsoLanguageName))
                : TextSplit.SplitMulti(translatedText, numberOfParagraphs, TextRulesLanguage(target.TwoLetterIsoLanguageName));

            for (var i = 0; i < splitParts.Count && pending.Count < rows.Count - index; i++)
            {
                pending.Add(AutoBreakIfNeeded(splitParts[i], TextRulesLanguage(target.TwoLetterIsoLanguageName)));
            }
        }

        var pendingSources = rows.Skip(index).Take(pending.Count).Select(p => p.Text).ToList();
        if (pending.Count == mergeResult.ParagraphCount &&
            HasSameEmptyLines(pending, pendingSources, 0) &&
            !HasDuplicatedTranslation(pending, pendingSources, 0) &&
            !HasDuplicatedTranslation(itemTranslations, itemSources, 0))
        {
            applyRowUpdate(() =>
            {
                for (var i = 0; i < pending.Count; i++)
                {
                    rows[index + i].TranslatedText = pending[i];
                }
            });

            return ApplyFormattingToExistingTranslations(rows, target, index, formattingList, mergeResult.ParagraphCount, applyRowUpdate);
        }

        return 0;
    }

    private static string BuildTranslatedText(List<string> translatedLines, ref int translatedLinesIdx, int numberOfLines)
    {
        var sb = new StringBuilder();
        for (var j = 0; j < numberOfLines && translatedLinesIdx < translatedLines.Count; j++)
        {
            sb.AppendLine(translatedLines[translatedLinesIdx]);
            translatedLinesIdx++;
        }
        return sb.ToString().Trim();
    }

    private static int CountContentLines(string text)
    {
        return text.SplitToLines().Count(line => line.Trim() != ".");
    }

    // Line merging and breaking rules are keyed on "pt", whatever the region the engine asks for.
    internal static string TextRulesLanguage(string code)
    {
        return code.Equals("pt-BR", StringComparison.OrdinalIgnoreCase) ||
               code.Equals("pt-PT", StringComparison.OrdinalIgnoreCase)
            ? "pt"
            : code;
    }

    private static string AutoBreakIfNeeded(string text, string language)
    {
        // Any sentence ending inside the text earns a break attempt, not only a period: a row
        // holding "Who? Kira Dorn." was kept on one line while "I told you so. Kira Dorn." was
        // broken (#14484).
        if (text.Contains('\n') ||
            text.TrimEnd(SentenceEndChars).IndexOfAny(SentenceEndChars) >= 0 ||
            text.Length >= Configuration.Settings.General.SubtitleLineMaximumLength)
        {
            return Utilities.AutoBreakLine(
                text,
                Configuration.Settings.General.SubtitleLineMaximumLength * 2,
                Configuration.Settings.General.MergeLinesShorterThan,
                language);
        }
        return text;
    }

    private static int ApplyFormattingToExistingTranslations(
        ObservableCollection<TranslateRow> rows,
        TranslationPair target,
        int index,
        List<Formatting> formattingList,
        int count,
        Action<Action> applyRowUpdate)
    {
        var linesTranslated = 0;

        applyRowUpdate(() =>
        {
            for (var i = 0; i < count; i++)
            {
                if (i >= formattingList.Count || index >= rows.Count)
                {
                    break;
                }

                rows[index].TranslatedText = RebalanceLines(formattingList[i].ReAddFormatting(rows[index].TranslatedText), target, rows[index].Text);
                index++;
                linesTranslated++;
            }
        });

        return linesTranslated;
    }

    private static string FixPeriodInNumbers(string mergedTranslation)
    {
        var findCommaNumber = FindPeriodInNumber();
        var s = mergedTranslation;
        while (true)
        {
            var match = findCommaNumber.Match(s);
            if (match.Success)
            {
                s = s.Remove(match.Index + 1, 1);
                s = s.Insert(match.Index + 1, PeriodPlaceholder.ToString());
            }
            else
            {
                return s;
            }
        }
    }

    [GeneratedRegex(@"\d\.\d")]
    private static partial Regex FindPeriodInNumber();

    private static bool HasSameEmptyLines(List<string> newTexts, List<string> sourceSubtitle, int index)
    {
        for (var i = 0; i < newTexts.Count && i + index < sourceSubtitle.Count; i++)
        {
            var inputBlank = string.IsNullOrWhiteSpace(sourceSubtitle[i + index]);
            var outputBlank = string.IsNullOrWhiteSpace(newTexts[i]);
            if (inputBlank != outputBlank)
            {
                return false;
            }
        }

        return true;
    }

    private static List<Formatting> HandleFormatting(TranslateRow[] rows, int index, string sourceLanguage)
    {
        var formattingList = new List<Formatting>();

        for (var i = index; i < rows.Length; i++)
        {
            var p = rows[i];
            var f = new Formatting();
            var text = f.SetTagsAndReturnTrimmed(TranslationHelper.PreTranslate(p.Text, sourceLanguage), sourceLanguage);
            p.Text = text;
            formattingList.Add(f);
        }

        return formattingList;
    }

    /// <param name="joinContinuousRowsWithLineBreak">Join the rows of one sentence with a line
    /// break instead of a space - only for an <see cref="ILineBreakPreservingTranslator"/>, whose
    /// reply keeps the break where the row boundary belongs (#14803).</param>
    public static MergeResult MergeMultipleLines(TranslateRow[] sourceSubtitle, int index, int maxTextSize, bool noSentenceEndingSource, bool noSentenceEndingTarget, string sourceLanguage = "", bool joinContinuousRowsWithLineBreak = false)
    {
        var result = new MergeResult
        {
            MergeResultItems = new List<MergeResultItem>(),
            NoSentenceEndingSource = noSentenceEndingSource,
            NoSentenceEndingTarget = noSentenceEndingTarget,
            SourceLanguage = sourceLanguage ?? string.Empty,
            ContinuousRowsJoinedWithLineBreak = joinContinuousRowsWithLineBreak,
        };

        var context = new MergeContext(sourceSubtitle, index, AbbreviationsForLanguage(result.SourceLanguage));

        // Initialize with the first subtitle line
        InitializeFirstItem(result, context);

        result.ReachedEndOfRows = true;
        for (var i = index + 1; i < sourceSubtitle.Length; i++)
        {
            var currentRow = sourceSubtitle[i];

            // A music line kept in the source language ends the request; the next call copies it.
            if (IsKeptUntranslated(currentRow.Text))
            {
                result.ReachedEndOfRows = false;
                break;
            }

            if (ExceedsMaxSize(result, context, currentRow, maxTextSize))
            {
                result.ReachedSizeLimit = true;
                result.ReachedEndOfRows = false;
                break;
            }

            var continueProcessing = ProcessRow(result, context, currentRow, i, noSentenceEndingSource);
            if (!continueProcessing)
            {
                result.ReachedEndOfRows = false;
                break;
            }
        }

        FinalizeResult(result, context);
        return result;
    }

    private sealed class MergeContext
    {
        public MergeResultItem? CurrentItem { get; set; }
        public StringBuilder TextBuilder { get; set; }
        public TranslateRow PreviousRow { get; set; }
        public int StartIndex { get; }

        // Memo for ExceedsMaxSize: result.Text gets a new string identity whenever a row is
        // merged in, so its URL-encoded length is recomputed only then - not per visited row,
        // which re-encoded the whole accumulated text every iteration (O(N^2) over a run).
        public string? EncodedLengthTextRef { get; set; }
        public int EncodedLengthValue { get; set; }
        public HashSet<string> Abbreviations { get; }

        public MergeContext(TranslateRow[] sourceSubtitle, int index, HashSet<string> abbreviations)
        {
            StartIndex = index;
            PreviousRow = sourceSubtitle[index];
            TextBuilder = new StringBuilder();
            Abbreviations = abbreviations;
        }

        /// <summary>
        /// How many times the item's end character occurs in its text - the split later cuts
        /// the reply at that occurrence. Abbreviation periods are not sentence ends and are
        /// not counted, on either side.
        /// </summary>
        public int CountEndChar(char endChar)
        {
            return endChar == '.'
                ? CountSentencePeriods(TextBuilder.ToString(), Abbreviations)
                : TextBuilder.CountChar(endChar);
        }
    }

    private static void InitializeFirstItem(MergeResult result, MergeContext context)
    {
        var firstRow = context.PreviousRow;
        context.CurrentItem = new MergeResultItem
        {
            StartIndex = context.StartIndex,
            EndIndex = context.StartIndex,
            Text = string.Empty,
            Paragraphs = new List<TranslateRow> { firstRow },
        };

        result.Text = firstRow.Text;
        context.CurrentItem.Text = firstRow.Text;

        if (string.IsNullOrWhiteSpace(result.Text))
        {
            context.CurrentItem.IsEmpty = true;
            context.CurrentItem.Text = string.Empty;
            result.MergeResultItems.Add(context.CurrentItem);
            context.CurrentItem = null;
            result.Text = string.Empty;
        }
        else
        {
            context.TextBuilder = new StringBuilder(result.Text);
        }
    }

    private static readonly int NewLineUrlEncodeLength = Utilities.UrlEncodeLength(Environment.NewLine);

    private static bool ExceedsMaxSize(MergeResult result, MergeContext context, TranslateRow currentRow, int maxTextSize)
    {
        if (context.CurrentItem == null)
        {
            return false;
        }

        // UrlEncodeLength is a per-char sum, so summing the parts equals encoding the
        // concatenation without building the throwaway "accumulated + row" string.
        if (!ReferenceEquals(context.EncodedLengthTextRef, result.Text))
        {
            context.EncodedLengthTextRef = result.Text;
            context.EncodedLengthValue = Utilities.UrlEncodeLength(result.Text);
        }

        return context.EncodedLengthValue + NewLineUrlEncodeLength + Utilities.UrlEncodeLength(currentRow.Text) > maxTextSize;
    }

    private static bool ProcessRow(MergeResult result, MergeContext context, TranslateRow currentRow, int rowIndex, bool noSentenceEndingSource)
    {
        if (noSentenceEndingSource)
        {
            ProcessNoSentenceEndingRow(result, context, currentRow, rowIndex);
        }
        else if (string.IsNullOrWhiteSpace(currentRow.Text))
        {
            ProcessEmptyRow(result, context, rowIndex);
        }
        else if (result.Text.HasSentenceEnding() || string.IsNullOrWhiteSpace(result.Text))
        {
            ProcessSentenceEndingRow(result, context, currentRow, rowIndex);
        }
        else if (IsContinuousWithPrevious(context, currentRow))
        {
            ProcessContinuousRow(result, context, currentRow, rowIndex);
        }
        else
        {
            result.HasError = true;
            return false; // Cannot process - weird continuation
        }

        context.PreviousRow = currentRow;
        return true;
    }

    private static void ProcessNoSentenceEndingRow(MergeResult result, MergeContext context, TranslateRow currentRow, int rowIndex)
    {
        if (context.CurrentItem == null)
        {
            return;
        }

        context.CurrentItem.TextIndexEnd = result.Text.Length;
        result.Text += Environment.NewLine + "." + Environment.NewLine + currentRow.Text;
        context.CurrentItem.Paragraphs.Add(currentRow);
        context.CurrentItem.TextIndexStart = result.Text.Length;
        context.CurrentItem.StartIndex = rowIndex - 1;
        context.CurrentItem.EndIndex = rowIndex - 1;

        result.MergeResultItems.Add(context.CurrentItem);

        context.TextBuilder = new StringBuilder(currentRow.Text);
        context.CurrentItem = new MergeResultItem
        {
            StartIndex = rowIndex,
            EndIndex = rowIndex,
            Text = currentRow.Text,
            Paragraphs = new List<TranslateRow> { currentRow }
        };
    }

    private static void ProcessEmptyRow(MergeResult result, MergeContext context, int rowIndex)
    {
        if (context.CurrentItem != null && result.Text.Length > 0)
        {
            var endChar = GetEndChar(result.Text);
            context.CurrentItem.TextIndexStart = result.Text.Length;
            context.CurrentItem.TextIndexEnd = result.Text.Length;
            context.CurrentItem.EndChar = endChar;
            context.CurrentItem.EndCharOccurrences = context.CountEndChar(endChar);
            result.MergeResultItems.Add(context.CurrentItem);
        }

        result.MergeResultItems.Add(new MergeResultItem
        {
            StartIndex = context.StartIndex,
            EndIndex = context.StartIndex,
            IsEmpty = true,
            TextIndexStart = result.Text.Length,
            TextIndexEnd = result.Text.Length,
            Text = string.Empty,
            Paragraphs = new List<TranslateRow>(),
        });

        context.CurrentItem = null;
        context.TextBuilder = new StringBuilder();
    }

    private static void ProcessSentenceEndingRow(MergeResult result, MergeContext context, TranslateRow currentRow, int rowIndex)
    {
        if (context.CurrentItem != null)
        {
            if (string.IsNullOrWhiteSpace(result.Text))
            {
                context.CurrentItem.TextIndexEnd = result.Text.Length;
            }
            else
            {
                var endChar = GetEndChar(result.Text);
                context.CurrentItem.EndChar = endChar;
                context.CurrentItem.EndCharOccurrences = context.CountEndChar(endChar);
                context.CurrentItem.TextIndexEnd = result.Text.Length;
            }

            result.MergeResultItems.Add(context.CurrentItem);
        }

        context.TextBuilder = new StringBuilder(currentRow.Text);
        result.Text += Environment.NewLine + currentRow.Text;

        context.CurrentItem = new MergeResultItem
        {
            StartIndex = rowIndex,
            EndIndex = rowIndex,
            TextIndexStart = result.Text.Length,
            Text = currentRow.Text,
            Paragraphs = new List<TranslateRow> { currentRow },
        };
    }

    private static bool IsContinuousWithPrevious(MergeContext context, TranslateRow currentRow)
    {
        if (context.CurrentItem == null)
        {
            return false;
        }

        var isFirstOrContinuous = context.CurrentItem.Continuous || context.CurrentItem.StartIndex == context.CurrentItem.EndIndex;
        var gapMs = currentRow.Show.TotalMilliseconds - context.PreviousRow.Hide.TotalMilliseconds;

        return isFirstOrContinuous && gapMs < MaxGapBetweenContinuousLinesMs;
    }

    private static void ProcessContinuousRow(MergeResult result, MergeContext context, TranslateRow currentRow, int rowIndex)
    {
        if (context.CurrentItem == null)
        {
            return;
        }

        var separator = result.ContinuousRowsJoinedWithLineBreak ? Environment.NewLine : " ";
        context.TextBuilder.Append(separator);
        context.TextBuilder.Append(currentRow.Text);
        result.Text += separator + currentRow.Text;
        context.CurrentItem.Text += separator + currentRow.Text;
        context.CurrentItem.Continuous = true;
        context.CurrentItem.Paragraphs.Add(currentRow);
        context.CurrentItem.EndIndex = rowIndex;
        context.CurrentItem.TextIndexEnd = result.Text.Length;
    }

    private static void FinalizeResult(MergeResult result, MergeContext context)
    {
        if (context.CurrentItem != null)
        {
            result.MergeResultItems.Add(context.CurrentItem);

            if (result.Text.Length > 0 && result.Text.HasSentenceEnding())
            {
                var endChar = GetEndChar(result.Text);
                context.CurrentItem.EndChar = endChar;
                context.CurrentItem.EndCharOccurrences = context.CountEndChar(endChar);
            }
        }

        result.Text = result.Text.Trim();
        result.ParagraphCount = result.MergeResultItems.Sum(p => p.EndIndex - p.StartIndex + 1);

        foreach (var item in result.MergeResultItems)
        {
            item.Text = item.Text.Trim();
        }
    }

    public static List<string> SplitMultipleLines(MergeResult mergeResult, string translatedText, string language)
    {
        var text = translatedText;

        if (mergeResult.NoSentenceEndingSource)
        {
            return SplitByPeriodMarkers(text);
        }

        var abbreviations = AbbreviationsForLanguage(language);
        var lines = new List<string>();
        foreach (var item in mergeResult.MergeResultItems)
        {
            if (item.IsEmpty)
            {
                lines.Add(string.Empty);
                continue;
            }

            var part = ExtractPartForItem(ref text, item, abbreviations);
            if (string.IsNullOrEmpty(part) && !item.IsEmpty)
            {
                return []; // Failed to extract part
            }

            if (item.Continuous)
            {
                lines.AddRange(SplitContinuousText(part, item, language, mergeResult.ContinuousRowsJoinedWithLineBreak));
            }
            else
            {
                lines.Add(AutoBreakIfTooLong(part));
            }
        }

        // If there's remaining text, the split failed
        return string.IsNullOrEmpty(text) ? lines : [];
    }

    private static List<string> SplitByPeriodMarkers(string text)
    {
        var lines = new List<string>();
        var sb = new StringBuilder();

        foreach (var translatedLine in text.SplitToLines())
        {
            var trimmed = translatedLine.Trim();
            if (trimmed == ".")
            {
                lines.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else
            {
                sb.AppendLine(trimmed);
            }
        }

        if (sb.Length > 0)
        {
            lines.Add(sb.ToString().Trim());
        }

        return lines;
    }

    private static string ExtractPartForItem(ref string text, MergeResultItem item, HashSet<string> abbreviations)
    {
        if (item.EndChar == '\0')
        {
            var result = text;
            text = string.Empty;
            return result;
        }

        var part = FindPartByEndChar(text, item.EndChar, item.EndCharOccurrences, abbreviations);
        if (!string.IsNullOrEmpty(part))
        {
            // The anchor sits inside a closing quote ("hört."), so the quote itself follows the
            // cut and belongs to this row - whichever quote the engine chose: DeepL renders an
            // English "…" as «…» in Italian, and a » left behind opened the next row (#14866).
            // French puts a no-break space before its closing guillemet ("feu. »"); that space
            // is taken along only when a quote does follow it.
            var end = part.Length;
            for (var i = end; i < text.Length; i++)
            {
                if (text[i].IsClosingQuoteChar())
                {
                    end = i + 1;
                }
                else if (!text[i].IsNoBreakSpace())
                {
                    break;
                }
            }

            part = text[..end];
            text = text[end..].Trim();
        }

        return part;
    }

    /// <summary>
    /// The character the split anchors on: the sentence-ending punctuation, looking past a
    /// closing quote so "hört." anchors on the period. Quotes are a poor anchor - engines add,
    /// drop and curl them freely, and each stray one shifted every later row by a sentence
    /// while the period counts still matched (#14484).
    /// </summary>
    private static char GetEndChar(string text)
    {
        var i = text.Length - 1;
        while (i > 0 && (text[i].IsClosingQuoteChar() || text[i].IsNoBreakSpace()))
        {
            i--;
        }

        return i < text.Length - 1 && text[..(i + 1)].HasSentenceEnding() ? text[i] : text[^1];
    }

    /// <summary>
    /// Cuts <paramref name="input"/> after the n-th occurrence of the end character; a period
    /// closing a known abbreviation does not count. Fewer occurrences than asked for return the
    /// whole input, so the last row of a block absorbs an engine's merged sentences.
    /// </summary>
    private static string FindPartByEndChar(string input, char endChar, int targetOccurrence, HashSet<string> abbreviations)
    {
        var count = 0;
        for (var i = 0; i < input.Length; i++)
        {
            if (input[i] != endChar || (endChar == '.' && IsAbbreviationPeriod(input, i, abbreviations)))
            {
                continue;
            }

            count++;
            if (count == targetOccurrence)
            {
                return input[..(i + 1)];
            }
        }

        return count == 0 ? string.Empty : input;
    }

    private static string AutoBreakIfTooLong(string text)
    {
        return text.Length > Configuration.Settings.General.SubtitleLineMaximumLength
            ? Utilities.AutoBreakLine(text)
            : text;
    }

    private static List<string> SplitContinuousText(string text, MergeResultItem item, string language, bool joinedWithLineBreak)
    {
        var paragraphCount = item.EndIndex - item.StartIndex + 1;

        if (joinedWithLineBreak)
        {
            var aligned = SplitByPreservedLineBreaks(text, item);
            if (aligned != null)
            {
                return aligned;
            }

            // The engine did not keep the breaks after all: hand the length/duration heuristics
            // the one-line sentence they expect.
            text = string.Join(" ", text.SplitToLines().Select(l => l.Trim()).Where(l => l.Length > 0));
        }

        if (paragraphCount == 2 && item.Paragraphs.Count == 2)
        {
            return SplitIntoTwoParts(text, item, language);
        }

        if (item.Paragraphs.Count == paragraphCount &&
            TrySplitAtRetainedSemicolon(text, item, language) is { } semicolonSplit)
        {
            return semicolonSplit;
        }

        return TextSplit.SplitMulti(text, paragraphCount, language);
    }

    /// <summary>
    /// Deals the reply's lines out to the rows the way the request's lines were dealt: a row
    /// that was sent as two lines takes two lines back. Null when the engine returned a
    /// different number of lines than it was sent, or a blank one for a row.
    /// </summary>
    private static List<string>? SplitByPreservedLineBreaks(string text, MergeResultItem item)
    {
        var replyLines = text.SplitToLines();
        var lineCounts = item.Paragraphs.Select(p => p.Text.CountLines()).ToList();
        if (replyLines.Count != lineCounts.Sum())
        {
            return null;
        }

        var rows = new List<string>();
        var lineIndex = 0;
        foreach (var lineCount in lineCounts)
        {
            var rowText = string.Join(Environment.NewLine, replyLines.Skip(lineIndex).Take(lineCount)).Trim();
            if (rowText.Length == 0)
            {
                return null;
            }

            rows.Add(rowText);
            lineIndex += lineCount;
        }

        return rows;
    }

    /// <summary>
    /// Splits one translation that covers two rows back into a text per row, with the same
    /// length/duration/punctuation candidates the merge path uses, each part re-broken into
    /// subtitle lines. Null when the text cannot be split into two non-empty parts.
    /// </summary>
    public static List<string>? SplitTranslationInTwo(string text, TranslateRow first, TranslateRow second, string language)
    {
        var oneLine = string.Join(" ", text.SplitToLines().Select(l => l.Trim()).Where(l => l.Length > 0));
        var item = new MergeResultItem { StartIndex = 0, EndIndex = 1, Paragraphs = [first, second] };
        var parts = SplitIntoTwoParts(oneLine, item, TextRulesLanguage(language));
        if (parts.Count != 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
        {
            return null;
        }

        return parts.Select(part => AutoBreakIfNeeded(part.Trim(), TextRulesLanguage(language))).ToList();
    }

    private static List<string> SplitIntoTwoParts(string text, MergeResultItem item, string language)
    {
        var semicolonSplit = TrySplitAtRetainedSemicolon(text, item, language);
        if (semicolonSplit != null)
        {
            return semicolonSplit;
        }

        var candidates = GenerateSplitCandidates(text, item, language);

        if (candidates.Count == 0)
        {
            return Utilities.AutoBreakLine(text, Configuration.Settings.General.SubtitleLineMaximumLength * 2, 0, language)
                .SplitToLines()
                .ToList();
        }

        var bestCandidate = SelectBestCandidate(candidates, item);
        return [bestCandidate.Part1, bestCandidate.Part2];
    }

    private static readonly char[] SemicolonChars = [';', '；', '؛'];

    /// <summary>
    /// A sentence over several cues where cues end with a semicolon: when the translation kept
    /// as many semicolons as the source has, cut it after the ones that match those cue ends,
    /// then split each piece over its own cues as usual. Every cut must sit about where the
    /// source cue boundary does, so a semicolon the engine moved does not leave a stub cue.
    /// Null when the rule does not apply.
    /// </summary>
    private static List<string>? TrySplitAtRetainedSemicolon(string text, MergeResultItem item, string language)
    {
        var cues = item.Paragraphs.Select(p => p.Text.Trim()).ToList();
        if (cues.Count < 2)
        {
            return null;
        }

        // Source semicolons in order; a cue (not the last) ending with one anchors a cut.
        var anchors = new List<(int Row, int Ordinal, int SourceEnd)>();
        var sourceSemicolons = 0;
        var sourceLength = 0;
        for (var row = 0; row < cues.Count; row++)
        {
            sourceSemicolons += cues[row].AsSpan().Count(';');
            sourceLength += (row > 0 ? 1 : 0) + cues[row].Length;
            if (row < cues.Count - 1 && cues[row].EndsWith(';'))
            {
                anchors.Add((row, sourceSemicolons - 1, sourceLength));
            }
        }

        if (anchors.Count == 0)
        {
            return null;
        }

        var positions = new List<int>();
        for (var i = text.IndexOfAny(SemicolonChars); i >= 0; i = text.IndexOfAny(SemicolonChars, i + 1))
        {
            positions.Add(i);
        }

        if (positions.Count != sourceSemicolons)
        {
            return null;
        }

        var result = new List<string>();
        var textStart = 0;
        var firstRow = 0;
        foreach (var anchor in anchors)
        {
            var cut = positions[anchor.Ordinal] + 1;
            if (Math.Abs((double)anchor.SourceEnd / sourceLength - (double)cut / text.Length) > 0.15)
            {
                return null;
            }

            var segment = text[textStart..cut].Trim();
            if (segment.Length == 0 || string.IsNullOrWhiteSpace(text[cut..]))
            {
                return null;
            }

            result.AddRange(SplitSegment(segment, item.Paragraphs.GetRange(firstRow, anchor.Row - firstRow + 1), language));
            textStart = cut;
            firstRow = anchor.Row + 1;
        }

        result.AddRange(SplitSegment(text[textStart..].Trim(), item.Paragraphs.GetRange(firstRow, cues.Count - firstRow), language));
        return result.Count == cues.Count && result.All(part => !string.IsNullOrWhiteSpace(part)) ? result : null;
    }

    private static List<string> SplitSegment(string text, List<TranslateRow> rows, string language)
    {
        if (rows.Count == 1)
        {
            return [text];
        }

        if (rows.Count == 2)
        {
            // No cue in a segment but its last ends with an anchoring semicolon, so this does
            // not come back to the semicolon rule.
            var segmentItem = new MergeResultItem
            {
                StartIndex = 0,
                EndIndex = 1,
                Continuous = true,
                Paragraphs = rows,
                Text = string.Join(" ", rows.Select(r => r.Text.Trim())),
            };
            return SplitIntoTwoParts(text, segmentItem, language);
        }

        return TextSplit.SplitMulti(text, rows.Count, language);
    }

    private static List<SplitCandidate> GenerateSplitCandidates(string text, MergeResultItem item, string language)
    {
        var candidates = new List<SplitCandidate>();
        var maxCps = Configuration.Settings.General.SubtitleMaximumCharactersPerSeconds;

        // Strategy 1: Auto-break by language rules
        var autoBreak = Utilities.AutoBreakLine(text, Configuration.Settings.General.SubtitleLineMaximumLength * 2, 0, language)
            .SplitToLines();
        if (autoBreak.Count == 2)
        {
            candidates.Add(CreateCandidate(autoBreak[0], autoBreak[1], item, SplitStrategy.AutoBreak));
        }

        // Strategy 2: Split by character proportion (original text lengths)
        var charPctSplit = SplitByProportion(text, item.Paragraphs[0].Text.Length, item.Paragraphs[1].Text.Length);
        if (!string.IsNullOrEmpty(charPctSplit.Part1))
        {
            candidates.Add(CreateCandidate(charPctSplit.Part1, charPctSplit.Part2, item, SplitStrategy.CharacterProportion));
        }

        // Strategy 3: Split by duration proportion
        var durationPctSplit = SplitByProportion(text,
            item.Paragraphs[0].DurationTotalMilliseconds,
            item.Paragraphs[1].DurationTotalMilliseconds + 1); // +1 to avoid division by zero
        if (!string.IsNullOrEmpty(durationPctSplit.Part1))
        {
            candidates.Add(CreateCandidate(durationPctSplit.Part1, durationPctSplit.Part2, item, SplitStrategy.DurationProportion));
        }

        // Strategy 4: Split at punctuation boundaries
        var punctuationSplit = SplitAtBestPunctuation(text, item);
        if (!string.IsNullOrEmpty(punctuationSplit.Part1))
        {
            candidates.Add(CreateCandidate(punctuationSplit.Part1, punctuationSplit.Part2, item, SplitStrategy.Punctuation));
        }

        return candidates;
    }

    private static SplitCandidate CreateCandidate(string part1, string part2, MergeResultItem item, SplitStrategy strategy)
    {
        var cps1 = CalculateCps(part1, item.Paragraphs[0]);
        var cps2 = CalculateCps(part2, item.Paragraphs[1]);

        return new SplitCandidate
        {
            Part1 = part1,
            Part2 = part2,
            Cps1 = cps1,
            Cps2 = cps2,
            Strategy = strategy
        };
    }

    private static double CalculateCps(string text, TranslateRow paragraph)
    {
        return new Paragraph(text, paragraph.Show.TotalMilliseconds, paragraph.Hide.TotalMilliseconds)
            .GetCharactersPerSecond();
    }

    private static SplitCandidate SelectBestCandidate(List<SplitCandidate> candidates, MergeResultItem item)
    {
        var maxCps = Configuration.Settings.General.SubtitleMaximumCharactersPerSeconds;
        var maxLineLength = Configuration.Settings.General.SubtitleLineMaximumLength;

        // Score each candidate
        foreach (var candidate in candidates)
        {
            candidate.Score = CalculateCandidateScore(candidate, maxCps, maxLineLength);
        }

        // Return the candidate with the highest score (caller guarantees candidates is non-empty)
        return candidates.MaxBy(c => c.Score)!;
    }

    private static double CalculateCandidateScore(SplitCandidate candidate, double maxCps, int maxLineLength)
    {
        var score = 0.0;

        // Bonus for both parts being within CPS limits (most important)
        if (candidate.Cps1 < maxCps && candidate.Cps2 < maxCps)
        {
            score += 100;
        }
        else if (candidate.Cps1 < maxCps || candidate.Cps2 < maxCps)
        {
            score += 30; // Partial bonus if at least one is within limits
        }

        // Penalty for exceeding CPS (proportional to how much it exceeds)
        if (candidate.Cps1 > maxCps)
        {
            score -= (candidate.Cps1 - maxCps) * 2;
        }
        if (candidate.Cps2 > maxCps)
        {
            score -= (candidate.Cps2 - maxCps) * 2;
        }

        // Bonus for ending at natural break points
        if (EndsWithNaturalBreak(candidate.Part1))
        {
            score += 20;
        }

        // Bonus for balanced line lengths
        var lengthDiff = Math.Abs(candidate.Part1.Length - candidate.Part2.Length);
        var avgLength = (candidate.Part1.Length + candidate.Part2.Length) / 2.0;
        var balanceRatio = avgLength > 0 ? lengthDiff / avgLength : 0;
        score += (1 - balanceRatio) * 10; // Up to 10 points for perfect balance

        // Penalty for exceeding max line length
        if (candidate.Part1.Length > maxLineLength)
        {
            score -= 15;
        }
        if (candidate.Part2.Length > maxLineLength)
        {
            score -= 15;
        }

        // Small bonus based on strategy preference
        score += candidate.Strategy switch
        {
            SplitStrategy.Punctuation => 5,
            SplitStrategy.DurationProportion => 3,
            SplitStrategy.CharacterProportion => 2,
            SplitStrategy.AutoBreak => 1,
            _ => 0
        };

        return score;
    }

    private static bool EndsWithNaturalBreak(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var lastChar = text[^1];
        return lastChar is ',' or ';' or ':' or '.' or '!' or '?' or '—' or '-' or ')' or '"' or '\'';
    }

    private static (string Part1, string Part2) SplitByProportion(string text, double length1, double length2)
    {
        var totalLength = length1 + length2;
        if (totalLength <= 0)
        {
            return (string.Empty, string.Empty);
        }

        var targetIdx = (int)Math.Round(text.Length * length1 / totalLength, MidpointRounding.AwayFromZero);
        return FindNearestSpaceSplit(text, targetIdx);
    }

    private static (string Part1, string Part2) FindNearestSpaceSplit(string text, int targetIdx)
    {
        // Search outward from target index to find nearest space
        for (var offset = 0; offset < targetIdx && offset < text.Length - targetIdx; offset++)
        {
            var leftIdx = targetIdx - offset;
            if (leftIdx > 1 && text[leftIdx] == ' ')
            {
                return (text[..leftIdx].Trim(), text[(leftIdx + 1)..].Trim());
            }

            var rightIdx = targetIdx + offset;
            if (rightIdx < text.Length - 1 && text[rightIdx] == ' ')
            {
                return (text[..rightIdx].Trim(), text[(rightIdx + 1)..].Trim());
            }
        }

        return (string.Empty, string.Empty);
    }

    private static (string Part1, string Part2) SplitAtBestPunctuation(string text, MergeResultItem item)
    {
        // Priority order for punctuation-based splits
        char[] punctuationPriority = [',', ';', ':', '—', '-', ')'];

        var totalDuration = item.Paragraphs[0].DurationTotalMilliseconds + item.Paragraphs[1].DurationTotalMilliseconds;
        var targetRatio = totalDuration > 0
            ? item.Paragraphs[0].DurationTotalMilliseconds / totalDuration
            : 0.5;

        var targetIdx = (int)(text.Length * targetRatio);
        var searchRange = text.Length / 3; // Search within 33% of target

        foreach (var punct in punctuationPriority)
        {
            var bestIdx = FindBestPunctuationIndex(text, punct, targetIdx, searchRange);
            if (bestIdx > 0 && bestIdx < text.Length - 1)
            {
                // Split after the punctuation
                var splitIdx = bestIdx + 1;
                while (splitIdx < text.Length && text[splitIdx] == ' ')
                {
                    splitIdx++;
                }

                return (text[..splitIdx].Trim(), text[splitIdx..].Trim());
            }
        }

        return (string.Empty, string.Empty);
    }

    private static int FindBestPunctuationIndex(string text, char punct, int targetIdx, int searchRange)
    {
        var bestIdx = -1;
        var bestDistance = int.MaxValue;

        var startSearch = Math.Max(0, targetIdx - searchRange);
        var endSearch = Math.Min(text.Length, targetIdx + searchRange);

        for (var i = startSearch; i < endSearch; i++)
        {
            if (text[i] == punct)
            {
                var distance = Math.Abs(i - targetIdx);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIdx = i;
                }
            }
        }

        return bestIdx;
    }

    private enum SplitStrategy
    {
        AutoBreak,
        CharacterProportion,
        DurationProportion,
        Punctuation
    }

    private sealed class SplitCandidate
    {
        public required string Part1 { get; init; }
        public required string Part2 { get; init; }
        public double Cps1 { get; init; }
        public double Cps2 { get; init; }
        public SplitStrategy Strategy { get; init; }
        public double Score { get; set; }
    }

    /// <summary>
    /// Re-breaks a translated row that violates the active profile: more lines than
    /// "maximum number of lines", or a line longer than "single line maximum length".
    /// Engines keep the source's line breaks and add their own, so a two-line French source
    /// came back as three short Dutch lines that no tool would fix, since none of them was
    /// too long on its own (#14673). A result that already fits is left untouched so
    /// intentional breaks and dialog layouts survive; CJK targets are never re-broken.
    /// A row whose <paramref name="source"/> cue has one speaker per line gets that layout and keeps it,
    /// even with a line over the maximum, as a dash dialog does. The auto-break can only guess a change of
    /// speaker (a sentence end, then a dash or a name), so it broke such a row by length and left the second
    /// speaker's name or bracket inside a line. Text with CJK in it is laid out so too ("【Anna】" kept by a
    /// model), but still never re-broken.
    /// </summary>
    public static string RebalanceLines(string text, TranslationPair target, string? source = null) =>
        RebalanceLines(text, target, source, Configuration.Settings.Tools.AutoBreakDashEarly);

    internal static string RebalanceLines(string text, TranslationPair target, string? source, bool breakEarlyDialog)
    {
        if (string.IsNullOrWhiteSpace(text) || IsNonMergeLanguage(target) || IsCjkTarget(target))
        {
            return text;
        }

        if (breakEarlyDialog && source != null && DialogueMarkers.SpeakerPerLine(text, source) is { } dialogue)
        {
            return dialogue;
        }

        if (ContainsCjk(text))
        {
            return text;
        }

        // Lyrics keep one line per phrase; AutoBreakLine's own ♪ guard only fires on text that
        // still holds line breaks, which the UnbreakLine below removes, so guard here.
        if (text.Contains('♪') || text.Contains('♫'))
        {
            return text;
        }

        var maxLines = Configuration.Settings.General.MaxNumberOfLines;
        var maxLineLength = Configuration.Settings.General.SubtitleLineMaximumLength;
        var lines = HtmlUtil.RemoveHtmlTags(text, true).SplitToLines();
        if (lines.Count <= maxLines && lines.All(l => l.Length <= maxLineLength))
        {
            return text;
        }

        var language = TextRulesLanguage(target.TwoLetterIsoLanguageName ?? target.Code);
        var rebalanced = Utilities.AutoBreakLine(Utilities.UnbreakLine(text), language);
        return string.IsNullOrWhiteSpace(rebalanced) ? text : rebalanced;
    }

    /// <summary>
    /// CJK targets by code: the engines emit many variants ("zh-Hans", "zh-HK", "yue", "kor",
    /// "th") beyond the handful <see cref="IsNonMergeLanguage"/> knows, and re-breaking any of
    /// them inserts ASCII spaces into text that has none.
    /// </summary>
    private static bool IsCjkTarget(TranslationPair language)
    {
        var code = (language.TwoLetterIsoLanguageName ?? language.Code ?? string.Empty).ToLowerInvariant();
        return code.StartsWith("zh", StringComparison.Ordinal) ||
               code.StartsWith("zho", StringComparison.Ordinal) ||
               code.StartsWith("yue", StringComparison.Ordinal) ||
               code.StartsWith("ja", StringComparison.Ordinal) ||
               code.StartsWith("jpn", StringComparison.Ordinal) ||
               code.StartsWith("ko", StringComparison.Ordinal) ||
               code.StartsWith("kor", StringComparison.Ordinal) ||
               code.StartsWith("th", StringComparison.Ordinal) ||
               code.StartsWith("tha", StringComparison.Ordinal);
    }

    private static bool ContainsCjk(string text)
    {
        foreach (var c in text)
        {
            if (CalcCjk.IsCjk(c))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNonMergeLanguage(TranslationPair language)
    {
        var code = language.TwoLetterIsoLanguageName ?? language.Code;

        return code.ToLowerInvariant() == "zh" ||
               code.ToLowerInvariant() == "zh-cn" ||
               code.ToLowerInvariant() == "zh-tw" ||
               code.ToLowerInvariant() == "yue_hant" ||
               code.ToLowerInvariant() == "zho_hans" ||
               code.ToLowerInvariant() == "zho_hant" ||
               code.ToLowerInvariant() == "jpn_jpan" ||
               code.ToLowerInvariant() == "ja";
    }
}