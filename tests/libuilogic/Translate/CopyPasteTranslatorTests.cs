using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Translate;

namespace LibUiLogicTests.Translate;

public class CopyPasteTranslatorTests
{
    private const string Separator = "@";

    private static List<Paragraph> MakeParagraphs(params string[] texts)
    {
        var paragraphs = new List<Paragraph>();
        for (var i = 0; i < texts.Length; i++)
        {
            paragraphs.Add(new Paragraph(texts[i], i * 2000, i * 2000 + 1500));
        }

        return paragraphs;
    }

    [Theory]
    [InlineData("Bonjour\n@\nAu revoir\n@\n...")]
    [InlineData("…\n@\nBonjour\n@\nAu revoir")]
    public void MovedPlaceholder_PreservesDialogueAndMusicCue(string translated)
    {
        var translator = new CopyPasteTranslator(MakeParagraphs("Hello", "♪", "Bye"), Separator);
        var block = SingleBlock(translator);

        Assert.Equal((2, 2), translator.GetSegmentCounts(translated, block));
        Assert.Equal(new[] { "Bonjour", "♪", "Au revoir" }, translator.GetTranslationResult("", translated, block));
    }

    [Fact]
    public void MissingPlaceholderWithExtraDialogue_ReportsMismatch()
    {
        var translator = new CopyPasteTranslator(MakeParagraphs("Hello", "", "Bye"), Separator);
        var block = SingleBlock(translator);

        Assert.Equal((3, 2), translator.GetSegmentCounts("Bonjour\n@\nAu\n@\nrevoir", block));
    }

    [Fact]
    public void TruncatedDeepLBlock_ReportsMissingCuesBeforeAlignment()
    {
        var paragraphs = MakeParagraphs(Enumerable.Range(1, 24).Select(i => $"Original subtitle {i}.").ToArray());
        var translator = new CopyPasteTranslator(paragraphs, "(...)");
        var translated = string.Join("\n(...)\n", Enumerable.Range(1, 13).Select(i => $"Untertitel {i}."))
            + "\n(...)\nFreust du dich schon auf...\n\nÜbersetzt mit DeepL.com (kostenlose Version)";

        Assert.Equal((14, 24), translator.GetSegmentCounts(translated, SingleBlock(translator)));
    }

    [Theory]
    [InlineData("\n", "Übersetzt mit DeepL.com (kostenlose Version)")]
    [InlineData("\r\n", "Translated with DeepL.com (free version)")]
    public void DeepLFooter_RemovedFromCompleteTranslation(string newline, string footer)
    {
        var translator = new CopyPasteTranslator(MakeParagraphs("Hello.", "Goodbye."), Separator);
        var translated = string.Join(newline, "Hallo.", Separator, "Tschüss.", "", footer, "");
        var block = SingleBlock(translator);
        Assert.Equal((2, 2), translator.GetSegmentCounts(translated, block));
        Assert.Equal(new[] { "Hallo.", "Tschüss." }, translator.GetTranslationResult("", translated, block));
    }

    [Theory]
    [InlineData("\n", "Translated with DeepL.com (free version)")]
    [InlineData("\r\n", "Übersetzt mit DeepL.com (kostenlose Version)")]
    public void DeepLFooter_AfterSeparatorDoesNotHideMissingTranslation(string newline, string footer)
    {
        var translator = new CopyPasteTranslator(MakeParagraphs("Hello", "Goodbye"), ".");
        var translated = string.Join(newline, "Bonjour", ".", footer);
        var block = SingleBlock(translator);

        Assert.Equal((1, 2), translator.GetSegmentCounts(translated, block));
        Assert.DoesNotContain("DeepL.com", string.Join(" ", translator.GetTranslationResult("", translated, block)));
    }

    [Fact]
    public void DeepLFooter_AloneIsEmpty()
    {
        Assert.Empty(CopyPasteTranslator.RemoveDeepLFooter("Translated with DeepL.com (free version)"));
    }

    [Fact]
    public void DeepLReference_InFinalDialogueIsPreserved()
    {
        const string text = "Bonjour\n.\nVisit DeepL.com (free version)";
        Assert.Equal(text, CopyPasteTranslator.RemoveDeepLFooter(text));
    }

    [Fact]
    public void DeepLReference_InDialogueIsPreserved()
    {
        const string text = "Visit DeepL.com (free version)\n\nAnother paragraph.";
        Assert.Equal(text, CopyPasteTranslator.RemoveDeepLFooter(text));
    }

    [Fact]
    public void Retry_ResumesAtFirstUntranslatedCueAndCountsFullDelimiter()
    {
        var paragraphs = MakeParagraphs("Already done.", new string('a', 220), new string('b', 225), new string('c', 451));
        var translator = new CopyPasteTranslator(paragraphs, "(...)");
        var blocks = translator.BuildBlocks(450, "", 1);
        Assert.Equal(3, blocks.Count);
        Assert.Equal(paragraphs.Skip(1), blocks.SelectMany(b => b.Paragraphs));
        Assert.All(blocks, b => Assert.Single(b.Paragraphs));
    }

    [Fact]
    public void BuildBlocks_ExactFitAndOversizedFirstCue_DoNotProduceEmptyBlocks()
    {
        var paragraphs = MakeParagraphs(new string('a', 500), "First.", "Last.");
        var translator = new CopyPasteTranslator(paragraphs, "(...)");
        var exact = string.Join(Environment.NewLine, "First.", "(...)", "Last.");
        var blocks = translator.BuildBlocks(exact.Length, "", 0);
        Assert.Equal(2, blocks.Count);
        Assert.Single(blocks[0].Paragraphs);
        Assert.Equal(exact, blocks[1].TargetText);
    }

    [Fact]
    public void GetTranslationResult_SecondBlock_DoesNotGetFirstBlocksFormatting()
    {
        var paragraphs = MakeParagraphs(
            "<i>Hello there my good friend</i>",
            "This is the second line.",
            "This is the third line.",
            "This is the fourth line.");
        var translator = new CopyPasteTranslator(paragraphs, Separator);

        var blocks = translator.BuildBlocks(60, string.Empty, 0);
        Assert.Equal(2, blocks.Count);
        Assert.Equal(2, blocks[0].Paragraphs.Count);
        Assert.Equal(2, blocks[1].Paragraphs.Count);

        // Simulate a translation that returns the block text unchanged.
        var firstBlockResult = translator.GetTranslationResult(string.Empty, blocks[0].TargetText, blocks[0]);
        var secondBlockResult = translator.GetTranslationResult(string.Empty, blocks[1].TargetText, blocks[1]);

        Assert.Equal(2, firstBlockResult.Count);
        Assert.StartsWith("<i>", firstBlockResult[0]);
        Assert.EndsWith("</i>", firstBlockResult[0]);

        // The second block starts a fresh formatting sequence - it must not inherit
        // the italics of the first block's first paragraph.
        Assert.Equal(2, secondBlockResult.Count);
        Assert.Equal("This is the third line.", secondBlockResult[0]);
        Assert.Equal("This is the fourth line.", secondBlockResult[1]);
    }

    [Fact]
    public void GetTranslationResult_KeepsAllConsecutiveAssaTagGroups()
    {
        // Reporter's ASSA lines carry several adjacent {\...} groups (e.g.
        // {\pos(960,480)}{\fs-1.5}{\fs75}{\fscx120}{\fsc110}{\fad(0,0)}{\bord0});
        // SetTagsAndReturnTrimmed must strip ALL of them into the formatting
        // (not only the first), so the clipboard text is clean and the
        // re-applied translation keeps every group (#10627).
        var paragraphs = MakeParagraphs(
            "{\\pos(960,480)}{\\fs75}{\\bord0}The World Of Sword And Magic",
            "This is the second line.");
        var translator = new CopyPasteTranslator(paragraphs, Separator);

        var blocks = translator.BuildBlocks(60, string.Empty, 0);
        Assert.Single(blocks);
        Assert.DoesNotContain("{", blocks[0].TargetText);

        var result = translator.GetTranslationResult(string.Empty, blocks[0].TargetText, blocks[0]);
        Assert.Equal(2, result.Count);
        Assert.StartsWith("{\\pos(960,480)}{\\fs75}{\\bord0}", result[0]);
        Assert.Equal("This is the second line.", result[1]);
    }

    [Fact]
    public void GetTranslationResult_SecondBlock_IsNotReplacedByFirstBlocksMusicNotes()
    {
        var paragraphs = MakeParagraphs(
            "♪♪",
            "This is the second line.",
            "This is the third line.",
            "This is the fourth line.");
        var translator = new CopyPasteTranslator(paragraphs, Separator);

        var blocks = translator.BuildBlocks(55, string.Empty, 0);
        Assert.Equal(2, blocks.Count);

        var secondBlockResult = translator.GetTranslationResult(string.Empty, blocks[1].TargetText, blocks[1]);

        // A ♪♪-only paragraph in block 1 sets whole-line replacement formatting; that
        // must never leak into block 2 and overwrite a real translation.
        Assert.DoesNotContain(secondBlockResult, line => line.Contains('♪'));
        Assert.Contains("This is the fourth line.", secondBlockResult);
    }

    private static CopyPasteBlock SingleBlock(CopyPasteTranslator translator)
    {
        var blocks = translator.BuildBlocks(5000, string.Empty, 0);
        Assert.Single(blocks);
        return blocks[0];
    }

    [Fact]
    public void GetTranslationResult_MissingSeparator_SplitsMergedLineAtSentenceEnd()
    {
        var paragraphs = MakeParagraphs(
            "Where are you going?",
            "To the store.",
            "Can I come with you?",
            "Sure, why not.");
        var translator = new CopyPasteTranslator(paragraphs, Separator);
        var block = SingleBlock(translator);

        // The translator dropped the separator between line 2 and line 3.
        var translated = "Hvor skal du hen?\n@\nTil butikken. Må jeg komme med?\n@\nJa, hvorfor ikke.".Replace("\n", Environment.NewLine);
        var result = translator.GetTranslationResult(string.Empty, translated, block);

        Assert.Equal(new[] { "Hvor skal du hen?", "Til butikken.", "Må jeg komme med?", "Ja, hvorfor ikke." }, result);
    }

    [Fact]
    public void GetTranslationResult_ExtraSeparator_MergesSoLaterLinesDoNotShift()
    {
        var paragraphs = MakeParagraphs(
            "I told him the truth, and he left.",
            "OK.",
            "Goodbye.");
        var translator = new CopyPasteTranslator(paragraphs, Separator);
        var block = SingleBlock(translator);

        // The translator split line 1 into two segments.
        var translated = "Jeg fortalte ham sandheden,\n@\nog han gik.\n@\nOK.\n@\nFarvel.".Replace("\n", Environment.NewLine);
        var result = translator.GetTranslationResult(string.Empty, translated, block);

        Assert.Equal(new[] { "Jeg fortalte ham sandheden, og han gik.", "OK.", "Farvel." }, result);
    }

    [Fact]
    public void GetTranslationResult_FullWidthSeparator_IsStillASeparator()
    {
        var paragraphs = MakeParagraphs("Hello.", "Goodbye.");
        var translator = new CopyPasteTranslator(paragraphs, ".");
        var block = SingleBlock(translator);

        var translated = "こんにちは。\n。\nさようなら。".Replace("\n", Environment.NewLine);
        var result = translator.GetTranslationResult(string.Empty, translated, block);

        Assert.Equal(new[] { "こんにちは。", "さようなら。" }, result);
    }

    [Fact]
    public void GetTranslationResult_BlankParagraph_StaysBlankAndOthersLineUp()
    {
        var paragraphs = MakeParagraphs("First line.", "", "Third line.");
        var translator = new CopyPasteTranslator(paragraphs, Separator);
        var block = SingleBlock(translator);

        // The "..." sent for the blank paragraph is dropped by the translator.
        var translated = "Første linje.\n@\nTredje linje.".Replace("\n", Environment.NewLine);
        var result = translator.GetTranslationResult(string.Empty, translated, block);

        Assert.Equal((2, 2), translator.GetSegmentCounts(translated, block));
        Assert.Equal(new[] { "Første linje.", string.Empty, "Tredje linje." }, result);
    }

    [Fact]
    public void GetTranslationResult_TwoMissingSeparators_SplitsIntoThree()
    {
        var paragraphs = MakeParagraphs(
            "Run!",
            "They are coming for us.",
            "Hurry up, go go go!",
            "Wait for me!");
        var translator = new CopyPasteTranslator(paragraphs, Separator);
        var block = SingleBlock(translator);

        var translated = "Løb! De kommer efter os. Skynd dig, af sted!\n@\nVent på mig!".Replace("\n", Environment.NewLine);
        var result = translator.GetTranslationResult(string.Empty, translated, block);

        Assert.Equal(new[] { "Løb!", "De kommer efter os.", "Skynd dig, af sted!", "Vent på mig!" }, result);
    }
}
