using System.Collections.ObjectModel;
using System.Net;
using System.Text;
using System.Text.Json;
using LibUiLogicTests.AutoTranslate;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace LibUiLogicTests.Translate;

/// <summary>
/// A two-speaker cue that a model hands back with fewer lines - both speakers on one line, or one
/// left out - is asked for again on its own, and kept out of the history the next batches see.
/// </summary>
public class AdvancedTranslatorDialogueLinesTests
{
    private static readonly string Dialogue = "探长：你昨晚在哪里？" + Environment.NewLine + "埃里克：我在办公室待到很晚。";
    private const string Merged = "Inspector: Where were you last night? Erik: I stayed at the office until late.";
    private const string Kept = "Inspector: Where were you last night?\nErik: I stayed at the office until late.";
    private const string Dropped = "Inspector: Where were you last night?";

    // Both names kept, the first part 68 characters: the break before "Erik:" would leave a line over the maximum.
    private const string MergedLong = "Inspector: Where exactly were you last night, and who was with you? Erik: I stayed at the office until late.";
    private const string KeptLong = "Inspector: Where exactly were you last night, and who was with you?\nErik: I stayed at the office until late.";

    [Fact]
    public async Task MergedDialogueCue_TheRepairSplits_IsNotAskedAgain()
    {
        var rows = TwoRows();

        // Both names kept and short enough: written as two lines by the break before "Erik:".
        var (translated, requests) = await TranslateAsync(rows, batchValue: Merged, loneValue: Dropped);

        Assert.Equal(2, translated);
        Assert.Equal(1, requests);
        Assert.Equal(Kept.ReplaceLineEndings(), rows[0].TranslatedText);
        Assert.Equal("What time?", rows[1].TranslatedText);
    }

    [Fact]
    public async Task MergedDialogueCue_TooLongToSplit_IsAskedAgainAlone_AndTheLoneAnswerWins()
    {
        var rows = TwoRows();

        var (_, requests) = await TranslateAsync(rows, batchValue: MergedLong, loneValue: KeptLong);

        Assert.Equal(2, requests);
        Assert.Equal(KeptLong.ReplaceLineEndings(), rows[0].TranslatedText);
    }

    [Fact]
    public async Task MergedDialogueCue_SplitByLengthInsideALine_IsAskedAgain()
    {
        var rows = TwoRows();

        // No sentence end before "Erik:", so the repair can only split by length - inside Erik's line.
        var (_, requests) = await TranslateAsync(rows, batchValue: "Inspector: Where were you Erik: I stayed at the office until very late", loneValue: Kept);

        Assert.Equal(2, requests);
        Assert.Equal(Kept.ReplaceLineEndings(), rows[0].TranslatedText);
    }

    [Fact]
    public async Task WithoutKeepLineBreaks_TheBatchAnswerIsKept()
    {
        var rows = TwoRows();

        var (_, requests) = await TranslateAsync(rows, batchValue: Merged, loneValue: Kept, keepLineBreaks: false);

        Assert.Equal(1, requests);
        Assert.Equal(Merged, rows[0].TranslatedText);
    }

    [Fact]
    public async Task DroppedSpeaker_StaysOneLine_WhenTheLoneAnswerDropsItToo()
    {
        var rows = TwoRows();

        var (_, requests) = await TranslateAsync(rows, batchValue: Dropped, loneValue: Dropped);

        // Asked once more; then left as the model sent it, not broken by length into two lines
        // that look like both speakers.
        Assert.Equal(2, requests);
        Assert.Equal(Dropped, rows[0].TranslatedText);
    }

    [Fact]
    public async Task DroppedSpeaker_TheLoneAnswerThatOnlyWrapsTheFirstSpeakerIsRejected()
    {
        var rows = TwoRows();
        var (_, requests) = await TranslateAsync(rows, batchValue: Dropped, loneValue: Dropped + "\nCan anyone confirm that?");

        Assert.Equal(2, requests);
        Assert.Equal(Dropped, rows[0].TranslatedText);
    }

    [Fact]
    public async Task LoneDialogueLine_IsNotAskedAgain()
    {
        var rows = new ObservableCollection<TranslateRow> { new() { Text = Dialogue } };

        // A batch of one is already a single-line request, answered here with the lone value.
        var (translated, requests) = await TranslateAsync(rows, batchValue: Kept, loneValue: Dropped, batchSize: 1);

        Assert.Equal(1, translated);
        Assert.Equal(1, requests);
        Assert.Equal(Dropped, rows[0].TranslatedText);
    }

    [Fact]
    public void History_LeavesOutAMergedDialogueCue_ButNotAWrappedSentence()
    {
        var rows = new List<TranslateRow>
        {
            new() { Text = Dialogue, TranslatedText = Merged },
            new() { Text = "实验室的报告今天早上到了，" + Environment.NewLine + "结果跟我想的一样。", TranslatedText = "The lab report arrived this morning, and the results matched what I expected." },
            new() { Text = "探长：有人能证明吗？" + Environment.NewLine + "埃里克：保安看见我离开的。", TranslatedText = "Inspector: Can anyone prove it?" + Environment.NewLine + "Erik: The security guard saw me leave." },
            new() { Text = "几点？" },
        };

        var kept = AdvancedTranslatorBase.CollectHistory(rows, 3, historyPairs: 12, skipMergedDialogue: true).Select(p => p.Target).ToList();
        var all = AdvancedTranslatorBase.CollectHistory(rows, 3, historyPairs: 12).Select(p => p.Target).ToList();

        Assert.Equal(2, kept.Count);
        Assert.DoesNotContain(Merged, kept);
        Assert.Equal(3, all.Count);
    }

    [Fact]
    public async Task DroppedSpeaker_TheLoneAnswerTheRepairCanSplit_Wins()
    {
        var rows = TwoRows();

        // The batch left Erik out; asked alone, the model keeps both names on one line, short
        // enough for the break before "Erik:".
        var (_, requests) = await TranslateAsync(rows, batchValue: Dropped, loneValue: Merged);

        Assert.Equal(2, requests);
        Assert.Equal(Kept.ReplaceLineEndings(), rows[0].TranslatedText);
    }

    [Fact]
    public async Task LiteralBackslashN_IsWrittenAsALineBreak_WithoutAskingAgain()
    {
        var rows = TwoRows();

        var (_, requests) = await TranslateAsync(rows, batchValue: "Inspector: Where were you last night?\\nErik: I stayed at the office until late.", loneValue: Dropped);

        Assert.Equal(1, requests);
        Assert.Equal(Kept.ReplaceLineEndings(), rows[0].TranslatedText);
    }

    [Fact]
    public async Task OverrideTagInFront_TheRowIsNotRepaired_SoTheCueIsAskedAgain()
    {
        // The repair leaves a cue with an override tag in front as the model sent it, so asking
        // again is the only way to get the speakers on their own lines.
        var rows = TwoRows();
        rows[0].Text = "{\\an8}" + Dialogue;

        var (_, requests) = await TranslateAsync(rows, batchValue: Merged, loneValue: Kept);

        Assert.Equal(2, requests);
        Assert.Equal("{\\an8}" + Kept.ReplaceLineEndings(), rows[0].TranslatedText);
    }

    [Fact]
    public async Task ArabicReply_KeepingBothNames_IsSplitByLength_WithoutAskingAgain()
    {
        // Arabic names have no capitals, so the names cannot be counted: the reply is broken by
        // length as before this change, and nothing is asked again.
        var rows = TwoRows();

        var (_, requests) = await TranslateAsync(rows, batchValue: "المحقق: أين كنت الليلة الماضية؟ إريك: بقيت في المكتب حتى وقت متأخر.", loneValue: Dropped, targetLanguage: "Arabic");

        Assert.Equal(1, requests);
        Assert.Equal(2, rows[0].TranslatedText.CountLines());
    }

    private static ObservableCollection<TranslateRow> TwoRows() => new()
    {
        new() { Text = Dialogue },
        new() { Text = "几点？" },
    };

    /// <summary>
    /// Runs one batch against a fake server that answers a request for several lines with
    /// <paramref name="batchValue"/> for line 1 and "What time?" for line 2, and a request for a
    /// single line with <paramref name="loneValue"/>.
    /// </summary>
    private static async Task<(int Translated, int Requests)> TranslateAsync(ObservableCollection<TranslateRow> rows, string batchValue, string loneValue, bool keepLineBreaks = true, int batchSize = 10, string targetLanguage = "English")
    {
        var requests = 0;
        var (listener, url) = LlamaCppTranslateEchoTests.StartListener();
        using (listener)
        {
            using var stop = new CancellationTokenSource();
            var serverTask = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = await listener.GetContextAsync().WaitAsync(stop.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }

                    Interlocked.Increment(ref requests);
                    string body;
                    using (var reader = new StreamReader(context.Request.InputStream))
                    {
                        body = await reader.ReadToEndAsync();
                    }

                    var reply = CountRequestedLines(body) == 1
                        ? JsonSerializer.Serialize(new Dictionary<string, string> { ["1"] = loneValue })
                        : JsonSerializer.Serialize(new Dictionary<string, string> { ["1"] = batchValue, ["2"] = "What time?" });
                    var chunk = "{\"id\":\"chatcmpl-1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"finish_reason\":\"stop\"," +
                                "\"delta\":{\"role\":\"assistant\",\"content\":" + JsonSerializer.Serialize(reply) + "}}]}";
                    var bytes = Encoding.UTF8.GetBytes("data: " + chunk + "\n\ndata: [DONE]\n\n");
                    context.Response.StatusCode = 200;
                    context.Response.ContentType = "text/event-stream";
                    await context.Response.OutputStream.WriteAsync(bytes);
                    context.Response.Close();
                }
            });

            try
            {
                using var translator = new FakeServerTranslator(url + "v1/chat/completions");
                translator.Settings = new SeLlamaCppAdvanced { BatchSize = batchSize, HistoryPairs = 0, KeepLineBreaks = keepLineBreaks };
                translator.Initialize();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var translated = await translator.TranslateBatchAsync(rows, 0, "Chinese", targetLanguage, null, timeout.Token);
                return (translated, requests);
            }
            finally
            {
                stop.Cancel();
                await serverTask;
            }
        }
    }

    /// <summary>The number of lines in the request's user message (its "lines" array).</summary>
    private static int CountRequestedLines(string body)
    {
        using var request = JsonDocument.Parse(body);
        var messages = request.RootElement.GetProperty("messages");
        var userContent = messages[messages.GetArrayLength() - 1].GetProperty("content").GetString()!;
        using var content = JsonDocument.Parse(userContent);
        return content.RootElement.GetProperty("lines").GetArrayLength();
    }

    private sealed class FakeServerTranslator(string apiUrl) : AdvancedTranslatorBase
    {
        public override string Name => "Fake";
        public override string Url => string.Empty;
        protected override string GetApiUrl() => apiUrl;
    }
}
