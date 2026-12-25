using System.Collections.ObjectModel;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.Translate;

namespace LibUiLogicTests.Translate;

public class MergeAndSplitHelperTests
{
    private sealed class FixedResultTranslator : IAutoTranslator
    {
        public string Result { get; set; } = string.Empty;

        public string Name => "FixedResultTranslator";
        public string Url => "https://example.com";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        public void Initialize()
        {
        }

        public List<TranslationPair> GetSupportedSourceLanguages() => new() { new TranslationPair("Chinese", "zh"), new TranslationPair("English", "en") };

        public List<TranslationPair> GetSupportedTargetLanguages() => new() { new TranslationPair("English", "en"), new TranslationPair("Danish", "da") };

        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken) => Task.FromResult(Result);
    }

    private sealed class RecordingChatGptTranslator : ChatGptTranslate, IAutoTranslator
    {
        public string? Request { get; private set; }

        Task<string> IAutoTranslator.Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            Request = text;
            return Task.FromResult("A gata da Sra. French sumiu.");
        }
    }

    [Fact]
    public async Task ChatGptSingleCueMode_TranslatesOneCuePerRequest()
    {
        var rows = MakeRows("Mrs. French's cat is missing.", "The signs are posted all over town.");
        using var translator = new RecordingChatGptTranslator();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Portuguese", "pt-BR"),
            0,
            translator,
            forceSingleLineMode: true,
            CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal("Mrs. French's cat is missing.", translator.Request);
        Assert.Contains("French sumiu.", rows[0].TranslatedText);
        Assert.True(string.IsNullOrEmpty(rows[1].TranslatedText));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChatGptSkipsBlankCueWithoutSendingIt(bool forceSingleLineMode)
    {
        var rows = MakeRows("", "The signs are posted all over town.");
        using var translator = new RecordingChatGptTranslator();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Portuguese", "pt-BR"),
            0,
            translator,
            forceSingleLineMode,
            CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Null(translator.Request);
        Assert.Empty(rows[0].TranslatedText);
        Assert.True(string.IsNullOrEmpty(rows[1].TranslatedText));
    }

    private sealed class RecordingTranslator : IAutoTranslator
    {
        public string Reply { get; set; } = string.Empty;
        public List<string> Requests { get; } = new();

        public string Name => "RecordingTranslator";
        public string Url => "https://example.com";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        public void Initialize()
        {
        }

        public List<TranslationPair> GetSupportedSourceLanguages() => new() { new TranslationPair("English", "en") };

        public List<TranslationPair> GetSupportedTargetLanguages() => new() { new TranslationPair("Bosnian", "bs") };

        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            Requests.Add(text);
            return Task.FromResult(Reply);
        }
    }

    private sealed class RecordingGoogleTranslator : GoogleTranslateV1, IAutoTranslator
    {
        public int RequestBudget { get; init; } = 1500;
        int IAutoTranslator.MaxCharacters => RequestBudget;
        public List<string> Requests { get; } = new();

        Task<string> IAutoTranslator.Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            Requests.Add(text);
            return Task.FromResult(text.Replace("The station", "Stationen").Replace("The train", "Toget").Replace("The door", "Døren"));
        }
    }

    [Fact]
    public async Task GoogleV1_RepeatedFontWrappersStayOutOfMergedSentence_Issue17860()
    {
        const string yellow = "<font color=\"yellow\">";
        var rows = MakeRows(
            $"{yellow}The station</font>\n{yellow}is very close,</font>",
            $"{yellow}but the train is late.</font>");
        using var translator = new RecordingGoogleTranslator();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, false, CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal("The station is very close, but the train is late.", Assert.Single(translator.Requests));
        Assert.StartsWith(yellow + "Stationen", rows[0].TranslatedText);
        Assert.All(rows, row => Assert.Matches(@"^<font color=""yellow"">[^<>]+</font>$", row.TranslatedText));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DifferentSpeakerColorsStayOnTheirOwnLines_Issue17860(bool single)
    {
        var rows = MakeRows("Before.",
            "<font color='yellow'><i>The train</i></font>\n<font color='green'>The door.</font>", "After.");
        using var translator = new RecordingGoogleTranslator();
        var source = new TranslationPair("English", "en");
        var target = new TranslationPair("Danish", "da");

        Assert.Equal(1, await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, source, target, 0, translator, single, CancellationToken.None));
        Assert.Equal(1, await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, source, target, 1, translator, single, CancellationToken.None));

        Assert.Equal(new[] { "Before.", "The train", "The door." }, translator.Requests);
        Assert.Equal("<font color='yellow'><i>Toget</i></font>" + Environment.NewLine +
                     "<font color='green'>Døren.</font>", rows[1].TranslatedText);
        Assert.Empty(rows[2].TranslatedText);
    }

    [Theory]
    [InlineData("<b>-</b> <font color='yellow'>The train</font> <font color='green'>The door.</font>",
                "<b>-</b> <font color='yellow'>Toget</font> <font color='green'>Døren.</font>")]
    [InlineData("- <font color='yellow'>The train</font>\n- <font color='green'>The door.</font>",
                "- <font color='yellow'>Toget</font>\n- <font color='green'>Døren.</font>")]
    [InlineData("<font color='yellow'>The train</font>… <font color='green'>The door.</font>!",
                "<font color='yellow'>Toget</font>… <font color='green'>Døren.</font>!")]
    [InlineData("<font color='yellow'>The train</font>\n<font color='green'>- The door.</font>",
                "<font color='yellow'>Toget</font>\n<font color='green'>- Døren.</font>")]
    [InlineData("The train\n<font color='green'>The door.</font>", "Toget\n<font color='green'>Døren.</font>")]
    [InlineData("<font color='green'>The train</font>\nThe door.", "<font color='green'>Toget</font>\nDøren.")]
    [InlineData("<font color='green'>The train</font> <font color='white'>The door.</font>",
                "<font color='green'>Toget</font> <font color='white'>Døren.</font>")]
    public async Task ColorChangesPreserveSpeakerSpacing_Issue17860(string input, string expected)
    {
        var rows = MakeRows(input);
        using var translator = new RecordingGoogleTranslator();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, false, CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal(new[] { "The train", "The door." }, translator.Requests);
        Assert.Equal(expected.ReplaceLineEndings(), rows[0].TranslatedText);
    }

    [Fact]
    public async Task RepeatedFontWithNestedItalicsKeepsBothStyles_Issue17860()
    {
        const string font = "<font color='green'>";
        var rows = MakeRows($"{font}<i>The train</i></font>\n{font}<i>is late.</i></font>");
        using var translator = new RecordingGoogleTranslator();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, false, CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal("The train is late.", Assert.Single(translator.Requests));
        Assert.Equal($"{font}<i>Toget is late.</i></font>", rows[0].TranslatedText);
    }

    [Fact]
    public async Task CancelledMixedColorTranslationLeavesCueUntouched_Issue17860()
    {
        var rows = MakeRows("Hello.\n<font color='green'>Goodbye.</font>");
        rows[0].TranslatedText = "Previous translation";
        using var cancellation = new CancellationTokenSource();
        var requests = new List<string>();
        var translator = new CapturingTranslator(text =>
        {
            requests.Add(text);
            cancellation.Cancel();
        }) { Result = "Hej." };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, false, cancellation.Token));

        Assert.Equal("Hello.", Assert.Single(requests));
        Assert.Equal("Previous translation", rows[0].TranslatedText);
    }

    [Fact]
    public async Task InlineColorDoesNotCrossCueBoundary_Issue17860()
    {
        var rows = MakeRows("The <font color='red'>red</font> train", "is late.");
        using var translator = new RecordingGoogleTranslator();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, false, CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal(new[] { "The", "red", "train" }, translator.Requests);
        Assert.Equal(rows[0].Text, rows[0].TranslatedText);
        Assert.Empty(rows[1].TranslatedText);
    }

    [Fact]
    public async Task GoogleV1_KeepsPausesAndSpeakerChangesInARequestThatFits()
    {
        var rows = MakeRows("[SPEAKER_00] : The station.", "[SPEAKER_01] : The train.", "[SPEAKER_01] : The door.");
        rows[2].Show = rows[1].Hide + TimeSpan.FromSeconds(31);
        rows[2].Hide = rows[2].Show + TimeSpan.FromSeconds(1);
        var originalTimings = rows.Select(row => (row.Show, row.Hide)).ToArray();
        using var translator = new RecordingGoogleTranslator();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, forceSingleLineMode: false, CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Equal(string.Join(Environment.NewLine, "The station.", "The train.", "The door."), Assert.Single(translator.Requests));
        Assert.Equal(new[] { "[SPEAKER_00] : Stationen.", "[SPEAKER_01] : Toget.", "[SPEAKER_01] : Døren." },
            rows.Select(row => row.TranslatedText));
        Assert.Equal(originalTimings, rows.Select(row => (row.Show, row.Hide)));
    }

    [Theory]
    [InlineData("pause", 2)]
    [InlineData("speaker", 2)]
    [InlineData("speaker not close enough", 3)]
    [InlineData("early speaker", 3)]
    [InlineData("overlap", 3)]
    [InlineData("already at a boundary", 3)]
    public async Task GoogleV1_PrefersNaturalCutPointsOnlyNearTheSizeLimit(string boundary, int expected)
    {
        // A natural cut is taken only when the request keeps at least 90% of its text: "Go."
        // leaves the boundary that close to the end, "The door." does not.
        var first = new string('a', 39) + ".";
        var second = new string('b', 39) + ".";
        var third = boundary == "speaker not close enough" ? "The door." : "Go.";
        var fourth = new string('c', 39) + ".";
        var speakerChange = boundary is "speaker" or "speaker not close enough";
        var rows = MakeRows(
            "[SPEAKER_00] : " + first,
            (boundary == "early speaker" ? "[SPEAKER_01] : " : "[SPEAKER_00] : ") + second,
            (speakerChange || boundary is "early speaker" or "already at a boundary" ? "[SPEAKER_01] : " : "[SPEAKER_00] : ") + third,
            (boundary == "already at a boundary" ? "[SPEAKER_02] : " :
                speakerChange || boundary == "early speaker" ? "[SPEAKER_01] : " : "[SPEAKER_00] : ") + fourth);
        if (boundary is "pause" or "overlap")
        {
            rows[2].Show = rows[1].Hide + TimeSpan.FromSeconds(31);
            rows[2].Hide = rows[2].Show + TimeSpan.FromSeconds(1);
            rows[3].Show = rows[2].Hide;
            rows[3].Hide = rows[3].Show + TimeSpan.FromSeconds(1);
        }

        if (boundary == "overlap")
        {
            rows[0].Hide = rows[2].Show - TimeSpan.FromSeconds(1);
        }

        using var translator = new RecordingGoogleTranslator { RequestBudget = 105 };
        var source = new TranslationPair("English", "en");
        var target = new TranslationPair("Danish", "da");
        var originalTimings = rows.Select(row => (row.Show, row.Hide)).ToArray();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, source, target, 0, translator, forceSingleLineMode: false, CancellationToken.None);

        Assert.Equal(expected, count);
        Assert.Equal(string.Join(Environment.NewLine, new[] { first, second, third }.Take(expected)), Assert.Single(translator.Requests));
        Assert.All(rows.Skip(count), row => Assert.Empty(row.TranslatedText));
        Assert.Equal(rows.Count - count, await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, source, target, count, translator, forceSingleLineMode: false, CancellationToken.None));
        Assert.All(rows, row => Assert.StartsWith(row.Text[..row.Text.IndexOf(':')], row.TranslatedText));
        Assert.Equal(originalTimings, rows.Select(row => (row.Show, row.Hide)));
    }

    private class BudgetEchoTranslator : IAutoTranslator
    {
        public int RequestBudget { get; init; } = 1500;
        public List<string> Requests { get; } = new();
        public string Name => "BudgetEcho";
        public string Url => "https://example.com";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => RequestBudget;
        public void Initialize() { }
        public List<TranslationPair> GetSupportedSourceLanguages() => new();
        public List<TranslationPair> GetSupportedTargetLanguages() => new();

        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            Requests.Add(text);
            return Task.FromResult(text);
        }
    }

    private sealed class BudgetEchoLineBreakTranslator : BudgetEchoTranslator, ILineBreakPreservingTranslator
    {
    }

    // The natural cut is not a Google V1 special case: every engine that merges rows gets it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnyMergingEngine_CutsAtASpeakerChangeNearTheSizeLimit(bool lineBreakPreserving)
    {
        var first = new string('a', 39) + ".";
        var second = new string('b', 39) + ".";
        var rows = MakeRows("[SPEAKER_00] : " + first, "[SPEAKER_00] : " + second,
            "[SPEAKER_01] : Go.", "[SPEAKER_01] : " + new string('c', 39) + ".");
        BudgetEchoTranslator translator = lineBreakPreserving
            ? new BudgetEchoLineBreakTranslator { RequestBudget = 105 }
            : new BudgetEchoTranslator { RequestBudget = 105 };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, forceSingleLineMode: false, CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal(string.Join(Environment.NewLine, first, second), Assert.Single(translator.Requests));
    }

    [Fact]
    public void SplitContinuousSentence_KeepsTheClauseAfterTheSemicolonInTheNextCue()
    {
        var rows = MakeRows("Follow our passions;", "you have your robotics, and I want to go to space.");
        var merged = MergeAndSplitHelper.MergeMultipleLines(rows.ToArray(), 0, 1500, false, false, "en");
        var result = MergeAndSplitHelper.SplitMultipleLines(merged,
            "Suivons nos passions ; vous avez votre robotique, et je veux aller dans l'espace.", "fr");

        Assert.Equal(2, result.Count);
        Assert.Equal("Suivons nos passions ;", result[0]);
        Assert.StartsWith("vous avez votre robotique", result[1]);
    }

    [Fact]
    public void SplitContinuousSentence_ThreeCues_KeepsTheClauseAfterTheSemicolonInTheNextCue()
    {
        var rows = MakeRows("We talk about it being a process or a journey;", "about land being central,",
            "and about our relationship to the water.");
        var merged = MergeAndSplitHelper.MergeMultipleLines(rows.ToArray(), 0, 1500, false, false, "en");
        Assert.Equal(3, merged.ParagraphCount);

        var result = MergeAndSplitHelper.SplitMultipleLines(merged,
            "Nous parlons d'un processus ou d'un voyage ; du fait que la terre est centrale, et de notre relation à l'eau.", "fr");

        Assert.Equal(3, result.Count);
        Assert.Equal("Nous parlons d'un processus ou d'un voyage ;", result[0]);
        Assert.StartsWith("du fait que la terre", result[1]);
        Assert.StartsWith("et de notre relation", result[2]);
    }

    [Fact]
    public void SplitContinuousSentence_FourCuesTwoSemicolons_CutsAtBoth()
    {
        var rows = MakeRows("He taught me to fish;", "he taught me about the ocean;", "and my grandmother how",
            "to cut the fish we caught.");
        var merged = MergeAndSplitHelper.MergeMultipleLines(rows.ToArray(), 0, 1500, false, false, "en");
        Assert.Equal(4, merged.ParagraphCount);

        var result = MergeAndSplitHelper.SplitMultipleLines(merged,
            "Il m'a appris à pêcher ; il m'a appris l'océan ; et ma grand-mère comment découper le poisson que nous attrapions.", "fr");

        Assert.Equal(4, result.Count);
        Assert.Equal("Il m'a appris à pêcher ;", result[0]);
        Assert.Equal("il m'a appris l'océan ;", result[1]);
        Assert.StartsWith("et ma grand-mère", result[2]);
        Assert.EndsWith("attrapions.", result[3]);
    }

    [Fact]
    public void SplitContinuousSentence_ThreeCues_SemicolonCountMismatchUsesTheUsualSplit()
    {
        var rows = MakeRows("We talk about it being a process or a journey;", "about land being central,",
            "and about our relationship to the water.");
        var merged = MergeAndSplitHelper.MergeMultipleLines(rows.ToArray(), 0, 1500, false, false, "en");

        var result = MergeAndSplitHelper.SplitMultipleLines(merged,
            "Nous parlons d'un processus ou d'un voyage, du fait que la terre est centrale, et de notre relation à l'eau.", "fr");

        Assert.Equal(3, result.Count);
        Assert.All(result, part => Assert.False(string.IsNullOrWhiteSpace(part)));
    }

    [Fact]
    public void SplitTranslationInTwo_KeepsTheClauseAfterTheSemicolonInTheNextCue()
    {
        var rows = MakeRows("Follow our passions;", "you have your robotics, and I want to go to space.");

        var result = MergeAndSplitHelper.SplitTranslationInTwo(
            "Suivons nos passions ; vous avez votre robotique, et je veux aller dans l'espace.", rows[0], rows[1], "fr");

        Assert.NotNull(result);
        Assert.Equal("Suivons nos passions ;", result[0]);
        Assert.StartsWith("vous avez votre robotique", result[1]);
    }

    [Fact]
    public void SplitContinuousSentence_IgnoresASemicolonTheEngineMovedToTheStart()
    {
        var rows = MakeRows("Follow our passions;", "you have your robotics, and I want to go to space.");
        var merged = MergeAndSplitHelper.MergeMultipleLines(rows.ToArray(), 0, 1500, false, false, "en");
        var result = MergeAndSplitHelper.SplitMultipleLines(merged,
            "Oui; suivons nos passions, vous avez votre robotique, et je veux aller dans l'espace.", "fr");

        Assert.Equal(2, result.Count);
        Assert.NotEqual("Oui;", result[0]);
    }

    [Fact]
    public async Task GoogleV1_EmptyRowDoesNotCutTheRequestAfterTheFirstCue()
    {
        // The speaker change after "Hi." is the only natural boundary and is far too early to
        // cut at; a blank row later in the request must not move the cut back to it.
        var second = new string('b', 80) + ".";
        var rows = MakeRows("[SPEAKER_00] : Hi.", "[SPEAKER_01] : " + second, "",
            "[SPEAKER_01] : " + new string('c', 9) + ".", "[SPEAKER_01] : " + new string('d', 39) + ".");
        using var translator = new RecordingGoogleTranslator { RequestBudget = 110 };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, forceSingleLineMode: false, CancellationToken.None);

        Assert.True(count >= 3, $"count was {count}");
        Assert.Contains(second, Assert.Single(translator.Requests));
    }

    [Fact]
    public async Task GoogleV1_SameSpeakerWrittenDifferentlyIsNotACutPoint()
    {
        var first = new string('a', 39) + ".";
        var second = new string('b', 39) + ".";
        var third = "The door.";
        var fourth = new string('c', 39) + ".";
        var rows = MakeRows("[SPEAKER_00] : " + first, "[SPEAKER_00] : " + second, "Speaker 0: " + third, "Speaker 0: " + fourth);
        using var translator = new RecordingGoogleTranslator { RequestBudget = 105 };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, forceSingleLineMode: false, CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Equal(string.Join(Environment.NewLine, first, second, third), Assert.Single(translator.Requests));
    }

    [Fact]
    public async Task SpeakerLabels_AreNotSentAndEveryRowGetsItsOwnBack()
    {
        // #17224: WhisperX-style labels went to the engine inside a merged sentence, the engine
        // moved them, and the split left "[SPEAKER_00] :" in the middle of a row.
        var rows = MakeRows(
            "[SPEAKER_00] : Ever since then, vaccines get approved" + Environment.NewLine + "once they produce antibodies, and to this",
            "[SPEAKER_00] : day, the efficacy tests are done on the" + Environment.NewLine + "general population after the vaccines are",
            "[SPEAKER_00] : distributed to the public.");
        var translator = new RecordingTranslator
        {
            Reply = "Od tada se vakcine odobravaju nakon što proizvedu antitijela, i do danas se testovi efikasnosti rade na opštoj populaciji nakon što se vakcine distribuiraju javnosti.",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Bosnian", "bs"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Single(translator.Requests);
        Assert.DoesNotContain("SPEAKER", translator.Requests[0]);
        foreach (var row in rows)
        {
            Assert.StartsWith("[SPEAKER_00] : ", row.TranslatedText);
            Assert.Equal(row.TranslatedText.IndexOf("SPEAKER", StringComparison.Ordinal), row.TranslatedText.LastIndexOf("SPEAKER", StringComparison.Ordinal));
        }
    }

    private static ObservableCollection<TranslateRow> MakeRows(params string[] texts)
    {
        var rows = new ObservableCollection<TranslateRow>();
        for (var i = 0; i < texts.Length; i++)
        {
            rows.Add(new TranslateRow
            {
                Number = i + 1,
                Show = TimeSpan.FromMilliseconds(i * 2000),
                Hide = TimeSpan.FromMilliseconds(i * 2000 + 1500),
                Text = texts[i],
            });
        }

        return rows;
    }

    [Theory]
    [InlineData("en", "da", "One two.", "Three four.", "Five six.")]
    [InlineData("zh", "en", "你好朋友", "我们走吧", "谢谢大家")]
    public async Task MergeAndTranslateIfPossible_RowsMatchReportedCount(string sourceCode, string targetCode, params string[] texts)
    {
        var rows = MakeRows(texts);
        // Garbage response: a single line without sentence endings defeats every
        // split strategy for a multi-paragraph merge.
        var translator = new FixedResultTranslator { Result = "garbage garbage garbage" };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", sourceCode),
            new TranslationPair("Target", targetCode),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        // Whatever a strategy attempted, the rows must exactly reflect the reported
        // count: a failed split (count 0) must not leave partial garbage in the rows.
        var rowsWithText = rows.Count(r => !string.IsNullOrEmpty(r.TranslatedText));
        Assert.Equal(count, rowsWithText);
    }

    // Issue #16384: separator lines, not sentence periods added by the translator,
    // determine the row boundaries for sources without sentence endings.
    [Theory]
    [InlineData("zh", "今天天气很好", "我们去公园吧", "你觉得怎么样？")]
    [InlineData("zh-CN", "今天天气很好", "我们去公园吧", "你觉得怎么样？")]
    [InlineData("ja", "今日はいい天気です", "公園に行きましょう", "どう思いますか？")]
    public async Task MergeAndTranslateIfPossible_PeriodMarkersKeepRowsWhenTranslationAddsPeriods(string sourceCode, params string[] texts)
    {
        var rows = MakeRows(texts);
        var translator = new FixedResultTranslator
        {
            Result = "The weather is nice today.\n.\nLet's go to the park.\n.\nWhat do you think?",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", sourceCode),
            new TranslationPair("English", "en"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Equal(["The weather is nice today.", "Let's go to the park.", "What do you think?"], rows.Select(r => r.TranslatedText));
    }

    [Theory]
    [InlineData("zh", "好的", "今天天气很好，我们一起去公园散步吧", "你觉得怎么样？")]
    [InlineData("ja", "はい", "今日はいい天気なので、公園を散歩しましょう", "どう思いますか？")]
    public async Task MergeAndTranslateIfPossible_PeriodMarkersKeepShortRowBeforeLongRow(string sourceCode, params string[] texts)
    {
        var rows = MakeRows(texts);
        var translator = new FixedResultTranslator
        {
            Result = "OK.\n.\nThe weather is nice. Let's take a walk.\n.\nWhat do you think?",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", sourceCode),
            new TranslationPair("English", "en"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Equal(["OK.", "The weather is nice. Let's take a walk.", "What do you think?"], rows.Select(r => r.TranslatedText));
    }

    [Theory]
    [InlineData("zh", "The weather is nice today.\n.\nLet's go to the park.\n.\nWhat do you think?\n.\nExtra row.")]
    [InlineData("ja", "The weather is nice today.\n.\nLet's go to the park.\n.\nWhat do you think?\n.\nExtra row.")]
    [InlineData("zh", "The weather is nice today.\n.\n.\nWhat do you think?")]
    [InlineData("ja", "The weather is nice today.\n.\n.\nWhat do you think?")]
    public async Task MergeAndTranslateIfPossible_InvalidPeriodMarkerSplitDoesNotUpdateRows(string sourceCode, string reply)
    {
        var rows = sourceCode == "ja"
            ? MakeRows("今日はいい天気です", "公園に行きましょう", "どう思いますか？")
            : MakeRows("今天天气很好", "我们去公园吧", "你觉得怎么样？");

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", sourceCode),
            new TranslationPair("English", "en"),
            0,
            new FixedResultTranslator { Result = reply },
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(0, count);
        Assert.All(rows, r => Assert.Equal(string.Empty, r.TranslatedText));
    }

    // Issue #16386: models often drop some or all of the "." separator lines and reply with one
    // line per row; the line-count fallback deals those lines back out to the rows.
    [Theory]
    [InlineData("zh", "The weather is nice today.\nLet's go to the park.\nWhat do you think?")]
    [InlineData("ja", "The weather is nice today.\nLet's go to the park.\nWhat do you think?")]
    [InlineData("zh", "The weather is nice today.\n.\nLet's go to the park.\nWhat do you think?")]
    [InlineData("ja", "The weather is nice today.\nLet's go to the park.\n.\nWhat do you think?")]
    public async Task MergeAndTranslateIfPossible_MissingPeriodMarkersFallBackToOneLinePerRow(string sourceCode, string reply)
    {
        var rows = sourceCode == "ja"
            ? MakeRows("今日はいい天気です", "公園に行きましょう", "どう思いますか？")
            : MakeRows("今天天气很好", "我们去公园吧", "你觉得怎么样？");

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", sourceCode),
            new TranslationPair("English", "en"),
            0,
            new FixedResultTranslator { Result = reply },
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Equal(["The weather is nice today.", "Let's go to the park.", "What do you think?"], rows.Select(r => r.TranslatedText));
    }

    // Without separators the line count is the only clue, so a reply that merged or split rows
    // is still rejected.
    [Theory]
    [InlineData("The weather is nice today. Let's go to the park.\nWhat do you think?")]
    [InlineData("The weather is nice today.\nLet's go\nto the park.\nWhat do you think?")]
    public async Task MergeAndTranslateIfPossible_WrongLineCountWithoutMarkersIsRejected(string reply)
    {
        var rows = MakeRows("今天天气很好", "我们去公园吧", "你觉得怎么样？");

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", "zh"),
            new TranslationPair("English", "en"),
            0,
            new FixedResultTranslator { Result = reply },
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(0, count);
        Assert.All(rows, r => Assert.Equal(string.Empty, r.TranslatedText));
    }

    // A row with an internal line break is sent as two lines, so one reply line per row cannot
    // be mapped and is rejected rather than shifted.
    [Fact]
    public async Task MergeAndTranslateIfPossible_RowWithLineBreakIsNotMappedByOneLinePerRow()
    {
        var rows = MakeRows("今天" + Environment.NewLine + "天气很好", "我们去公园吧", "你觉得怎么样？");

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", "zh"),
            new TranslationPair("English", "en"),
            0,
            new FixedResultTranslator { Result = "The weather is nice today.\nLet's go to the park.\nWhat do you think?" },
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(0, count);
        Assert.All(rows, r => Assert.Equal(string.Empty, r.TranslatedText));
    }

    // The request carries the separators; each item holds its own row only (the item used to
    // get the next row appended, which broke the line-count fallback for these sources).
    [Fact]
    public void MergeMultipleLines_NoSentenceEndingSource_ItemsHoldTheirOwnRow()
    {
        var rows = MakeRows("今天天气很好", "我们去公园吧", "你觉得怎么样？").ToArray();

        var merge = MergeAndSplitHelper.MergeMultipleLines(rows, 0, 1500, noSentenceEndingSource: true, noSentenceEndingTarget: false, "zh");

        Assert.Equal("今天天气很好" + Environment.NewLine + "." + Environment.NewLine + "我们去公园吧" + Environment.NewLine + "." + Environment.NewLine + "你觉得怎么样？", merge.Text);
        Assert.Equal(3, merge.ParagraphCount);
        Assert.Equal(["今天天气很好", "我们去公园吧", "你觉得怎么样？"], merge.MergeResultItems.Select(item => item.Text));
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_EnglishSourceStillRejectsShiftedSentenceSplit()
    {
        using var _ = new FixedAbbreviations(NoAbbreviations);
        var rows = MakeRows("Who?", "Mrs Meier is here.", "He wanted a woman.", "What's wrong?");

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("German", "de"),
            0,
            new FixedResultTranslator { Result = "Wer? Fr. Meier ist hier. Er wollte eine Frau. Was ist los?" },
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(0, count);
        Assert.All(rows, r => Assert.Equal(string.Empty, r.TranslatedText));
    }

    private sealed class EchoTranslator : IAutoTranslator
    {
        public string Name => "Echo";
        public string Url => "https://example.com";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;
        public void Initialize() { }
        public List<TranslationPair> GetSupportedSourceLanguages() => new();
        public List<TranslationPair> GetSupportedTargetLanguages() => new();
        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken) => Task.FromResult(text);
    }

    // Rows are merged into one request as long as they fit, however many that is - also past the
    // first rows looked at, which are only a window that grows while the merge keeps going.
    [Theory]
    [InlineData(10)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(200)]
    [InlineData(1000)]
    public async Task MergeAndTranslateIfPossible_MergesAsManyRowsAsFit(int rowCount)
    {
        MergeAndSplitHelper.MergeSplitProblems = false;
        var maxChars = Math.Min(1500, Configuration.Settings.Tools.AutoTranslateMaxBytes);
        var rowsThatFit = 1 + (maxChars - 3) / (Utilities.UrlEncodeLength(Environment.NewLine) + 3);
        var expected = Math.Min(rowCount, rowsThatFit);
        Assert.True(rowsThatFit > 64);
        var rows = MakeRows(Enumerable.Range(0, rowCount).Select(_ => "Hi.").ToArray());

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Danish", "da"),
            0,
            new EchoTranslator(),
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(expected, count);
        Assert.All(rows.Take(expected), r => Assert.Equal("Hi.", r.TranslatedText));
        Assert.All(rows.Skip(expected), r => Assert.True(string.IsNullOrEmpty(r.TranslatedText)));
    }

    // Issue #14230: two lines are merged and translated as one sentence, and the reply contains
    // a clock time written with a period ("04.00 uur") where the English source had a colon
    // ("4:00am"). The split back over the two rows must not mistake that period for the end of
    // a sentence and cut the number in half.
    [Fact]
    public async Task MergeAndTranslateIfPossible_DoesNotSplitInsideANumber()
    {
        var rows = MakeRows("and Carl Wilsher back to Chislehurst", "together at around 4:00am.");
        var translator = new FixedResultTranslator
        {
            Result = "en Carl Wilsher rond 04.00 uur samen terug naar Chislehurst heeft gereden.",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Dutch", "nl"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(2, count);
        Assert.DoesNotContain("04." + Environment.NewLine, string.Join(Environment.NewLine, rows.Select(r => r.TranslatedText)));
        Assert.Contains("04.00 uur", rows[0].TranslatedText + " " + rows[1].TranslatedText);
    }

    // Issue #14484: "Frau Meier." comes back as "Mrs. Meier." - one period more than the source.
    // The split must not cut that row off at "Mrs." and shift every later row by a sentence.
    [Theory]
    [InlineData("♪ Heard there was a secret chord ♪", true)]
    [InlineData("<i>♪ That David played\nAnd it pleased the Lord ♪</i>", true)]
    [InlineData("{\\an8}♫ La la la ♫", true)]
    [InlineData("♪♪", true)]
    [InlineData("♪ Still singing", true)]
    [InlineData("Last line of the verse ♪", true)]
    [InlineData("♪ First line\n♪ Second line", true)]
    [InlineData("First line ♪\nSecond line ♪", true)]
    [InlineData("<i>♪ First line</i>\r\n<i>♪ Second line</i>", true)]
    [InlineData("- ♪ La la ♪", true)]
    [InlineData("- ♪ La la\n- ♪ Da da", true)]
    [InlineData("♬ La la ♬", true)]
    [InlineData("♩ La la", true)]
    [InlineData("🎵 La la 🎵", true)]
    [InlineData("🎶 First line\n🎶 Second line", true)]
    [InlineData("- ♪ La la ♪\n- Hello!", false)]
    [InlineData("♪ La la\nHello!", false)]
    [InlineData("Hello!\n♪ La la ♪", false)]
    [InlineData("Hello ♪ there", false)]
    [InlineData("-", false)]
    [InlineData("<i></i>", false)]
    [InlineData("", false)]
    public void IsMusicLine(string text, bool expected)
    {
        Assert.Equal(expected, MergeAndSplitHelper.IsMusicLine(text));
    }

    // Issue #9969: with the setting on, lyrics are copied as-is and never sent to the engine,
    // and a merged request stops before them.
    [Fact]
    public async Task MergeAndTranslateIfPossible_KeepMusicLines_CopiesLyricsAndStopsMergeBeforeThem()
    {
        var previous = Configuration.Settings.Tools.AutoTranslateKeepMusicLines;
        Configuration.Settings.Tools.AutoTranslateKeepMusicLines = true;
        try
        {
            var rows = MakeRows("Hello there.", "<i>♪ Secret chord ♪</i>", "Goodbye.");
            var translator = new FixedResultTranslator { Result = "Hej der." };

            var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"), 0, translator, false, CancellationToken.None);
            Assert.Equal(1, count);
            Assert.Equal("Hej der.", rows[0].TranslatedText);

            translator.Result = "should not be used";
            count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"), 1, translator, false, CancellationToken.None);
            Assert.Equal(1, count);
            Assert.Equal("<i>♪ Secret chord ♪</i>", rows[1].TranslatedText);
        }
        finally
        {
            Configuration.Settings.Tools.AutoTranslateKeepMusicLines = previous;
        }
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_KeepMusicLinesOff_TranslatesLyrics()
    {
        var previous = Configuration.Settings.Tools.AutoTranslateKeepMusicLines;
        Configuration.Settings.Tools.AutoTranslateKeepMusicLines = false;
        try
        {
            var rows = MakeRows("♪ Secret chord ♪");
            var translator = new FixedResultTranslator { Result = "♪ Hemmelig akkord ♪" };

            var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"), 0, translator, false, CancellationToken.None);

            Assert.Equal(1, count);
            Assert.Equal("♪ Hemmelig akkord ♪", rows[0].TranslatedText);
        }
        finally
        {
            Configuration.Settings.Tools.AutoTranslateKeepMusicLines = previous;
        }
    }

    private sealed class FixedAbbreviations : IDisposable
    {
        private readonly Func<string, HashSet<string>> _previous = MergeAndSplitHelper.AbbreviationsForLanguage;

        public FixedAbbreviations(Dictionary<string, string[]> perLanguage)
        {
            MergeAndSplitHelper.AbbreviationsForLanguage = code =>
                perLanguage.TryGetValue(code, out var list)
                    ? new HashSet<string>(list, StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        public void Dispose() => MergeAndSplitHelper.AbbreviationsForLanguage = _previous;
    }

    private static readonly Dictionary<string, string[]> NoAbbreviations = new();

    private static readonly Dictionary<string, string[]> GermanEnglishAbbreviations = new()
    {
        ["de"] = ["Dr.", "usw."],
        ["en"] = ["Mr.", "Mrs.", "Dr.", "etc."],
    };

    private static async Task<int> TranslateGermanToEnglish(ObservableCollection<TranslateRow> rows, string reply)
    {
        return await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("German", "de"),
            new TranslationPair("English", "en"),
            0,
            new FixedResultTranslator { Result = reply },
            forceSingleLineMode: false,
            CancellationToken.None);
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_AbbreviationPeriodInReplyDoesNotShiftRows()
    {
        using var _ = new FixedAbbreviations(GermanEnglishAbbreviations);
        var rows = MakeRows("Wer?", "Frau Meier.", "Er wollte eine Frau.", "Was ist los?");

        var count = await TranslateGermanToEnglish(rows, "Who? Mrs. Meier. He wanted a woman. What's wrong?");

        Assert.Equal(4, count);
        Assert.Equal(["Who?", "Mrs. Meier.", "He wanted a woman.", "What's wrong?"], rows.Select(r => r.TranslatedText));
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_AbbreviationPeriodInSourceDoesNotShiftRows()
    {
        using var _ = new FixedAbbreviations(GermanEnglishAbbreviations);
        var rows = MakeRows("Herr Dr. Meier ist hier.", "Er wollte eine Frau.", "Was ist los?");

        var count = await TranslateGermanToEnglish(rows, "Mr. Dr. Meier is here. He wanted a woman. What's wrong?");

        Assert.Equal(3, count);
        Assert.Equal(["Mr. Dr. Meier is here.", "He wanted a woman.", "What's wrong?"], rows.Select(r => r.TranslatedText));
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_AbbreviationAtEndOfRowStillEndsTheRow()
    {
        using var _ = new FixedAbbreviations(GermanEnglishAbbreviations);
        var rows = MakeRows("Äpfel, Birnen usw.", "Was ist los?");

        var count = await TranslateGermanToEnglish(rows, "Apples, pears, etc." + Environment.NewLine + "What's wrong?");

        Assert.Equal(2, count);
        Assert.Equal(["Apples, pears, etc.", "What's wrong?"], rows.Select(r => r.TranslatedText));
    }

    // An abbreviation the lists do not know still shifts the split. The relaxed strategy used
    // to accept the shifted result whenever the block ended in a rarer character like '?',
    // because the final row swallowed everything left over. It must fail instead, so the
    // caller falls back to translating the rows one by one.
    [Fact]
    public async Task MergeAndTranslateIfPossible_UnknownAbbreviationDoesNotProduceShiftedRows()
    {
        using var _ = new FixedAbbreviations(NoAbbreviations);
        var rows = MakeRows("Wer?", "Frau Meier.", "Er wollte eine Frau.", "Was ist los?");

        var count = await TranslateGermanToEnglish(rows, "Who? Mrs. Meier. He wanted a woman. What's wrong?");

        Assert.Equal(0, count);
        Assert.All(rows, r => Assert.Equal(string.Empty, r.TranslatedText));
    }

    // The relaxed strategy must keep accepting a split whose period counts differ for a
    // harmless reason: here the extra period sits inside a row that ends in '?'.
    [Fact]
    public async Task MergeAndTranslateIfPossible_ExtraPeriodInsideQuestionRowIsAccepted()
    {
        using var _ = new FixedAbbreviations(NoAbbreviations);
        var rows = MakeRows("Wer ist diese Frau Meier?", "Er wollte eine Frau.");

        var count = await TranslateGermanToEnglish(rows, "Who is this Mrs. Meier? He wanted a woman.");

        Assert.Equal(2, count);
        Assert.Equal(["Who is this Mrs. Meier?", "He wanted a woman."], rows.Select(r => r.TranslatedText));
    }

    // Issue #14484, second report: a row ending in a closing quote anchored the split on the
    // quote character, so one stray or curly quote in the reply shifted every later row by a
    // sentence while the period counts still matched. The anchor is the punctuation inside.
    [Theory]
    [InlineData("\"NCK1 to Central.\" - \"\"Central, go ahead.\" \"The motorhome operation in Filderstadt has failed.\" \"The suspects have swapped plates.\"",
        "\"NCK1 to Central.\" - \"\"Central, go ahead.\"")]
    [InlineData("\u201cNCK1 to Central.\u201d - \u201cCentral, go ahead.\u201d \u201cThe motorhome operation in Filderstadt has failed.\u201d \u201cThe suspects have swapped plates.\u201d",
        "\u201cNCK1 to Central.\u201d - \u201cCentral, go ahead.\u201d")]
    public async Task MergeAndTranslateIfPossible_QuotedRowsSplitOnThePunctuationInsideTheQuotes(string reply, string expectedFirstRow)
    {
        using var _ = new FixedAbbreviations(NoAbbreviations);
        var rows = MakeRows(
            "\"NCK1 an Zentrale.\"" + Environment.NewLine + "- \"Zentrale hört.\"",
            "\"Wohnmobileinsatz in Filderstadt fehlgeschlagen.\"",
            "\"Gesuchte haben Kennzeichen ausgetauscht.\"");

        var count = await TranslateGermanToEnglish(rows, reply);

        Assert.Equal(3, count);
        Assert.Equal(expectedFirstRow, rows[0].TranslatedText.Replace(Environment.NewLine, " "));
        Assert.EndsWith("has failed." + reply[^1], rows[1].TranslatedText);
        Assert.EndsWith("swapped plates." + reply[^1], rows[2].TranslatedText);
    }

    // Ellipsis periods keep counting on both sides, so a row ending in "..." still splits.
    [Fact]
    public async Task MergeAndTranslateIfPossible_EllipsisRowStillSplits()
    {
        using var _ = new FixedAbbreviations(GermanEnglishAbbreviations);
        var rows = MakeRows("Warte...", "Was ist los?");

        var count = await TranslateGermanToEnglish(rows, "Wait... What's wrong?");

        Assert.Equal(2, count);
        Assert.Equal(["Wait...", "What's wrong?"], rows.Select(r => r.TranslatedText));
    }

    [Theory]
    [InlineData("Who? Mrs. Meier.", 1)]
    [InlineData("Mr. Dr. Meier is here.", 1)]
    [InlineData("Apples, pears, etc.", 1)]
    [InlineData("Apples, pears, etc.\nWhat's wrong?", 1)]
    [InlineData("At 5 p.m. we leave.", 1)]
    [InlineData("Dr.Meier is here.", 1)]
    [InlineData("Wait... What?", 3)]
    [InlineData("Warte...", 3)]
    [InlineData("Wait. .. What?", 3)]
    [InlineData("One. Two. Three.", 3)]
    [InlineData("No period here", 0)]
    public void CountSentencePeriods_SkipsAbbreviationPeriods(string text, int expected)
    {
        var abbreviations = new HashSet<string>(["Mr.", "Mrs.", "Dr.", "etc."], StringComparer.OrdinalIgnoreCase);

        Assert.Equal(expected, MergeAndSplitHelper.CountSentencePeriods(text, abbreviations));
    }

    // Issue #14484: a row holding "I told you so. Kira Dorn." was re-broken after the period,
    // but "Who? Kira Dorn." stayed on one line - every sentence ending should count.
    [Fact]
    public async Task MergeAndTranslateIfPossible_LineCountSplitBreaksAfterQuestionMarkToo()
    {
        using var _ = new FixedAbbreviations(NoAbbreviations);
        var rows = MakeRows("Ein Stadtflitzer? Wirklich, ich meine es ernst.", "Ja, Herr Schmidt.");

        // Same line count as the request, but a period more ("Mr."), so the line-count
        // strategy is the one that applies.
        var count = await TranslateGermanToEnglish(rows, "A city runabout? Really, I mean it." + Environment.NewLine + "Yes, Mr. Smith.");

        Assert.Equal(2, count);
        Assert.Equal("A city runabout?" + Environment.NewLine + "Really, I mean it.", rows[0].TranslatedText);
        Assert.Equal("Yes, Mr. Smith.", rows[1].TranslatedText);
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_ThreeLineReplyIsRebalancedToProfile()
    {
        // #14673: a two-line source whose first line ends in a comma is not un-broken, the
        // engine keeps the break and adds one of its own, and the 47-char result sat on
        // three lines that no long-line tool would touch.
        var previousMaxLines = Configuration.Settings.General.MaxNumberOfLines;
        var previousMaxLength = Configuration.Settings.General.SubtitleLineMaximumLength;
        Configuration.Settings.General.MaxNumberOfLines = 2;
        Configuration.Settings.General.SubtitleLineMaximumLength = 42;
        try
        {
            var rows = MakeRows("Comme vous le savez," + Environment.NewLine + "personne ne peut aller au-delà du récif.");
            var translator = new FixedResultTranslator { Result = "Zoals je weet," + Environment.NewLine + "kan niemand" + Environment.NewLine + "voorbij het rif komen." };

            var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
                rows,
                new TranslationPair("French", "fr"),
                new TranslationPair("Dutch", "nl"),
                0,
                translator,
                false,
                CancellationToken.None);

            Assert.Equal(1, count);
            Assert.Equal("Zoals je weet, kan niemand" + Environment.NewLine + "voorbij het rif komen.", rows[0].TranslatedText);
        }
        finally
        {
            Configuration.Settings.General.MaxNumberOfLines = previousMaxLines;
            Configuration.Settings.General.SubtitleLineMaximumLength = previousMaxLength;
        }
    }

    [Theory]
    [InlineData("Zoals je weet, kan niemand\nvoorbij het rif komen.")]
    [InlineData("- Ga je mee?\n- Nee, ik blijf hier.")]
    [InlineData("<i>Zoals je weet,</i>\nkan niemand het.")]
    public void RebalanceLines_LeavesResultsThatFitTheProfileAlone(string text)
    {
        var previousMaxLines = Configuration.Settings.General.MaxNumberOfLines;
        var previousMaxLength = Configuration.Settings.General.SubtitleLineMaximumLength;
        Configuration.Settings.General.MaxNumberOfLines = 2;
        Configuration.Settings.General.SubtitleLineMaximumLength = 42;
        try
        {
            var input = text.Replace("\n", Environment.NewLine);
            Assert.Equal(input, MergeAndSplitHelper.RebalanceLines(input, new TranslationPair("Dutch", "nl")));
        }
        finally
        {
            Configuration.Settings.General.MaxNumberOfLines = previousMaxLines;
            Configuration.Settings.General.SubtitleLineMaximumLength = previousMaxLength;
        }
    }

    [Theory]
    [InlineData("zh-Hans")]
    [InlineData("zh-HK")]
    [InlineData("yue")]
    [InlineData("ko")]
    [InlineData("th")]
    public void RebalanceLines_SkipsEveryCjkTargetCode(string code)
    {
        var previousMaxLines = Configuration.Settings.General.MaxNumberOfLines;
        Configuration.Settings.General.MaxNumberOfLines = 2;
        try
        {
            var input = "abc" + Environment.NewLine + "def" + Environment.NewLine + "ghi";
            Assert.Equal(input, MergeAndSplitHelper.RebalanceLines(input, new TranslationPair("X", code)));
        }
        finally
        {
            Configuration.Settings.General.MaxNumberOfLines = previousMaxLines;
        }
    }

    [Fact]
    public void RebalanceLines_SkipsCjkTextWhateverTheCode()
    {
        var previousMaxLines = Configuration.Settings.General.MaxNumberOfLines;
        Configuration.Settings.General.MaxNumberOfLines = 2;
        try
        {
            var input = "你好世界" + Environment.NewLine + "我很好" + Environment.NewLine + "谢谢你";
            Assert.Equal(input, MergeAndSplitHelper.RebalanceLines(input, new TranslationPair("Dutch", "nl")));
        }
        finally
        {
            Configuration.Settings.General.MaxNumberOfLines = previousMaxLines;
        }
    }

    [Fact]
    public void RebalanceLines_LeavesLyricsAlone()
    {
        var previousMaxLines = Configuration.Settings.General.MaxNumberOfLines;
        Configuration.Settings.General.MaxNumberOfLines = 2;
        try
        {
            var input = "♪ La la la ♪" + Environment.NewLine + "♪ La la ♪" + Environment.NewLine + "♪ La ♪";
            Assert.Equal(input, MergeAndSplitHelper.RebalanceLines(input, new TranslationPair("French", "fr")));
        }
        finally
        {
            Configuration.Settings.General.MaxNumberOfLines = previousMaxLines;
        }
    }

    private const string TwoSpeakerSource = "探长：我听得很清楚，墙很薄\n埃里克：别开那扇门";
    private const string TwoSpeakersMerged = "Inspector: I can hear it quite clearly, the wall is thin Erik: Don't open that door";
    private const string TwoSpeakersOnTwoLines = "Inspector: I can hear it quite clearly, the wall is thin\nErik: Don't open that door";

    // The source cue has one speaker per line: the translation gets that layout and keeps it with a
    // 56-character first line, where the auto-break, finding no sentence end before "Erik:", broke by length.
    [Theory]
    [InlineData(TwoSpeakersMerged)]
    [InlineData(TwoSpeakersOnTwoLines)]
    [InlineData("Inspector: I can hear it quite clearly, the\nwall is thin Erik: Don't open that door")]
    public void RebalanceLines_KeepsOneSpeakerPerLineForADialogueSource(string text)
    {
        var result = MergeAndSplitHelper.RebalanceLines(text.ReplaceLineEndings(), new TranslationPair("English", "en"),
            TwoSpeakerSource.ReplaceLineEndings(), breakEarlyDialog: true);

        Assert.Equal(TwoSpeakersOnTwoLines.ReplaceLineEndings(), result);
    }

    [Theory]
    [InlineData("探长：几点", true)] // one line in the source
    [InlineData("实验室的报告今天早上到了\n结果跟我想的一样", true)] // the source is not a dialogue
    [InlineData(TwoSpeakerSource, false)] // "Auto-break early for dash or speaker names (dialogs)" is off
    public void RebalanceLines_OtherwiseAsWithoutTheSource(string source, bool breakEarlyDialog)
    {
        var target = new TranslationPair("English", "en");
        var text = TwoSpeakersMerged.ReplaceLineEndings();

        Assert.Equal(MergeAndSplitHelper.RebalanceLines(text, target),
            MergeAndSplitHelper.RebalanceLines(text, target, source.ReplaceLineEndings(), breakEarlyDialog));
    }

    [Fact]
    public void RebalanceLines_LeavesCjkTargetsAlone()
    {
        const string text = "探长：你昨晚在哪里？埃里克：在办公室。";

        Assert.Equal(text, MergeAndSplitHelper.RebalanceLines(text, new TranslationPair("Chinese", "zh"),
            "Inspector: Where were you?\nErik: At the office.".ReplaceLineEndings(), breakEarlyDialog: true));
    }

    // Each way a reply reaches a row: a line count reply, one with "." markers, and single-line mode.
    [Theory]
    [InlineData(TwoSpeakersOnTwoLines + "\n.\nWhat time?", false)]
    [InlineData(TwoSpeakersOnTwoLines + "\nWhat time?", false)]
    [InlineData(TwoSpeakersMerged, true)]
    public async Task MergeAndTranslateIfPossible_KeepsOneSpeakerPerLineForADialogueSource(string reply, bool forceSingleLineMode)
    {
        var rows = MakeRows(TwoSpeakerSource.ReplaceLineEndings(), "几点？");
        var translator = new FixedResultTranslator { Result = reply.ReplaceLineEndings() };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", "zh"),
            new TranslationPair("English", "en"),
            0,
            translator,
            forceSingleLineMode,
            CancellationToken.None);

        Assert.Equal(forceSingleLineMode ? 1 : 2, count);
        Assert.Equal(TwoSpeakersOnTwoLines.ReplaceLineEndings(), rows[0].TranslatedText);
    }

    private sealed class FixedCuesChatGptTranslator : ChatGptTranslate
    {
        public Dictionary<int, string> Results { get; init; } = new();

        internal override Task<Dictionary<int, string>?> TranslateCues(
            IReadOnlyList<Cue> cues, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken) =>
            Task.FromResult<Dictionary<int, string>?>(Results);
    }

    [Fact]
    public async Task ChatGptBatch_StopsBeforeSymbolOnlyCue()
    {
        var rows = MakeRows("Hello.", "Goodbye.", "…");
        using var translator = new FixedCuesChatGptTranslator
        {
            Results = new Dictionary<int, string> { [1] = "Hej.", [2] = "Farvel.", [3] = "Unexpected" },
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows, new TranslationPair("English", "en"), new TranslationPair("Danish", "da"),
            0, translator, false, TestContext.Current.CancellationToken);

        Assert.Equal(2, count);
        Assert.Empty(rows[2].TranslatedText);
    }

    // ChatGPT's batch path: each cue's reply is laid out against its own row's source.
    [Fact]
    public async Task ChatGptBatch_KeepsOneSpeakerPerLineForADialogueSource()
    {
        var rows = MakeRows(TwoSpeakerSource.ReplaceLineEndings(), "几点？");
        using var translator = new FixedCuesChatGptTranslator
        {
            Results = new Dictionary<int, string> { [1] = TwoSpeakersMerged, [2] = "What time?" },
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Source", "zh"),
            new TranslationPair("English", "en"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal(TwoSpeakersOnTwoLines.ReplaceLineEndings(), rows[0].TranslatedText);
        Assert.Equal("What time?", rows[1].TranslatedText);
    }

    [Fact]
    public void RebalanceLines_SkipsCjkTargets()
    {
        var previousMaxLines = Configuration.Settings.General.MaxNumberOfLines;
        Configuration.Settings.General.MaxNumberOfLines = 2;
        try
        {
            var input = "一" + Environment.NewLine + "二" + Environment.NewLine + "三";
            Assert.Equal(input, MergeAndSplitHelper.RebalanceLines(input, new TranslationPair("Chinese", "zh")));
        }
        finally
        {
            Configuration.Settings.General.MaxNumberOfLines = previousMaxLines;
        }
    }
    // Issue #14803: a sentence spread over two continuous rows. An engine that keeps line
    // breaks (DeepL) gets the row boundary as a line break and hands it back at the matching
    // place in the translation, so the reply is split on it instead of by the length and
    // duration heuristics, which cut it at the first comma and left row 2 with five words for
    // 2.2 seconds and row 3 with twenty for 2.9.
    private sealed class LineBreakPreservingTranslator : IAutoTranslator, ILineBreakPreservingTranslator
    {
        public string Result { get; set; } = string.Empty;
        public string SentText { get; private set; } = string.Empty;

        public string Name => "LineBreakPreservingTranslator";
        public string Url => "https://example.com";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        public void Initialize()
        {
        }

        public List<TranslationPair> GetSupportedSourceLanguages() => new() { new TranslationPair("English", "en") };

        public List<TranslationPair> GetSupportedTargetLanguages() => new() { new TranslationPair("Dutch", "nl") };

        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            SentText = text;
            return Task.FromResult(Result);
        }
    }

    private static ObservableCollection<TranslateRow> MakeIssue14803Rows()
    {
        return new ObservableCollection<TranslateRow>
        {
            new() { Number = 1, Show = TimeSpan.FromMilliseconds(220), Hide = TimeSpan.FromMilliseconds(1660), Text = "Tell me about Jonathan Gower." },
            new() { Number = 2, Show = TimeSpan.FromMilliseconds(1780), Hide = TimeSpan.FromMilliseconds(4020), Text = "I wrapped him up in a rug," + Environment.NewLine + "and I dug a hole for him" },
            new() { Number = 3, Show = TimeSpan.FromMilliseconds(4140), Hide = TimeSpan.FromMilliseconds(7076), Text = "in that little patch of wasteland" + Environment.NewLine + "just behind the repair shop." },
        };
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_LineBreakPreservingEngineGetsRowBoundaryAsLineBreak()
    {
        var rows = MakeIssue14803Rows();
        var translator = new LineBreakPreservingTranslator
        {
            // What DeepL answers for the request asserted below (split_sentences=nonewlines).
            Result = "Vertel me eens over Jonathan Gower." + Environment.NewLine +
                     "Ik heb hem in een tapijt gewikkeld," + Environment.NewLine +
                     "en ik heb een gat voor hem gegraven" + Environment.NewLine +
                     "op dat kleine stukje braakliggend terrein vlak achter de reparatiewerkplaats.",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Dutch", "nl"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        // Row 2 keeps its own break (line 1 ends in a comma), row 3 is un-broken before sending.
        Assert.Equal(
            "Tell me about Jonathan Gower." + Environment.NewLine +
            "I wrapped him up in a rug," + Environment.NewLine +
            "and I dug a hole for him" + Environment.NewLine +
            "in that little patch of wasteland just behind the repair shop.",
            translator.SentText);

        Assert.Equal(3, count);
        Assert.Equal("Vertel me eens over Jonathan Gower.", rows[0].TranslatedText);
        Assert.Equal("Ik heb hem in een tapijt gewikkeld," + Environment.NewLine + "en ik heb een gat voor hem gegraven", rows[1].TranslatedText);
        Assert.Equal("op dat kleine stukje braakliggend" + Environment.NewLine + "terrein vlak achter de reparatiewerkplaats.", rows[2].TranslatedText);
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_LineBreakPreservingEngineThatDropsTheBreakStillFillsEveryRow()
    {
        var rows = MakeIssue14803Rows();
        var translator = new LineBreakPreservingTranslator
        {
            Result = "Vertel me eens over Jonathan Gower." + Environment.NewLine +
                     "Ik heb hem in een tapijt gewikkeld, en ik heb een gat voor hem gegraven op dat stukje braakliggend terrein vlak achter de garage.",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Dutch", "nl"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(3, count);
        Assert.All(rows, r => Assert.False(string.IsNullOrWhiteSpace(r.TranslatedText)));
        Assert.Equal(translator.Result.Replace(Environment.NewLine, " "), string.Join(" ", rows.Select(r => r.TranslatedText.Replace(Environment.NewLine, " "))));
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_OtherEnginesStillGetTheSentenceOnOneLine()
    {
        var rows = MakeIssue14803Rows();
        var sent = string.Empty;
        var translator = new CapturingTranslator(text => sent = text)
        {
            Result = "Vertel me eens over Jonathan Gower." + Environment.NewLine +
                     "Ik heb hem in een tapijt gewikkeld, en ik heb een gat voor hem gegraven op dat stukje braakliggend terrein vlak achter de garage.",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Dutch", "nl"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Contains("for him in that little patch", sent);
        Assert.Equal(3, count);
    }

    // The batch prompt must carry the text itself, not \uXXXX escapes of it.
    [Fact]
    public void ChatGptCues_SerializeNonAsciiAndTagsUnescaped()
    {
        var text = "Hej, hvordan går det? <i>こんにちは</i> Привет & 'ok' \"quoted\"";
        var cues = new[] { new ChatGptTranslate.Cue(7, text) };

        var json = ChatGptTranslate.SerializeCues(cues);

        Assert.DoesNotContain("\\u", json);
        Assert.Contains("går", json);
        Assert.Contains("<i>こんにちは</i>", json);
        Assert.Contains("\\\"quoted\\\"", json);
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(json), ChatGptTranslate.GetSerializedCuesByteCount(cues));
        var roundTrip = System.Text.Json.JsonSerializer.Deserialize<ChatGptTranslate.Cue[]>(json);
        Assert.Equal(text, Assert.Single(roundTrip!).Text);
    }

    // Issue #15602: ChatGPT gets the rows of a sentence as lines too, so its words stay in the
    // row whose timing they belong to.
    [Fact]
    public void ChatGpt_IsLineBreakPreserving()
    {
        Assert.True(typeof(ILineBreakPreservingTranslator).IsAssignableFrom(typeof(ChatGptTranslate)));
    }

    // Issue #15602: the reply kept the row boundaries but changed the sentence punctuation, so
    // the punctuation split fails and the line-count split takes over - it must deal the lines
    // back out to the rows, not re-cut the sentence by length ("namens" moved into row 1).
    [Fact]
    public async Task MergeAndTranslateIfPossible_LineBreakPreservingEngineChangedPunctuationKeepsRowBoundaries()
    {
        var rows = new ObservableCollection<TranslateRow>
        {
            new() { Number = 1, Show = TimeSpan.FromMilliseconds(0), Hide = TimeSpan.FromMilliseconds(1500), Text = "And I have this boy" },
            new() { Number = 2, Show = TimeSpan.FromMilliseconds(1600), Hide = TimeSpan.FromMilliseconds(2400), Text = "named Time" },
            new() { Number = 3, Show = TimeSpan.FromMilliseconds(2500), Hide = TimeSpan.FromMilliseconds(5500), Text = "who also auditioned and did an amazing job." },
        };
        var translator = new LineBreakPreservingTranslator
        {
            Result = "Und ich habe da diesen Jungen" + Environment.NewLine +
                     "namens Time." + Environment.NewLine +
                     "Er hat ebenfalls vorgesprochen und einen tollen Job gemacht.",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("German", "de"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal("And I have this boy" + Environment.NewLine + "named Time" + Environment.NewLine + "who also auditioned and did an amazing job.", translator.SentText);
        Assert.Equal(3, count);
        Assert.Equal("Und ich habe da diesen Jungen", rows[0].TranslatedText);
        Assert.Equal("namens Time.", rows[1].TranslatedText);
        Assert.Equal("Er hat ebenfalls vorgesprochen und einen tollen Job gemacht.", rows[2].TranslatedText.Replace(Environment.NewLine, " "));
    }

    // Issue #16555: an LLM folded two request lines into one and padded the end with a copy of
    // the first line's translation, so the line count still matched and every row after the
    // fold got its neighbour's translation, the last row a duplicate of the first.
    [Fact]
    public async Task MergeAndTranslateIfPossible_RejectsShiftedReplyPaddedWithDuplicate()
    {
        MergeAndSplitHelper.MergeSplitProblems = false;
        var nl = Environment.NewLine;
        var rows = MakeRows(
            "You know that I would do" + nl + "everything for you. If you are",
            "always that nice to me I" + nl + "will give you everything I have.",
            "Come on. You don't know how beautiful this is.",
            "I'm also very careful. You see?",
            "It only hurts the first time.",
            "Do you like it?");
        var first = "Du weißt, dass ich alles für dich tun würde. Wenn du immer so nett zu mir bist, gebe ich dir alles, was ich habe.";
        var reply = string.Join(nl,
            first,
            "Komm schon. Du weißt nicht, wie schön das ist. Ich bin auch sehr vorsichtig. Verstehst du?",
            "Es tut nur beim ersten Mal weh.",
            "Gefällt es dir?",
            first);

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("German", "de"),
            0,
            new FixedResultTranslator { Result = reply },
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(0, count);
        Assert.All(rows, r => Assert.Equal(string.Empty, r.TranslatedText));
    }

    private sealed class CapturingTranslator : IAutoTranslator
    {
        private readonly Action<string> _onTranslate;

        public CapturingTranslator(Action<string> onTranslate)
        {
            _onTranslate = onTranslate;
        }

        public string Result { get; set; } = string.Empty;
        public string Name => "CapturingTranslator";
        public string Url => "https://example.com";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        public void Initialize()
        {
        }

        public List<TranslationPair> GetSupportedSourceLanguages() => new() { new TranslationPair("English", "en") };

        public List<TranslationPair> GetSupportedTargetLanguages() => new() { new TranslationPair("Dutch", "nl") };

        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            _onTranslate(text);
            return Task.FromResult(Result);
        }
    }

    // Issue #14866: DeepL renders an English "…" as «…» in Italian. The split cut row 309 at
    // the period inside the quote but only knew "…" and “…” as closing quotes, so the » was
    // left behind and became the first line of row 310 - and again for row 311 into 312.
    private static ObservableCollection<TranslateRow> MakeIssue14866Rows()
    {
        var nl = Environment.NewLine;
        return new ObservableCollection<TranslateRow>
        {
            new() { Number = 308, Show = TimeSpan.Parse("00:20:23.458"), Hide = TimeSpan.Parse("00:20:26.166"), Text = "\"never having seen the beauty" + nl + "of my sky behind Mount." },
            new() { Number = 309, Show = TimeSpan.Parse("00:20:26.250"), Hide = TimeSpan.Parse("00:20:28.625"), Text = "\"Perhaps a single glance" + nl + "would have quelled her fire.\"" },
            new() { Number = 310, Show = TimeSpan.Parse("00:20:29.041"), Hide = TimeSpan.Parse("00:20:30.125"), Text = "Yo-yo's sleeping." },
            new() { Number = 311, Show = TimeSpan.Parse("00:20:30.208"), Hide = TimeSpan.Parse("00:20:32.417"), Text = "\"Never having seen the beauty" + nl + "of my sky behind Mount.\"" },
            new() { Number = 312, Show = TimeSpan.Parse("00:20:32.500"), Hide = TimeSpan.Parse("00:20:34.750"), Text = "I think that's where Bianchi was born." },
            new() { Number = 313, Show = TimeSpan.Parse("00:20:34.834"), Hide = TimeSpan.Parse("00:20:37.750"), Text = "I got an idea." + nl + "Why don't we all go to Mount?" },
        };
    }

    [Theory]
    [InlineData("\u00AB", "\u00BB")] // «…» Italian, Spanish, Russian
    [InlineData("\u00AB", "\u00A0\u00BB")] // « … » French, no-break space before the closing guillemet
    [InlineData("\u00BB", "\u00AB")] // »…« German, Danish
    [InlineData("\u201E", "\u201C")] // „…“ German
    [InlineData("\u2018", "\u2019")] // ‘…’ single curly quotes
    public async Task MergeAndTranslateIfPossible_ClosingQuoteOfAnyStyleStaysWithItsRow(string open, string close)
    {
        using var _ = new FixedAbbreviations(NoAbbreviations);
        var nl = Environment.NewLine;
        var translator = new LineBreakPreservingTranslator
        {
            Result = string.Join(nl,
                open + "senza aver mai visto la bellezza", "del mio cielo dietro il Monte.",
                open + "Forse un solo sguardo", "avrebbe placato il suo fuoco." + close,
                "Yo-yo sta dormendo.",
                open + "Senza aver mai visto la bellezza", "del mio cielo dietro il Monte." + close,
                "Credo che sia lì che è nato Bianchi.",
                "Mi è venuta un'idea.", "Perché non andiamo tutti al Monte?"),
        };
        var rows = MakeIssue14866Rows();

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("English", "en"),
            new TranslationPair("Italian", "it"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        // The line re-breaking downstream may turn the French no-break space into a plain one;
        // what matters here is which row the quote lands in.
        static string PlainSpaces(string text) => text.Replace('\u00A0', ' ');

        Assert.Equal(6, count);
        Assert.EndsWith(PlainSpaces("fuoco." + close), PlainSpaces(rows[1].TranslatedText));
        Assert.Equal("Yo-yo sta dormendo.", rows[2].TranslatedText);
        Assert.EndsWith(PlainSpaces("Monte." + close), PlainSpaces(rows[3].TranslatedText));
        Assert.Equal("Credo che sia lì che è nato Bianchi.", rows[4].TranslatedText);
    }

    // The same quote styles on the source side: a row ending in ".»" is a finished sentence,
    // so the next row is not glued on as its continuation, and the split anchors on the period
    // rather than on a guillemet the engine will not echo.
    [Fact]
    public async Task MergeAndTranslateIfPossible_GuillemetQuotedSourceRowsAnchorOnThePunctuationInside()
    {
        using var _ = new FixedAbbreviations(NoAbbreviations);
        var nl = Environment.NewLine;
        var rows = MakeRows(
            "\u00ABForse un solo sguardo" + nl + "avrebbe placato il suo fuoco.\u00BB",
            "Yo-yo sta dormendo.",
            "Credo che sia lì che è nato Bianchi.");
        var translator = new FixedResultTranslator
        {
            Result = "\"Perhaps a single glance would have quelled her fire.\" Yo-yo's sleeping. I think that's where Bianchi was born.",
        };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Italian", "it"),
            new TranslationPair("English", "en"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Equal("\"Perhaps a single glance would have quelled her fire.\"", rows[0].TranslatedText.Replace(nl, " "));
        Assert.Equal("Yo-yo's sleeping.", rows[1].TranslatedText);
        Assert.Equal("I think that's where Bianchi was born.", rows[2].TranslatedText);
    }

    // Translation models often merge a two-speaker cue into one line with both tags kept. The
    // re-break by length put the second tag mid-line; it now lands before the tag, as before a dash.
    [Fact]
    public void RebalanceLines_BreaksAMergedTwoSpeakerLineBeforeTheSecondTag()
    {
        var merged = "Inspector: I can hear it quite clearly, the wall is thin. Erik: Don't open that door.";

        var rebalanced = MergeAndSplitHelper.RebalanceLines(merged, new TranslationPair("English", "en"));

        Assert.Equal("Inspector: I can hear it quite clearly, the wall is thin." + Environment.NewLine + "Erik: Don't open that door.", rebalanced);
    }

    [Fact]
    public async Task MergeAndTranslateIfPossible_MergedTwoSpeakerCueIsSplitAtTheSecondTag()
    {
        var rows = MakeRows("探长：我听得很清楚，墙很薄。" + Environment.NewLine + "埃里克：别开那扇门。");
        var translator = new FixedResultTranslator { Result = "Inspector: I can hear it quite clearly, the wall is thin. Erik: Don't open that door." };

        var count = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
            rows,
            new TranslationPair("Chinese", "zh"),
            new TranslationPair("English", "en"),
            0,
            translator,
            forceSingleLineMode: false,
            CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal("Inspector: I can hear it quite clearly, the wall is thin." + Environment.NewLine + "Erik: Don't open that door.", rows[0].TranslatedText);
    }
}

