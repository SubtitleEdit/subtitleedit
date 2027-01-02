using Nikse.SubtitleEdit.Core.Common;
using System.Collections.ObjectModel;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;

namespace Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

/// <summary>
/// Shared batch/context translation loop of the "advanced" local-LLM engines: sends numbered
/// batches with a rolling history of already-translated lines plus user-configured
/// synopsis/glossary/style, and requires a schema-constrained JSON reply so line alignment is
/// guaranteed. The Auto-translate loop and batch convert both call <see cref="TranslateBatchAsync"/>
/// (via <see cref="IBatchContextTranslator"/>); the plain <see cref="Translate"/> path (used for
/// "translate current line") is a context-free batch of one. Subclasses only supply the endpoint
/// and, where the server needs one, the model name; the host sets <see cref="Settings"/>.
/// </summary>
public abstract class AdvancedTranslatorBase : IAutoTranslator, IBatchContextTranslator, IDisposable
{
    private LlamaCppAdvancedClient? _client;
    private readonly BatchSizeGovernor _batchSizeGovernor = new();

    public abstract string Name { get; }
    public abstract string Url { get; }
    public string Error { get; set; } = string.Empty;
    public int MaxCharacters => 1000;

    /// <summary>
    /// Batch/context options and sampling overrides, read per batch (the client takes a copy of
    /// the reference in <see cref="Initialize"/>). A headless host (seconv) sets its own; the UI
    /// engines override this to read the persisted settings live, so a settings reset or import
    /// that replaces the settings object is picked up by the next translation run.
    /// </summary>
    public virtual SeLlamaCppAdvanced Settings { get; set; } = new();

    /// <summary>The chat-completions endpoint to call (read per request, after any server startup).</summary>
    protected abstract string GetApiUrl();

    /// <summary>The "model" request field; null for single-model servers like llama-server.</summary>
    protected virtual string? GetModel() => null;

    /// <summary>The key sent as a Bearer token (read per request); null or empty for a server that asks for none.</summary>
    protected virtual string? GetApiKey() => null;

    /// <summary>
    /// False for an engine whose endpoint is only known to speak the OpenAI chat-completions API,
    /// such as a hosted provider (read per request; see <see cref="LlamaCppAdvancedClient.LlamaCppExtensions"/>).
    /// </summary>
    protected virtual bool UsesLlamaCppExtensions => true;

    /// <summary>
    /// The endpoint, model and key a run would use, for a one-off request to the same server, such
    /// as "Generate with AI" in the advanced settings.
    /// </summary>
    public (string Url, string? Model, string? ApiKey) GetEndpoint() => (GetApiUrl(), GetModel(), GetApiKey());

    public void Initialize()
    {
        _client?.Dispose();
        _client = new LlamaCppAdvancedClient(Settings);
        _batchSizeGovernor.Reset();
    }

    public List<TranslationPair> GetSupportedSourceLanguages()
    {
        return ChatGptTranslate.ListLanguages();
    }

    public List<TranslationPair> GetSupportedTargetLanguages()
    {
        return ChatGptTranslate.ListLanguages();
    }

    public async Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
    {
        var stripped = StrippedLine.StripForTranslation(text.Trim());
        if (MergeAndSplitHelper.HasNoDialogue(stripped.Text))
        {
            return text;
        }

        var lines = new List<LlamaCppAdvancedProtocol.BatchLine> { new(1, stripped.Text) };
        var map = await TranslateLinesAsync(lines, new List<LlamaCppAdvancedProtocol.HistoryPair>(), sourceLanguageCode, targetLanguageCode, cancellationToken);
        // An echo that survived the warmer retry in TranslateLinesAsync is accepted: the line may
        // legitimately read the same in both languages, and failing it would abort the translation.
        // A broken value (leaked JSON, the prompt's example) is never written into the subtitle;
        // a value that is only long is accepted, as a lone line cannot be cut any further (#16885).
        if (map.TryGetValue(1, out var broken) && LlamaCppAdvancedProtocol.IsMalformedValue(stripped.Text, broken))
        {
            throw new HttpRequestException("No usable translation in " + Name + " reply: " + broken);
        }

        return map.TryGetValue(1, out var translation) && translation.Length > 0
            ? RestoreTranslation(stripped, translation, LineBreakLanguage(targetLanguageCode))
            : string.Empty;
    }

    /// <summary>
    /// Translates the next batch starting at <paramref name="index"/>, writing results into the
    /// rows, and returns the number of rows translated (always at least 1, or throws). On an
    /// invalid reply the batch is retried once, then halved - a model that cannot manage a full
    /// batch often still manages a smaller one.
    /// </summary>
    /// <param name="applyRowUpdate">Marshaller invoked around every write to the rows, or null -
    /// the Auto-translate window passes a UI-thread invoke for its grid-bound rows; batch convert
    /// and seconv pass null and the rows are written directly.</param>
    public async Task<int> TranslateBatchAsync(ObservableCollection<TranslateRow> rows, int index, string sourceLanguageCode, string targetLanguageCode, Action<Action>? applyRowUpdate, CancellationToken cancellationToken)
    {
        applyRowUpdate ??= action => action();
        // After a batch had to be cut, later batches start at the size that worked instead of
        // failing at the full size again every time; the governor grows back towards the setting.
        var batchSize = _batchSizeGovernor.Limit(Math.Clamp(Settings.BatchSize, 1, 50));
        var count = PreferredBatchCount(rows, index, batchSize);
        return await TranslateChunkAsync(rows, index, count, sourceLanguageCode, targetLanguageCode, applyRowUpdate, cancellationToken);
    }

    internal static int PreferredBatchCount(IReadOnlyList<TranslateRow> rows, int index, int batchSize)
    {
        var remaining = rows.Count - index;
        if (remaining <= batchSize || batchSize < 4)
        {
            return Math.Min(remaining, batchSize);
        }

        // Keep at least three quarters of the batch. Only adjust the initial request so
        // retries can still cut immediately before the line that failed.
        var minimum = batchSize - batchSize / 4;
        for (var count = batchSize; count >= minimum; count--)
        {
            var raw = rows[index + count - 1].Text;
            var text = StrippedLine.StripForTranslation(raw).Text;
            if (MergeAndSplitHelper.IsKeptUntranslated(raw) || MergeAndSplitHelper.HasNoDialogue(text))
            {
                // TranslateChunkAsync already stops before a skipped cue.
                return batchSize;
            }

            if (text.HasSentenceEnding())
            {
                return count;
            }
        }

        return batchSize;
    }

    private async Task<int> TranslateChunkAsync(ObservableCollection<TranslateRow> rows, int index, int count, string sourceLanguageCode, string targetLanguageCode, Action<Action> applyRowUpdate, CancellationToken cancellationToken)
    {
        // This path deliberately skips MergeAndSplitHelper (its merge/split heuristics would
        // break the alignment the reply schema guarantees), and with it the Formatting pass that
        // takes ASSA override blocks off every other engine's input. Strip them here instead:
        // they cost a lot of tokens, and small models "normalize" them into something that no
        // longer matches the source (#13927). Pure drawings strip to empty.
        // Whole-line "<i>...</i>" and "♪ ... ♪" come off too and go back on afterwards - local
        // models drop them often (#16869).
        var lines = new List<LlamaCppAdvancedProtocol.BatchLine>(count);
        var stripped = new StrippedLine[count];
        for (var i = 0; i < count; i++)
        {
            var row = rows[index + i];
            stripped[i] = StrippedLine.StripForTranslation(row.Text);
            if (MergeAndSplitHelper.IsKeptUntranslated(row.Text) || MergeAndSplitHelper.HasNoDialogue(stripped[i].Text))
            {
                // Keep model line numbers contiguous. The next batch starts with the skipped cue.
                if (i == 0)
                {
                    applyRowUpdate(() => row.TranslatedText = row.Text);
                    return 1;
                }

                count = i;
                break;
            }

            lines.Add(new LlamaCppAdvancedProtocol.BatchLine(i + 1, stripped[i].Text));
        }

        // Translation-tuned models (TranslateGemma) can echo history into a lone line's
        // translation, so the single-line case - including bisection retries - goes context-free.
        var whole = Settings.WholeSubtitleAsContext;
        var history = count > 1 ? CollectHistory(rows, index, Settings.HistoryPairs, skipMergedDialogue: Settings.KeepLineBreaks, wholeSubtitle: whole) : new List<LlamaCppAdvancedProtocol.HistoryPair>();
        var following = count > 1 ? CollectFollowing(rows, index + count, Settings.FollowingLines, whole) : new List<LlamaCppAdvancedProtocol.HistoryPair>();
        (history, following) = LimitContext(history, following, ContextBudget(Settings));
        var map = await TranslateLinesAsync(lines, history, sourceLanguageCode, targetLanguageCode, cancellationToken, following: following);

        // Two rows joined into one, the rest moved up and padded (Index-Translate 9B joined a
        // sentence split over two rows): split the joined translation back over its two rows and
        // move the others down, when the result passes every check below.
        if (count > 1 && IsComplete(map, lines))
        {
            map = TryRepairMergedRow(map, lines, history, rows, index, sourceLanguageCode, targetLanguageCode);
        }

        // A few lines handed back in the source language in an otherwise good batch are asked for
        // again one at a time; a batch where many came back that way is cut to end before the
        // first of them. A single line that still comes
        // back unchanged after the warmer retry is accepted - it may legitimately read the same in
        // both languages, and throwing would abort the whole translation.
        // Same for a reply where rows moved up by one and the freed row repeats an earlier
        // translation (#16555) or holds a placeholder like "..." (#16585); a lone line has no
        // neighbour to shift into. A lone line that is only longer than the runaway budget is
        // accepted too: correct Chinese-to-English translations are that long (#16885).
        var failure = IsComplete(map, lines)
            ? count == 1
                ? LlamaCppAdvancedProtocol.IsMalformedValue(lines[0].Text, map[lines[0].Number]) ? new BatchFailure(1, IsShift: false) : BatchFailure.None
                : FindFirstFailure(map, lines, history, sourceLanguageCode, targetLanguageCode)
            : new BatchFailure(FindFirstMissingLine(map, lines), IsShift: false);
        if (failure.Line < 0)
        {
            _batchSizeGovernor.OnSuccess();
            if (count > 1)
            {
                await RetranslateEchoedLinesAsync(map, lines, sourceLanguageCode, targetLanguageCode, cancellationToken);
                if (Settings.KeepLineBreaks)
                {
                    await RetranslateMergedDialogueAsync(map, lines, stripped, sourceLanguageCode, targetLanguageCode, cancellationToken);
                }
            }

            var lineBreakLanguage = LineBreakLanguage(targetLanguageCode);
            applyRowUpdate(() =>
            {
                for (var i = 0; i < count; i++)
                {
                    var translation = map[i + 1];
                    rows[index + i].TranslatedText = translation.Length > 0
                        ? RestoreTranslation(stripped[i], translation, lineBreakLanguage)
                        : rows[index + i].Text;
                }
            });

            return count;
        }

        if (count > 1)
        {
            // The model could not fill the full batch - translate a shorter chunk that ends before
            // the line that went wrong; the outer loop calls again for the rest (with the
            // successful chunk now part of the history).
            var nextCount = NextChunkCount(count, failure);
            // The run keeps at least half the failed size: a cut to a single bad first line says
            // little about how many lines the model can handle.
            _batchSizeGovernor.OnCut(Math.Max(nextCount, count / 2));
            return await TranslateChunkAsync(rows, index, nextCount, sourceLanguageCode, targetLanguageCode, applyRowUpdate, cancellationToken);
        }

        throw new HttpRequestException("No usable translation in " + Name + " reply" +
                                       (string.IsNullOrEmpty(Error) ? string.Empty : ": " + Error));
    }

    private string RestoreTranslation(StrippedLine source, string translation, string language)
    {
        return Settings.KeepLineBreaks
            ? TranslationLineBreaks.Restore(source, translation, Configuration.Settings.General.SubtitleLineMaximumLength, language)
            : source.Restore(translation);
    }

    /// <summary>
    /// The line breaker's language code for this engine's target "code", which is an English
    /// language name ("Danish", "Chinese (Simplified)"). The code picks the do-not-break-after
    /// list and the CJK rules; an unknown name gives "" (no list, as before).
    /// </summary>
    internal static string LineBreakLanguage(string targetLanguage)
    {
        var pair = ChatGptTranslate.ListLanguages().FirstOrDefault(p => string.Equals(p.Code, targetLanguage, StringComparison.OrdinalIgnoreCase));
        if (pair == null || string.IsNullOrEmpty(pair.TwoLetterIsoLanguageName))
        {
            return string.Empty;
        }

        // "zh-CN" -> "zh" (the CJK checks compare the bare code); Norwegian's list is nb_.
        var code = pair.TwoLetterIsoLanguageName.Split('-', '_')[0].ToLowerInvariant();
        return code == "no" ? "nb" : code;
    }

    /// <summary>
    /// Asks again, one line at a time and without context, for the few lines a usable batch
    /// handed back in the source language. The lone-line answer wins when it is a translation; if
    /// the line comes back unchanged again it is kept, as for any single line.
    /// </summary>
    private async Task RetranslateEchoedLinesAsync(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
    {
        foreach (var number in FindUntranslatedEchoes(map, lines, sourceLanguageCode, targetLanguageCode))
        {
            var translation = await TranslateAloneAsync(lines.First(l => l.Number == number), sourceLanguageCode, targetLanguageCode, cancellationToken);
            if (translation != null)
            {
                map[number] = translation;
            }
        }
    }

    /// <summary>
    /// Asks again, one line at a time and without context, for the dialogue cues a usable batch
    /// handed back with fewer lines than their source that the line-break repair cannot fix: a
    /// speaker left out, or a merged line too long to split (<see cref="RepairKeepsSpeakers"/>).
    /// The history can make a model keep merging for the rest of a file; asked alone, it mostly
    /// keeps the lines. The lone answer wins when it keeps them or the repair can split it;
    /// otherwise the batch's answer stays, as for any line that comes back the same way twice.
    /// </summary>
    private async Task RetranslateMergedDialogueAsync(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, StrippedLine[] stripped, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
    {
        var lineBreakLanguage = LineBreakLanguage(targetLanguageCode);
        foreach (var number in FindMergedDialogueLines(map, lines))
        {
            var line = lines.First(l => l.Number == number);
            var source = stripped[number - 1];
            if (RepairKeepsSpeakers(source, map[number], lineBreakLanguage))
            {
                continue; // written as two speakers' lines anyway - no request needed
            }

            var translation = await TranslateAloneAsync(line, sourceLanguageCode, targetLanguageCode, cancellationToken);
            if (translation != null &&
                RepairKeepsSpeakers(source, translation, lineBreakLanguage) &&
                !TranslationEchoGuard.IsUntranslatedEcho(line.Text, translation, sourceLanguageCode, targetLanguageCode))
            {
                map[number] = translation;
            }
        }
    }

    /// <summary>
    /// One request for a single line without context, or null when it fails or the answer is not
    /// usable - the batch itself was fine, so the caller keeps its answer for the line.
    /// </summary>
    private async Task<string?> TranslateAloneAsync(LlamaCppAdvancedProtocol.BatchLine line, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
    {
        Dictionary<int, string> single;
        try
        {
            // One request: the batch already had its warmer retry, and a line that comes back the
            // same way again is kept anyway - a second try only costs time (#16910).
            single = await TranslateLinesAsync(new List<LlamaCppAdvancedProtocol.BatchLine> { new(1, line.Text) }, new List<LlamaCppAdvancedProtocol.HistoryPair>(), sourceLanguageCode, targetLanguageCode, cancellationToken, maxAttempts: 1);
        }
        catch (HttpRequestException)
        {
            return null;
        }

        return single.TryGetValue(1, out var translation) && translation.Length > 0 && !LlamaCppAdvancedProtocol.IsMalformedValue(line.Text, translation)
            ? translation
            : null;
    }

    private async Task<Dictionary<int, string>> TranslateLinesAsync(List<LlamaCppAdvancedProtocol.BatchLine> lines, List<LlamaCppAdvancedProtocol.HistoryPair> history, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken, int maxAttempts = 2, List<LlamaCppAdvancedProtocol.HistoryPair>? following = null)
    {
        var client = _client ?? throw new InvalidOperationException("Initialize() not called");
        var url = GetApiUrl();
        client.ApiKey = GetApiKey();
        client.LlamaCppExtensions = UsesLlamaCppExtensions;

        // The "codes" this engine receives are English language names (ListLanguages puts the
        // name in TranslationPair.Code), which is what the prompt expects.
        var systemPrompt = LlamaCppAdvancedProtocol.BuildSystemPrompt(sourceLanguageCode, targetLanguageCode, Settings);
        var userContent = LlamaCppAdvancedProtocol.BuildUserContent(history, lines, following);
        var responseFormat = LlamaCppAdvancedProtocol.BuildResponseFormatJson(lines);

        // Generous output budget for the batch (a translation is roughly source-sized; the JSON
        // wrapper adds a little per line). Only a fallback: the user's MaxTokens setting wins in
        // the client. Without any cap a grammar-cornered model generates until the server context
        // fills (#13830) - with it, the runaway becomes an incomplete reply that the normal
        // retry/bisection path handles.
        var defaultMaxTokens = 200;
        foreach (var line in lines)
        {
            defaultMaxTokens += 32 + 2 * line.Text.Length;
        }

        var map = new Dictionary<int, string>();
        Dictionary<int, string>? echoedMap = null;
        for (var attempt = 0; attempt < maxAttempts && !cancellationToken.IsCancellationRequested; attempt++)
        {
            try
            {
                // The retry runs a little warmer: at a low temperature (0 for the translation-tuned
                // curated models) the same request against the same cached prompt mostly brings
                // back the same echo, shifted rows or truncated reply.
                var temperatureBump = attempt > 0 ? RetryTemperatureBump : 0;
                var reply = await client.ChatAsync(url, systemPrompt, userContent, responseFormat, cancellationToken, GetModel(), defaultMaxTokens, temperatureBump);
                map = LlamaCppAdvancedProtocol.ParseTranslations(reply);
                if (IsComplete(map, lines))
                {
                    // A few lines kept in the source language in an otherwise translated batch are
                    // usually right (call signs, names, titles: "Mission Day, Foxtrot.") - the caller
                    // asks for those lines on their own instead of throwing the batch away.
                    var echoedLines = FindUntranslatedEchoes(map, lines, sourceLanguageCode, targetLanguageCode);
                    var echoedLine = echoedLines.Count > 0 && !IsFewEchoes(echoedLines.Count, lines.Count) ? echoedLines[0] : -1;
                    if (echoedLine < 0)
                    {
                        // The model merged two rows and padded the end with a copy of an earlier
                        // translation, so every row in between holds its neighbour's text (#16555).
                        // Retried here, then the caller cuts the batch.
                        // The same merge can also leave a placeholder like "..." in the freed row (#16585).
                        var duplicatedLine = FindDuplicatedTranslation(map, lines, history);
                        var placeholderLine = duplicatedLine < 0 ? FindPlaceholderTranslation(map, lines, history) : -1;
                        if ((duplicatedLine < 0 && placeholderLine < 0) || (lines.Count == 1 && !LlamaCppAdvancedProtocol.IsMalformedValue(lines[0].Text, map[lines[0].Number])))
                        {
                            return map;
                        }

                        Error = duplicatedLine >= 0
                            ? "line " + duplicatedLine + " repeats an earlier translation (lines shifted): " + map[duplicatedLine]
                            : DescribePlaceholderLine(map, lines, history, placeholderLine);
                        continue;
                    }

                    // The model handed a line back in the source language (TranslateGemma 12B does
                    // this to most of a batch). Retried here, then the caller cuts the batch (a lone line is accepted).
                    echoedMap = map;
                    Error = "line " + echoedLine + " came back untranslated (" + sourceLanguageCode + " source instead of " + targetLanguageCode + "): " + map[echoedLine];
                    continue;
                }

                Error = DescribeUnusableReply(reply, client.ReplyFromReasoning, client.LastRequestDisabledThinking, client.ReplyRanOutWhileReasoning && !client.LlamaCppExtensions, client.LlamaCppExtensions);
            }
            catch (HttpRequestException)
            {
                Error = client.Error;
                if (attempt == maxAttempts - 1)
                {
                    throw;
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        // A complete (if echoed) reply beats an unusable retry - the caller decides about echoes.
        return echoedMap != null && !IsComplete(map, lines) ? echoedMap : map;
    }

    /// <summary>
    /// What goes after "No usable translation in ... reply": the reply itself, or why there was
    /// none - an empty reply used to leave the message bare, which made a server that streams
    /// the answer somewhere else impossible to tell from a model that answered badly (#15009).
    /// </summary>
    internal static string DescribeUnusableReply(string reply, bool fromReasoning, bool requestDisabledThinking = true, bool ranOutWhileReasoning = false, bool hasThinkingSwitch = true)
    {
        // What switches reasoning off on an endpoint without a thinking switch is the provider's.
        const string providerSwitch = "switch reasoning off or lower it with the extra request JSON (the field is the provider's, e.g. {\"reasoning\": {\"enabled\": false}})";

        // On such an endpoint: the larger reply budget was not enough either, or was not
        // accepted, or the user's own token cap is in the way.
        if (ranOutWhileReasoning)
        {
            return "the reply ran out of tokens, which the model spent on reasoning - " + providerSwitch + ", or raise max tokens" +
                   (string.IsNullOrWhiteSpace(reply) || fromReasoning ? string.Empty : ": " + reply);
        }

        if (string.IsNullOrWhiteSpace(reply))
        {
            return "the server returned an empty reply (no \"content\" and no \"reasoning_content\")";
        }

        if (!fromReasoning)
        {
            return reply;
        }

        // No "enable_thinking" goes to such an endpoint, so the advice below would promise a
        // request field that is never sent.
        if (!hasThinkingSwitch)
        {
            return "the server left \"content\" empty and answered in \"reasoning_content\" only - the model looks to be in thinking mode, " + providerSwitch + ": " + reply;
        }

        // Only claim the model ignored "enable_thinking" off when this request actually sent it -
        // the first reasoning-only reply is what switches it on for the following requests.
        return requestDisabledThinking
            ? "the server left \"content\" empty and answered in \"reasoning_content\" only - the model looks to be in thinking mode and kept thinking with \"enable_thinking\" off, turn thinking off on the server (e.g. \"--reasoning off\"): " + reply
            : "the server left \"content\" empty and answered in \"reasoning_content\" only - the model looks to be in thinking mode, the next requests ask it to skip thinking (\"enable_thinking\" off); if that does not help, turn thinking off on the server (e.g. \"--reasoning off\"): " + reply;
    }

    /// <summary>
    /// The rolling context: the last N already-translated rows before the batch, each source text
    /// once. A typeset sign is often hundreds of frames of the same text, and without the check
    /// those copies filled the whole history - TranslateGemma 4B, with nothing but eleven copies of
    /// an untranslated sign to go by, answered the next Danish batch in Norwegian. The nearest copy
    /// is kept, and the search goes further back for real lines, up to <see cref="HistoryScanFactor"/>
    /// rows per pair. With <paramref name="skipMergedDialogue"/>, a dialogue cue whose translation has
    /// fewer lines than its source (<see cref="IsMergedDialogue"/>) is left out: shown as an example,
    /// it teaches the model to merge the next one too.
    /// </summary>
    internal static List<LlamaCppAdvancedProtocol.HistoryPair> CollectHistory(IReadOnlyList<TranslateRow> rows, int index, int historyPairs, bool skipMergedDialogue = false, bool wholeSubtitle = false)
    {
        // Whole subtitle: every translated row before the batch; LimitContext trims it to the budget.
        var maxPairs = wholeSubtitle ? int.MaxValue : Math.Clamp(historyPairs, 0, 50);
        var history = new List<LlamaCppAdvancedProtocol.HistoryPair>(wholeSubtitle ? Math.Min(index, 1024) : maxPairs);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var oldest = wholeSubtitle ? 0 : Math.Max(0, index - maxPairs * HistoryScanFactor);
        for (var i = index - 1; i >= oldest && history.Count < maxPairs; i--)
        {
            if (string.IsNullOrEmpty(rows[i].TranslatedText))
            {
                continue;
            }

            // Same stripping as the batch itself: override blocks carry no context and would
            // otherwise fill the window twice per pair - once on each side (#13927).
            var source = StrippedLine.StripForTranslation(rows[i].Text).Text;
            var target = StrippedLine.StripForTranslation(rows[i].TranslatedText).Text;
            if (MergeAndSplitHelper.HasNoDialogue(source) || target.Length == 0)
            {
                continue; // a pure override/drawing line is no use as an example pair
            }

            if (skipMergedDialogue && IsMergedDialogue(source, target))
            {
                continue;
            }

            if (!seen.Add(source))
            {
                continue; // a repeat adds nothing the nearer copy did not
            }

            history.Add(new LlamaCppAdvancedProtocol.HistoryPair(source, target));
        }

        history.Reverse();
        return history;
    }

    /// <summary>How many rows back the history search may go per pair, past repeated lines.</summary>
    internal const int HistoryScanFactor = 10;

    /// <summary>
    /// The read-only look-ahead: up to N rows starting at <paramref name="start"/> (the first row
    /// after the batch), nearest first. The source text always goes in; the translation only when
    /// the row already has one (a re-run over a translated subtitle). Rows that strip to nothing
    /// and repeats of a source already taken are skipped, as in <see cref="CollectHistory"/>.
    /// </summary>
    internal static List<LlamaCppAdvancedProtocol.HistoryPair> CollectFollowing(IReadOnlyList<TranslateRow> rows, int start, int followingLines, bool wholeSubtitle = false)
    {
        var maxLines = wholeSubtitle ? int.MaxValue : Math.Clamp(followingLines, 0, 50);
        var following = new List<LlamaCppAdvancedProtocol.HistoryPair>(wholeSubtitle ? 64 : maxLines);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var last = wholeSubtitle ? rows.Count : Math.Min(rows.Count, start + maxLines * HistoryScanFactor);
        for (var i = Math.Max(0, start); i < last && following.Count < maxLines; i++)
        {
            var source = StrippedLine.StripForTranslation(rows[i].Text).Text;
            if (MergeAndSplitHelper.HasNoDialogue(source) || !seen.Add(source))
            {
                continue;
            }

            var target = string.IsNullOrEmpty(rows[i].TranslatedText)
                ? string.Empty
                : StrippedLine.StripForTranslation(rows[i].TranslatedText).Text;
            following.Add(new LlamaCppAdvancedProtocol.HistoryPair(source, target));
        }

        return following;
    }

    /// <summary>
    /// Keeps the context within <paramref name="maxCharacters"/> (source plus translation
    /// characters; 0 or less means no limit). Lines are taken nearest first, alternating between
    /// before and after the batch, so a tight limit keeps the lines closest to it on both sides.
    /// Each side stops at its first line that does not fit, so neither side gets a gap.
    /// <paramref name="history"/> is oldest first and <paramref name="following"/> nearest first,
    /// and the results keep those orders.
    /// </summary>
    /// <summary>
    /// The context character budget for a request: <see cref="SeLlamaCppAdvanced.MaxContextCharacters"/>
    /// when set. With "whole subtitle as context" on and no max set, half the server context size
    /// (counted as one character per token, which is safe for CJK text too) so the instructions,
    /// the batch and the reply still fit. Otherwise 0 (no limit - the line counts are the limit).
    /// </summary>
    internal static int ContextBudget(SeLlamaCppAdvanced settings)
    {
        if (settings.MaxContextCharacters > 0)
        {
            return settings.MaxContextCharacters;
        }

        return settings.WholeSubtitleAsContext
            ? Math.Max(1000, Math.Clamp(settings.ContextSize, 2048, 262144) / 2)
            : 0;
    }

    internal static (List<LlamaCppAdvancedProtocol.HistoryPair> History, List<LlamaCppAdvancedProtocol.HistoryPair> Following) LimitContext(
        List<LlamaCppAdvancedProtocol.HistoryPair> history, List<LlamaCppAdvancedProtocol.HistoryPair> following, int maxCharacters)
    {
        if (maxCharacters <= 0)
        {
            return (history, following);
        }

        var budget = maxCharacters;
        var keepBefore = 0;
        var keepAfter = 0;
        var beforeOpen = history.Count > 0;
        var afterOpen = following.Count > 0;
        while (beforeOpen || afterOpen)
        {
            if (beforeOpen)
            {
                var pair = history[history.Count - 1 - keepBefore];
                var size = pair.Source.Length + pair.Target.Length;
                if (size <= budget)
                {
                    budget -= size;
                    keepBefore++;
                    beforeOpen = keepBefore < history.Count;
                }
                else
                {
                    beforeOpen = false;
                }
            }

            if (afterOpen)
            {
                var pair = following[keepAfter];
                var size = pair.Source.Length + pair.Target.Length;
                if (size <= budget)
                {
                    budget -= size;
                    keepAfter++;
                    afterOpen = keepAfter < following.Count;
                }
                else
                {
                    afterOpen = false;
                }
            }
        }

        return (history.GetRange(history.Count - keepBefore, keepBefore), following.GetRange(0, keepAfter));
    }

    private const double RetryTemperatureBump = 0.3;

    /// <summary>
    /// The number of the first line whose translation is just its source text again (see
    /// <see cref="TranslationEchoGuard"/>), or -1 when there is none.
    /// </summary>
    internal static int FindUntranslatedEcho(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, string sourceLanguageCode, string targetLanguageCode)
    {
        foreach (var line in lines)
        {
            if (map.TryGetValue(line.Number, out var translation) &&
                TranslationEchoGuard.IsUntranslatedEcho(line.Text, translation, sourceLanguageCode, targetLanguageCode))
            {
                return line.Number;
            }
        }

        return -1;
    }

    /// <summary>The numbers of all lines whose translation is just their source text again.</summary>
    internal static List<int> FindUntranslatedEchoes(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, string sourceLanguageCode, string targetLanguageCode)
    {
        var result = new List<int>();
        foreach (var line in lines)
        {
            if (map.TryGetValue(line.Number, out var translation) &&
                TranslationEchoGuard.IsUntranslatedEcho(line.Text, translation, sourceLanguageCode, targetLanguageCode))
            {
                result.Add(line.Number);
            }
        }

        return result;
    }

    /// <summary>
    /// The numbers of the lines whose source is a dialogue cue and whose translation has fewer
    /// lines (<see cref="IsMergedDialogue"/>).
    /// </summary>
    internal static List<int> FindMergedDialogueLines(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines)
    {
        var result = new List<int>();
        foreach (var line in lines)
        {
            if (map.TryGetValue(line.Number, out var translation) && IsMergedDialogue(line.Text, translation))
            {
                result.Add(line.Number);
            }
        }

        return result;
    }

    /// <summary>
    /// True for a dialogue cue - every line starts with a speaker marker, see
    /// <see cref="DialogueMarkers.IsDialogue"/> - whose translation has fewer lines: two speakers
    /// on one line, or one left out. Only dialogue cues: a wrapped sentence a model puts on one line
    /// is a translation like any other.
    /// </summary>
    internal static bool IsMergedDialogue(string source, string translation)
    {
        return translation.Length > 0 &&
               DialogueMarkers.IsDialogue(source) &&
               translation.CountLines() < source.CountLines();
    }

    /// <summary>
    /// True when the restored dialogue translation has one speaker per
    /// line: every name kept and short enough for the break before the second one (#17259),
    /// dashes that add up, or a break the model wrote as a literal backslash-n. It runs
    /// <see cref="TranslationLineBreaks.Restore"/>, the same call that writes the row, so the two
    /// cannot drift apart: a cue wrapped in music notes or with an override tag in front is not
    /// repaired there, and is not here. A split by length that leaves a name inside a line does not
    /// count - it happens when no sentence end comes before the name - except in a script whose
    /// names cannot be counted (<see cref="DialogueMarkers.CanCountSpeakerNames"/>).
    /// </summary>
    internal static bool RepairKeepsSpeakers(StrippedLine source, string translation, string language)
    {
        var restored = TranslationLineBreaks.Restore(source, translation, Configuration.Settings.General.SubtitleLineMaximumLength, language);
        var lines = StrippedLine.StripForTranslation(restored).Text.SplitToLines().Select(l => HtmlUtil.RemoveHtmlTags(l, true).Trim().TrimStart('♪', '♫').TrimStart()).ToList();
        return lines.Count == source.Text.CountLines() &&
               (!DialogueMarkers.CanCountSpeakerNames(lines[0]) || lines.All(DialogueMarkers.StartsWithMarker));
    }

    /// <summary>
    /// True when so few lines of a multi-line batch came back in the source language that they
    /// are more likely names or call signs than a model that stopped translating (TranslateGemma
    /// 12B echoed most of a batch): at most one line in five, and at least one.
    /// </summary>
    internal static bool IsFewEchoes(int echoCount, int lineCount)
    {
        return lineCount > 1 && echoCount <= Math.Max(1, lineCount / 5);
    }

    /// <summary>
    /// The number of the first line whose translation repeats an earlier one - in the batch or in
    /// the history - for a different source text (see <see cref="TranslationShiftGuard"/>), or -1
    /// when there is none.
    /// </summary>
    internal static int FindDuplicatedTranslation(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, List<LlamaCppAdvancedProtocol.HistoryPair> history)
    {
        var sources = new List<string>(history.Count + lines.Count);
        var translations = new List<string>(history.Count + lines.Count);
        foreach (var pair in history)
        {
            sources.Add(pair.Source);
            translations.Add(pair.Target);
        }

        foreach (var line in lines)
        {
            sources.Add(line.Text);
            translations.Add(map.TryGetValue(line.Number, out var translation) ? translation : string.Empty);
        }

        var index = TranslationShiftGuard.FindDuplicatedTranslation(sources, translations, history.Count);
        return index < 0 ? -1 : lines[index - history.Count].Number;
    }

    /// <summary>
    /// The number of the first line whose source has text but whose translation is only a
    /// placeholder like "..." (see <see cref="TranslationShiftGuard.FindPlaceholderTranslation"/>)
    /// or no translation at all (<see cref="LlamaCppAdvancedProtocol.IsBrokenValue"/>), or -1 when
    /// there is none.
    /// </summary>
    internal static int FindPlaceholderTranslation(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, List<LlamaCppAdvancedProtocol.HistoryPair> history)
    {
        var sources = new List<string>(lines.Count);
        var translations = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            // The prompt's own example value, copied instead of a translation (Index-Nailong 9B
            // filled a whole 50-line batch with "<translation of line 1>", "<translation of line 2>"...
            // - each one different, so neither the duplicate nor the "..." check saw it), or a
            // value that swallowed the following lines' JSON and the model's own notes (#16856).
            // A value far longer than its source is judged against the expansion the batch itself
            // shows - a fixed budget failed correct Chinese files (#16885).
            if (map.TryGetValue(line.Number, out var value) &&
                LlamaCppAdvancedProtocol.IsBrokenValue(line.Text, value, MeasureExpansion(map, lines, history, line.Number)))
            {
                return line.Number;
            }

            sources.Add(line.Text);
            translations.Add(map.TryGetValue(line.Number, out var translation) ? translation : string.Empty);
        }

        var index = TranslationShiftGuard.FindPlaceholderTranslation(sources, translations);
        return index < 0 ? -1 : lines[index].Number;
    }

    /// <summary>
    /// The translation length per source character around line <paramref name="exceptNumber"/>:
    /// measured on the history pairs and the other lines of the same reply, never on the line
    /// itself. Null when there is too little to measure - a lone line, or a first batch of a few
    /// short lines - and then that line gets no length test.
    /// </summary>
    internal static double? MeasureExpansion(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, List<LlamaCppAdvancedProtocol.HistoryPair> history, int exceptNumber)
    {
        var pairs = new List<(string Source, string Translation)>(history.Count + lines.Count);
        foreach (var pair in history)
        {
            pairs.Add((pair.Source, pair.Target));
        }

        foreach (var line in lines)
        {
            if (line.Number != exceptNumber && map.TryGetValue(line.Number, out var translation))
            {
                pairs.Add((line.Text, translation));
            }
        }

        return LlamaCppAdvancedProtocol.MeasureExpansion(pairs);
    }

    /// <summary>
    /// What <see cref="FindPlaceholderTranslation"/> objected to on a line: a value that is no
    /// translation, one far longer than its source, or the "..." of a shifted batch - three
    /// different things, which the single "has no text ... (lines shifted)" message hid (#16885).
    /// </summary>
    private static string DescribePlaceholderLine(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, List<LlamaCppAdvancedProtocol.HistoryPair> history, int number)
    {
        var source = lines.First(l => l.Number == number).Text;
        var value = map[number];
        if (LlamaCppAdvancedProtocol.IsMalformedValue(source, value))
        {
            return "line " + number + " is not a translation (the prompt's example or the next lines' JSON): " + value;
        }

        if (LlamaCppAdvancedProtocol.IsBrokenValue(source, value, MeasureExpansion(map, lines, history, number)))
        {
            return "line " + number + " is far longer than its source: " + value;
        }

        return "line " + number + " has no text, only \"" + value + "\" (lines shifted)";
    }

    /// <summary>
    /// Where a complete batch reply went wrong: <see cref="Line"/> is the 1-based number of the
    /// first bad line (-1 when the reply is usable). <see cref="IsShift"/> marks merged/shifted
    /// rows, where the merge itself happened somewhere <i>before</i> the reported line.
    /// </summary>
    internal readonly record struct BatchFailure(int Line, bool IsShift)
    {
        public static BatchFailure None => new(-1, false);
    }

    /// <summary>The first problem in a complete multi-line reply: an echo, a duplicate or a placeholder.</summary>
    internal static BatchFailure FindFirstFailure(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, List<LlamaCppAdvancedProtocol.HistoryPair> history, string sourceLanguageCode, string targetLanguageCode)
    {
        var failure = BatchFailure.None;
        var echoes = FindUntranslatedEchoes(map, lines, sourceLanguageCode, targetLanguageCode);
        if (echoes.Count > 0 && !IsFewEchoes(echoes.Count, lines.Count))
        {
            failure = new BatchFailure(echoes[0], false);
        }

        var shift = FindDuplicatedTranslation(map, lines, history);
        if (shift < 0)
        {
            shift = FindPlaceholderTranslation(map, lines, history);
        }

        if (shift >= 0 && (failure.Line < 0 || shift < failure.Line))
        {
            failure = new BatchFailure(shift, true);
        }

        // A merge whose padding is too short to show up above: the length check names the merged
        // row itself, so the retry can end right before it.
        var merged = FindLengthShift(map, lines);
        if (merged >= 0 && (failure.Line < 0 || merged < failure.Line))
        {
            failure = new BatchFailure(merged, false);
        }

        return failure;
    }

    /// <summary>
    /// <paramref name="map"/> with a merged row (see <see cref="TranslationShiftGuard.FindLengthShift"/>)
    /// split back over its two rows, the rows after it moved down by one and the padding row
    /// dropped - or <paramref name="map"/> itself when there is no merge, or the repaired reply
    /// still fails a check.
    /// </summary>
    internal static Dictionary<int, string> TryRepairMergedRow(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines, List<LlamaCppAdvancedProtocol.HistoryPair> history, IReadOnlyList<TranslateRow> rows, int index, string sourceLanguageCode, string targetLanguageCode)
    {
        var sources = lines.Select(l => l.Text).ToList();
        var translations = lines.Select(l => map.TryGetValue(l.Number, out var t) ? t : string.Empty).ToList();
        var merged = TranslationShiftGuard.FindLengthShift(sources, translations);
        if (merged < 0)
        {
            return map;
        }

        var padding = TranslationShiftGuard.FindPaddingIndex(sources, translations, merged);
        if (padding < 0)
        {
            return map;
        }

        var language = Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(targetLanguageCode);
        var parts = MergeAndSplitHelper.SplitTranslationInTwo(translations[merged], rows[index + merged], rows[index + merged + 1], string.IsNullOrEmpty(language) ? "en" : language);
        if (parts == null)
        {
            return map;
        }

        var repaired = new List<string>(translations);
        repaired[merged] = parts[0];
        repaired[merged + 1] = parts[1];
        for (var j = merged + 1; j < padding; j++)
        {
            repaired[j + 1] = translations[j];
        }

        var repairedMap = new Dictionary<int, string>(map);
        for (var i = 0; i < lines.Count; i++)
        {
            repairedMap[lines[i].Number] = repaired[i];
        }

        return FindFirstFailure(repairedMap, lines, history, sourceLanguageCode, targetLanguageCode).Line < 0
            ? repairedMap
            : map;
    }

    /// <summary>
    /// The number of the line whose translation also holds the next line's (see
    /// <see cref="TranslationShiftGuard.FindLengthShift"/>), or -1 when there is none.
    /// </summary>
    internal static int FindLengthShift(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines)
    {
        var sources = new List<string>(lines.Count);
        var translations = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            sources.Add(line.Text);
            translations.Add(map.TryGetValue(line.Number, out var translation) ? translation : string.Empty);
        }

        var index = TranslationShiftGuard.FindLengthShift(sources, translations);
        return index < 0 ? -1 : lines[index].Number;
    }

    /// <summary>
    /// The first line number missing from the reply or left empty for a non-empty source; 0 when
    /// the reply held no lines at all (unparseable, a stall), so there is no position to cut at.
    /// </summary>
    internal static int FindFirstMissingLine(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines)
    {
        if (map.Count == 0)
        {
            return 0;
        }

        foreach (var line in lines)
        {
            if (!map.TryGetValue(line.Number, out var translation) ||
                (translation.Length == 0 && !string.IsNullOrWhiteSpace(line.Text)))
            {
                return line.Number;
            }
        }

        return 0;
    }

    /// <summary>
    /// The size of the next, shorter attempt after a failed batch of <paramref name="count"/>
    /// lines: it ends right before the bad line, so a slip near the end of a long batch no longer
    /// throws away half of it. A shift is only noticed where the padding shows up, after the
    /// merged row, so it is cut at least in half too - otherwise the retry would include the same
    /// merge and shrink one line at a time. A bad first line is retried on its own; an unusable
    /// reply with no position (line 0) falls back to halving. Always at least 1 and below
    /// <paramref name="count"/>.
    /// </summary>
    internal static int NextChunkCount(int count, BatchFailure failure)
    {
        var beforeBadLine = failure.Line switch
        {
            > 1 => failure.Line - 1,
            1 => 1,
            _ => count / 2,
        };
        var next = failure.IsShift ? Math.Min(beforeBadLine, count / 2) : beforeBadLine;
        return Math.Clamp(next, 1, Math.Max(1, count - 1));
    }

    /// <summary>Every requested line number must be present, and non-empty for non-empty sources.</summary>
    private static bool IsComplete(Dictionary<int, string> map, List<LlamaCppAdvancedProtocol.BatchLine> lines)
    {
        foreach (var line in lines)
        {
            if (!map.TryGetValue(line.Number, out var translation))
            {
                return false;
            }

            if (translation.Length == 0 && !string.IsNullOrWhiteSpace(line.Text) && lines.Count > 1)
            {
                return false;
            }
        }

        return true;
    }

    public void Dispose()
    {
        _client?.Dispose();
    }
}
