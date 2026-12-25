using System.Collections.ObjectModel;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.Translate;

namespace LibUiLogicTests.Translate;

public class DoAutoTranslateTests
{
    private sealed class FakeTranslator : IAutoTranslator
    {
        public List<string> ReceivedTexts { get; } = new();
        public Func<string, string> Translation { get; set; } = text => "X" + text;

        public string Name => "FakeTranslator";
        public string Url => "https://example.com";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        public void Initialize()
        {
        }

        public List<TranslationPair> GetSupportedSourceLanguages() => new() { new TranslationPair("English", "en") };

        public List<TranslationPair> GetSupportedTargetLanguages() => new() { new TranslationPair("Danish", "da") };

        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            ReceivedTexts.Add(text);
            return Task.FromResult(Translation(text));
        }
    }

    /// <summary>
    /// Stands in for the "advanced" local-LLM engines: translates whole batches itself and must
    /// never see the plain per-line <see cref="IAutoTranslator.Translate"/> call.
    /// </summary>
    private sealed class FakeBatchTranslator : IAutoTranslator, IBatchContextTranslator
    {
        public int BatchSize { get; set; } = 4;
        public List<int> BatchStartIndexes { get; } = new();

        public string Name => "FakeBatchTranslator";
        public string Url => "https://example.com";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        public void Initialize()
        {
        }

        public List<TranslationPair> GetSupportedSourceLanguages() => new() { new TranslationPair("English", "en") };

        public List<TranslationPair> GetSupportedTargetLanguages() => new() { new TranslationPair("Danish", "da") };

        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("The per-line path must not be used for a batch-context engine");
        }

        public Task<int> TranslateBatchAsync(ObservableCollection<TranslateRow> rows, int index, string sourceLanguageCode, string targetLanguageCode, Action<Action>? applyRowUpdate, CancellationToken cancellationToken)
        {
            BatchStartIndexes.Add(index);
            var count = Math.Min(BatchSize, rows.Count - index);
            for (var i = 0; i < count; i++)
            {
                rows[index + i].TranslatedText = "X" + rows[index + i].Text;
            }

            return Task.FromResult(count);
        }
    }

    private static Subtitle MakeSubtitle(int lineCount)
    {
        var subtitle = new Subtitle();
        for (var i = 0; i < lineCount; i++)
        {
            subtitle.Paragraphs.Add(new Paragraph($"This is line number {i}.", i * 2000, i * 2000 + 1500));
        }

        subtitle.Renumber();
        return subtitle;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NonSpeechCues_DoNotStallTranslation(bool separate)
    {
        var subtitle = MakeSubtitle(4);
        subtitle.Paragraphs[0].Text = "<i>...</i>";
        subtitle.Paragraphs[1].Text = "♪";
        subtitle.Paragraphs[2].Text = "—";
        var translator = new FakeTranslator
        {
            Translation = text => text == "This is line number 3." ? "Dette er linje 3." : string.Empty,
        };

        var rows = await new DoAutoTranslate { TranslateEachLineSeparately = separate }.DoTranslate(
            subtitle, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            translator, TestContext.Current.CancellationToken);

        Assert.Equal("This is line number 3.", Assert.Single(translator.ReceivedTexts));
        Assert.Equal("<i>...</i>", rows[0].TranslatedText);
        Assert.Equal("♪", rows[1].TranslatedText);
        Assert.Equal("—", rows[2].TranslatedText);
        Assert.Equal("Dette er linje 3.", rows[3].TranslatedText);
    }

    [Theory]
    [InlineData("<i>...</i>")]
    [InlineData(@" {\p1}m 0 0 l 100 0{\p0}")]
    [InlineData("🎬")]
    [InlineData("&hellip;")]
    [InlineData("<i>&#8230;</i>")]
    [InlineData("&nbsp;")]
    [InlineData("&#x1F3AC;")]
    public async Task MergedMode_KeepsSymbolsBetweenDialogueOutOfRequests(string cue)
    {
        var subtitle = MakeSubtitle(3);
        subtitle.Paragraphs[1].Text = cue;
        var translator = new FakeTranslator();

        var rows = await new DoAutoTranslate().DoTranslate(
            subtitle, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            translator, TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "This is line number 0.", "This is line number 2." }, translator.ReceivedTexts);
        Assert.Equal(cue, rows[1].TranslatedText);
        Assert.Equal("XThis is line number 2.", rows[2].TranslatedText);
    }

    [Theory]
    [InlineData("Hello&hellip;")]
    [InlineData("&#x41;")]
    public async Task DialogueWithEntities_IsSentVerbatim(string cue)
    {
        var subtitle = MakeSubtitle(1);
        subtitle.Paragraphs[0].Text = cue;
        var translator = new FakeTranslator();

        await new DoAutoTranslate { TranslateEachLineSeparately = true }.DoTranslate(
            subtitle, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            translator, TestContext.Current.CancellationToken);

        Assert.Equal(cue, Assert.Single(translator.ReceivedTexts));
    }

    [Fact]
    public async Task TranslateEachLineSeparately_StaysSingleLine_ForWholeRun()
    {
        var translator = new FakeTranslator();
        var doAutoTranslate = new DoAutoTranslate { TranslateEachLineSeparately = true };
        const int lineCount = 12; // more than the 8 successes that used to flip merged mode back on

        var rows = await doAutoTranslate.DoTranslate(
            MakeSubtitle(lineCount),
            new TranslationPair("English", "en"),
            new TranslationPair("Danish", "da"),
            translator,
            CancellationToken.None);

        Assert.Equal(lineCount, rows.Count);
        Assert.All(rows, row => Assert.False(string.IsNullOrEmpty(row.TranslatedText)));

        // Every request must contain exactly one subtitle line - no merged batches.
        Assert.Equal(lineCount, translator.ReceivedTexts.Count);
        for (var i = 0; i < lineCount; i++)
        {
            Assert.Equal($"This is line number {i}.", translator.ReceivedTexts[i]);
        }
    }

    [Fact]
    public async Task MergedMode_TranslatesAllLines()
    {
        var translator = new FakeTranslator { Translation = text => text };
        var doAutoTranslate = new DoAutoTranslate();
        const int lineCount = 10;

        var rows = await doAutoTranslate.DoTranslate(
            MakeSubtitle(lineCount),
            new TranslationPair("English", "en"),
            new TranslationPair("Danish", "da"),
            translator,
            CancellationToken.None);

        Assert.Equal(lineCount, rows.Count);
        Assert.All(rows, row => Assert.False(string.IsNullOrEmpty(row.TranslatedText)));
    }

    [Fact]
    public async Task BatchContextTranslator_DrivesItsOwnBatchLoop()
    {
        var translator = new FakeBatchTranslator { BatchSize = 4 };
        // Single-line mode is a merge/split setting; the batch engine guarantees line alignment
        // on its own and keeps batching regardless (same as the Auto-translate window).
        var doAutoTranslate = new DoAutoTranslate { TranslateEachLineSeparately = true };
        const int lineCount = 10;

        var rows = await doAutoTranslate.DoTranslate(
            MakeSubtitle(lineCount),
            new TranslationPair("English", "en"),
            new TranslationPair("Danish", "da"),
            translator,
            CancellationToken.None);

        Assert.Equal(lineCount, rows.Count);
        Assert.All(rows, row => Assert.StartsWith("X", row.TranslatedText));

        // 4 + 4 + 2 - the last batch is trimmed to what is left, and no line is sent twice.
        Assert.Equal(new List<int> { 0, 4, 8 }, translator.BatchStartIndexes);
    }

    [Fact]
    public async Task EmptyTranslations_TerminateInsteadOfLoopingForever()
    {
        // An engine that always returns nothing must not make the loop retry the
        // same line forever. Termination may be a normal completion (empty results
        // are applied in single-line mode) or the loop's zero-progress exception -
        // either is fine; only spinning forever is a bug.
        var translator = new FakeTranslator { Translation = _ => string.Empty };
        var doAutoTranslate = new DoAutoTranslate();

        var task = doAutoTranslate.DoTranslate(
            MakeSubtitle(5),
            new TranslationPair("English", "en"),
            new TranslationPair("Danish", "da"),
            translator,
            CancellationToken.None);

        var completed = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        Assert.Same(task, completed);

        if (task.IsCompletedSuccessfully)
        {
            var rows = await task;
            Assert.Equal(5, rows.Count);
        }
    }

    [Fact]
    public async Task LineRejectedEveryTime_FailsWithTheEnginesReason()
    {
        // llama.cpp reports a reply that echoed the source as no translation, with the reason in
        // Error - seconv only shows the exception message, so the reason has to be in it.
        var translator = new FakeTranslator();
        translator.Translation = _ =>
        {
            translator.Error = "The model returned the English source text untranslated";
            return string.Empty;
        };
        var doAutoTranslate = new DoAutoTranslate();

        var exception = await Assert.ThrowsAsync<Exception>(() => doAutoTranslate.DoTranslate(
            MakeSubtitle(3),
            new TranslationPair("English", "en"),
            new TranslationPair("Danish", "da"),
            translator,
            CancellationToken.None));

        Assert.Contains("returned no translation for line 1", exception.Message);
        Assert.Contains("untranslated", exception.Message);
    }

    [Fact]
    public async Task MergedRequestRejected_FallsBackToSingleLines()
    {
        // TranslateGemma 12B echoes merged blocks but translates the same lines one at a time:
        // a rejected merged request must end with every line translated, not with an error.
        var translator = new FakeTranslator { Translation = text => text.Contains('\n') ? string.Empty : "X" + text };
        var doAutoTranslate = new DoAutoTranslate();
        const int lineCount = 6;

        var rows = await doAutoTranslate.DoTranslate(
            MakeSubtitle(lineCount),
            new TranslationPair("English", "en"),
            new TranslationPair("Danish", "da"),
            translator,
            CancellationToken.None);

        Assert.Equal(lineCount, rows.Count);
        Assert.All(rows, row => Assert.StartsWith("X", row.TranslatedText));
    }
}
