using Nikse.SubtitleEdit.UiLogic.Ocr;

namespace LibUiLogicTests.Ocr;

/// <summary>
/// ItalicTextMerger turns the matched glyphs' Italic flags into italic tags, word by word.
/// Punctuation must not vote: a hyphen trained from italic text matches an upright hyphen with no
/// wrong pixels, so dialog dashes came out as "&lt;i&gt;-&lt;/i&gt;" and ". . ." as italic (#14886).
/// </summary>
public class ItalicTextMergerTests
{
    /// <summary>One glyph per character of <paramref name="text"/>; an 'i' in <paramref name="italicMask"/> marks that glyph italic.</summary>
    private static List<NOcrChar> Chars(string text, string italicMask)
    {
        Assert.Equal(text.Length, italicMask.Length);
        var list = new List<NOcrChar>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            list.Add(new NOcrChar { Text = text[i].ToString(), Italic = italicMask[i] == 'i' });
        }

        return list;
    }

    [Fact]
    public void UprightSpeakerCueDoesNotSplitItalicSpeechAtComma()
    {
        var chars = Chars("[radio] Yes, sir.", "........iii..iii.");
        Assert.Equal("[radio] <i>Yes, sir.</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ItalicHyphenInUprightDialogLineIsNotTagged()
    {
        var chars = Chars("- Where are you?", "i...............");

        Assert.Equal("- Where are you?", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void UprightHyphenInItalicLineStaysInsideTag()
    {
        var chars = Chars("- Hello?", "..iiiiii");

        Assert.Equal("<i>- Hello?</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ItalicDotsBetweenUprightWordsAreNotTagged()
    {
        var chars = Chars("Link. . . Here", "......i.i.....");

        Assert.Equal("Link. . . Here", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TrailingItalicPunctuationFollowsPreviousWord()
    {
        var chars = Chars("Rule one. . .", "..........i.i");

        Assert.Equal("Rule one. . .", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void SpacedColonAfterUprightSpeakerStaysOutsideItalic()
    {
        // The colon is its own word, and it must follow the upright speaker name, not the italic speech after it.
        var chars = Chars("MAN 1 : Hey, you", "......iiiiiiiiii");

        Assert.Equal("MAN 1 : <i>Hey, you</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void SpacedQuestionMarkAfterItalicWordStaysInsideItalic()
    {
        var chars = Chars("Really ? No", "iiiiii.i...");

        Assert.Equal("<i>Really ?</i> No", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void LeadingDashStillFollowsNextWord()
    {
        var chars = Chars("Yes\n- Go", "...i..ii");

        Assert.Equal("Yes\n<i>- Go</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void PunctuationDoesNotFollowWordOnNextLine()
    {
        var chars = Chars("Wait ...\nthere", ".....iii.iiiii");

        Assert.Equal("Wait ...\n<i>there</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void UnknownGlyphsDoNotOutvoteItalicLetters()
    {
        // "*" is an unmatched glyph and never italic.
        var chars = Chars("go wh***", "ii.ii...");

        Assert.Equal("<i>go wh***</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TiedWordFollowsUprightContext()
    {
        // "on" has one italic and one upright glyph.
        var chars = Chars("Go on home", "...i......");

        Assert.Equal("Go on home", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TiedWordFollowsItalicContext()
    {
        var chars = Chars("Go on home", "iii.iiiiii");

        Assert.Equal("<i>Go on home</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TiedElisionWordResolvedItalicSplitsUprightEdges()
    {
        // "l'Artemis." ties (4 italic / 4 upright letters) and follows italic "Go":
        // like a majority-italic word, its upright elision and period stay outside.
        var chars = Chars("Go l'Artemis.", "ii...ii..ii..");

        Assert.Equal("<i>Go</i> l'<i>Artemis</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TiedElisionWordResolvedUprightStaysWhole()
    {
        // Same tie, but the preceding word is upright: no edge split, no tags at all.
        var chars = Chars("Go l'Artemis.", ".....ii..ii..");

        Assert.Equal("Go l'Artemis.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void MixedLineKeepsItalicWord()
    {
        var chars = Chars("Hello world", "......iiiii");

        Assert.Equal("Hello <i>world</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void RomanElisionAndPeriodStayOutsideItalicName()
    {
        // #16367: only "Artemis" is italic; the roman elision "l'" and sentence period
        // attached to it must not be swallowed by its italic tag.
        var chars = Chars("- On manque de marins sur l'Artemis.", new string('.', 28) + "iiiiiii" + ".");

        Assert.Equal("- On manque de marins sur l'<i>Artemis</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void IdeographicFullStopOnStandaloneItalicWordStaysInside()
    {
        // Per-line rule (#16367 maintainer follow-up): a standalone fully-italic
        // line keeps all punctuation inside, even when flagged upright.
        var chars = Chars("東京。", "ii.");

        Assert.Equal("<i>東京。</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ArabicQuestionMarkOnStandaloneItalicWordStaysInside()
    {
        var chars = Chars("سلام؟", "iiii.");

        Assert.Equal("<i>سلام؟</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void FullyItalicLineWithUprightPunctuationStaysOneSpan()
    {
        var chars = Chars("Hello, world!", "iiiii..iiiii.");

        Assert.Equal("<i>Hello, world!</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void MixedLineUprightPunctuationStaysOutsideItalicWord()
    {
        var chars = Chars("See Artemis.", "....iiiiiii.");

        Assert.Equal("See <i>Artemis</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void MixedLineIdeographicFullStopStaysOutsideItalicWord()
    {
        var chars = Chars("See 東京。", "....ii.");

        Assert.Equal("See <i>東京</i>。", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void MixedLineArabicQuestionMarkStaysOutsideItalicWord()
    {
        var chars = Chars("See سلام؟", "....iiii.");

        Assert.Equal("See <i>سلام</i>؟", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void MixedLineAsteriskStaysInsideItalicWord()
    {
        // The "*" unknown-glyph exception also holds on mixed-format lines.
        var chars = Chars("See Artemis*", "....iiiiiii.");

        Assert.Equal("See <i>Artemis*</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void MultilineFullyItalicLineNextToMixedLineHandledPerLine()
    {
        var chars = Chars("Hello, world!\nSee Artemis.", "iiiii..iiiii......iiiiiii.");

        Assert.Equal("<i>Hello, world!</i>\nSee <i>Artemis</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void FullyItalicLineWithFirstLetterMisclassifiedStaysOneSpan()
    {
        // Maintainer follow-up: only "H" is misclassified among the letters; both
        // words resolve italic, so the resolved formatting keeps the whole line
        // in one span instead of trusting the raw glyph flags.
        var chars = Chars("Hello, world!", ".iiii..iiiii.");

        Assert.Equal("<i>Hello, world!</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void FullyItalicLineWithLastLettersMisclassifiedStaysOneSpan()
    {
        var chars = Chars("Hello, world!", "iiii...iiii..");

        Assert.Equal("<i>Hello, world!</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void SingleWordWithMisclassifiedLetterAndUnicodePunctuationStaysInside()
    {
        var chars = Chars("Artemis。", ".iiiiii.");

        Assert.Equal("<i>Artemis。</i>", ItalicTextMerger.MergeWithItalicTags(chars));

        var arabic = Chars("سلام؟", "i.ii.");

        Assert.Equal("<i>سلام؟</i>", ItalicTextMerger.MergeWithItalicTags(arabic));
    }

    [Fact]
    public void MultilineMisclassifiedFullyItalicLineNextToMixedLineHandledPerLine()
    {
        var chars = Chars("Hello, world!\nSee Artemis.", ".iiii..iiiii......iiiiiii.");

        Assert.Equal("<i>Hello, world!</i>\nSee <i>Artemis</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void FullyItalicLineWithNeutralDashBetweenWordsStaysOneSpan()
    {
        var chars = Chars("Hello — world!", "iiiii...iiiii.");

        Assert.Equal("<i>Hello — world!</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void FullyItalicLineWithDialogueDashStaysOneSpan()
    {
        var chars = Chars("- Hello, world!", "..iiiii..iiiii.");

        Assert.Equal("<i>- Hello, world!</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ItalicSentenceMidLine_KeepsClosingQuestionMarkInside()
    {
        // Maintainer repro (#16367 follow-up): the italic sentence after an
        // upright sentence keeps its closing punctuation inside.
        var chars = Chars("Hi Jane. How are you doing?", ".........iii.iii.iii.iiiii.");

        Assert.Equal("Hi Jane. <i>How are you doing?</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ItalicSentenceFirst_KeepsClosingQuestionMarkInside()
    {
        var chars = Chars("How are you doing? Fine, thanks.", "iii.iii.iii.iiiii...............");

        Assert.Equal("<i>How are you doing?</i> Fine, thanks.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ItalicSentenceMidLineWithUnicodePunctuation_KeepsClosingMarkInside()
    {
        var chars = Chars("Hi Jane。 How are you doing？", ".........iii.iii.iii.iiiii.");

        Assert.Equal("Hi Jane。 <i>How are you doing？</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ItalicSentenceWithMisclassifiedLetter_KeepsClosingMarkInside()
    {
        var chars = Chars("Hi Jane. How are you doing?", "..........ii.iii.iii.iiiii.");

        Assert.Equal("Hi Jane. <i>How are you doing?</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TwoItalicSentencesOnOneLine_BothKeepClosingPunctuationInside()
    {
        var chars = Chars("How are you? I am fine.", "iii.iii.iii..i.ii.iiii.");

        Assert.Equal("<i>How are you? I am fine.</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void MultilineItalicSentenceThenMixedLine_HandledPerSentenceAndLine()
    {
        var chars = Chars("How are you doing? Fine.\nSee Artemis.", "iii.iii.iii.iiiii............iiiiiii.");

        Assert.Equal("<i>How are you doing?</i> Fine.\nSee <i>Artemis</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void UprightAsteriskOnItalicWordStaysInside()
    {
        // "*" is the unknown-glyph placeholder and is never italic-matched,
        // so it must keep the word verdict even when flagged upright (#14886).
        var chars = Chars("Artemis*", "iiiiiii.");

        Assert.Equal("<i>Artemis*</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Theory]
    [InlineData("l'Artemis", "l'")]
    [InlineData("d'Artemis", "d'")]
    [InlineData("qu'Artemis", "qu'")]
    [InlineData("l’Artemis", "l’")]
    public void UprightElisionPrefixOnItalicWordStaysOutside(string text, string elision)
    {
        var chars = Chars(text, new string('.', elision.Length) + "iiiiiii");

        Assert.Equal(elision + "<i>Artemis</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Theory]
    [InlineData("l'")]
    [InlineData("qu'")]
    [InlineData("l’")]
    public void CombinedElisionGlyphStaysOutsideItalicWord(string elisionGlyph)
    {
        // One upright glyph holding the whole elision opts out as a unit.
        var chars = new List<NOcrChar> { new NOcrChar { Text = elisionGlyph, Italic = false } };
        foreach (var c in "Artemis")
        {
            chars.Add(new NOcrChar { Text = c.ToString(), Italic = true });
        }

        Assert.Equal(elisionGlyph + "<i>Artemis</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void CombinedElisionGlyphFlaggedItalicStaysInsideItalicWord()
    {
        var chars = new List<NOcrChar> { new NOcrChar { Text = "l'", Italic = true } };
        foreach (var c in "Artemis")
        {
            chars.Add(new NOcrChar { Text = c.ToString(), Italic = true });
        }

        Assert.Equal("<i>l'Artemis</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void AttachedUprightDashAndPeriodOnFullyItalicLineStayInside()
    {
        // Single fully-italic line: per-line rule keeps edge punctuation inside.
        var chars = Chars("-Artemis.", ".iiiiiii.");

        Assert.Equal("<i>-Artemis.</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ItalicFlaggedLeadingDashStaysInsideItalicWord()
    {
        var chars = Chars("-Artemis", "iiiiiiii");

        Assert.Equal("<i>-Artemis</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Theory]
    [InlineData(".")]
    [InlineData(",")]
    [InlineData("!")]
    [InlineData("?")]
    public void TrailingUprightPunctuationOnFullyItalicLineStaysInside(string punctuation)
    {
        var chars = Chars("Artemis" + punctuation, "iiiiiii.");

        Assert.Equal("<i>Artemis" + punctuation + "</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TrailingItalicFlaggedPunctuationStaysInsideItalicWord()
    {
        var chars = Chars("Artemis.", "iiiiiiii");

        Assert.Equal("<i>Artemis.</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ItalicPunctuationOnUprightWordDoesNotStartTag()
    {
        // Symmetric #14886 case: punctuation never votes and never gets a tag of its own.
        var chars = Chars("Hi.", "..i");

        Assert.Equal("Hi.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ApostropheBetweenItalicLettersStaysInsideItalicWord()
    {
        var chars = Chars("don't", "iii.i");

        Assert.Equal("<i>don't</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Theory]
    [InlineData(".iiii")]
    [InlineData("iiii.")]
    public void MisflaggedEdgeLetterKeepsItalicWordVerdict(string italicMask)
    {
        // A single upright letter at a word edge is smoothing territory for the vote,
        // unlike punctuation or an elision prefix: the word stays wholly italic.
        var chars = Chars("Hello", italicMask);

        Assert.Equal("<i>Hello</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void UnknownGlyphsBeforeItalicWordStayInsideTag()
    {
        // "*" is an unmatched glyph (never italic), so it inherits the word verdict
        // instead of following its own flag like real punctuation (#14886).
        var chars = Chars("***Artemis", "...iiiiiii");

        Assert.Equal("<i>***Artemis</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Theory]
    [InlineData("Hi… Hello!", "....iiiii.", "Hi… <i>Hello!</i>")]
    [InlineData("「東京。」 Hello!", "......iiiii.", "「東京。」 <i>Hello!</i>")]
    [InlineData("-Dr. Jones.", ".....iiiii.", "-Dr. <i>Jones</i>.")]
    [InlineData("Hi. Jones.", "....iiiii.", "Hi. <i>Jones.</i>")]
    [InlineData("See St. Louis.", "........iiiii.", "See St. <i>Louis</i>.")]
    [InlineData("See Dr. Jones.", "........iiiii.", "See Dr. <i>Jones</i>.")]
    [InlineData("東京。大阪。", "...ii.", "東京。<i>大阪。</i>")]
    [InlineData("「東京！」大阪。", ".ii.....", "<i>「東京！」</i>大阪。")]
    [InlineData("東京。「大阪？」", "....ii..", "東京。<i>「大阪？」</i>")]
    [InlineData("See 3.14.", "....i.ii.", "See <i>3.14</i>.")]
    public void SentenceBoundariesRespectPunctuationAndTitles(string text, string mask, string expected)
    {
        Assert.Equal(expected, ItalicTextMerger.MergeWithItalicTags(Chars(text, mask)));
    }

    [Theory]
    [InlineData("nl", "Dhr. <i>Jones</i>.")]
    [InlineData("nld", "Dhr. <i>Jones</i>.")]
    [InlineData("nld_latn", "Dhr. <i>Jones</i>.")]
    [InlineData("nl-Latn-NL", "Dhr. <i>Jones</i>.")]
    [InlineData("nl-NL", "Dhr. <i>Jones</i>.")]
    [InlineData("en", "Dhr. <i>Jones.</i>")]
    public void UsesAbbreviationsForTheOcrLanguage(string language, string expected)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Dictionaries");
        var abbreviations = ItalicTextMerger.LoadAbbreviations(folder, language);
        var chars = Chars("Dhr. Jones.", ".....iiiii.");
        var binary = chars.ConvertAll(ch => new BinaryOcrMatcher.CompareMatch(ch.Text, ch.Italic, 0, null));

        Assert.Equal(expected, ItalicTextMerger.MergeWithItalicTags(chars, abbreviations));
        Assert.Equal(expected, ItalicTextMerger.MergeWithItalicTags(binary, abbreviations));
    }

    [Fact]
    public void TaggedAbbreviationDoesNotStartANewSentence()
    {
        var chars = Chars("See  Jones.", ".....iiiii.");
        chars.Insert(4, new NOcrChar { Text = "<i>Dr.</i>" });

        Assert.Equal("See <i>Dr. Jones</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void RegionalAbbreviationsSupplementBaseListAndReloadOnNextRun()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "en_abbreviations.xml"), "<Abbreviations><Item>Dr.</Item></Abbreviations>");
            var regional = Path.Combine(folder.FullName, "en_GB_abbreviations.xml");
            File.WriteAllText(regional, "<Abbreviations><Item>Abc.</Item></Abbreviations>");
            var abbreviations = ItalicTextMerger.LoadAbbreviations(folder.FullName, "en-gb");
            var chars = Chars("Abc. Jones.", ".....iiiii.");

            Assert.Contains("Dr.", abbreviations);
            Assert.Equal("Abc. <i>Jones</i>.", ItalicTextMerger.MergeWithItalicTags(chars, abbreviations));
            File.Delete(regional);
            var reloaded = ItalicTextMerger.LoadAbbreviations(folder.FullName, "en_GB");
            Assert.Equal("Abc. <i>Jones.</i>", ItalicTextMerger.MergeWithItalicTags(chars, reloaded));
            Assert.Contains("Dr.", ItalicTextMerger.LoadAbbreviations(folder.FullName, "nl"));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void TaggedGlyphDoesNotDisableEdgeSplitting()
    {
        var chars = Chars("See Armis.", "....iiiii.");
        chars.Insert(6, new NOcrChar { Text = "<i>te</i>", Italic = true });

        Assert.Equal("See <i>Artemis</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void ExplicitUprightRunMakesSentenceMixed()
    {
        var chars = Chars("Go home.", "ii.iiii.");
        chars.Insert(2, new NOcrChar { Text = "<i>o</i>d" });

        Assert.Equal("<i>Goo</i>d <i>home</i>.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void SentenceEndingInsideTaggedGlyphStartsNewSentence()
    {
        var chars = Chars("See  Hello!", ".....iiiii.");
        chars.Insert(4, new NOcrChar { Text = "<i>it.</i>" });

        Assert.Equal("See <i>it. Hello!</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void FullyTaggedWordKeepsClosingPunctuation()
    {
        var chars = Chars("!", ".");
        chars.Insert(0, new NOcrChar { Text = "<i>Hello</i>" });

        Assert.Equal("<i>Hello!</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void BinaryOcrMatchesUseSameRules()
    {
        var chars = new List<BinaryOcrMatcher.CompareMatch>
        {
            new("-", true, 0, null),
            new(" ", false, 0, null),
            new("H", false, 0, null),
            new("i", false, 0, null),
            new(".", true, 0, null),
        };

        Assert.Equal("- Hi.", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TaggedGlyphInItalicWordSplitsTheTag()
    {
        // One glyph trained as "<i>i</i>t": italic i joined to an upright t, inside italic text.
        var chars = Chars("ya ?", "ii.i");
        chars.Insert(3, new NOcrChar { Text = "<i>i</i>t", Italic = true });

        Assert.Equal("<i>ya i</i>t<i>?</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TaggedGlyphInUprightWordKeepsOnlyItsOwnItalic()
    {
        var chars = Chars("No ", "...");
        chars.Add(new NOcrChar { Text = "<i>i</i>t", Italic = false });

        Assert.Equal("No <i>i</i>t", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    [Fact]
    public void TaggedGlyphDoesNotVoteAndIgnoresTagCase()
    {
        // The tagged glyph is flagged upright, but only "ab" votes, so "c" stays italic.
        var chars = Chars("ab", "ii");
        chars.Add(new NOcrChar { Text = "x<I>y</I>", Italic = false });
        chars.Add(new NOcrChar { Text = "c", Italic = false });

        Assert.Equal("<i>ab</i>x<i>yc</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }
}
