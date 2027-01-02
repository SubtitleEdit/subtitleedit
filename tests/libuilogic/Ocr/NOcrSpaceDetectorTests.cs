using Nikse.SubtitleEdit.UiLogic.Ocr;

namespace LibUiLogicTests.Ocr;

/// <summary>
/// Word spaces are decided relative to the line height and per image, because a fixed "pixels
/// are space" value dropped every space of DVD-sized text (7-9 px gaps under the default 12) and
/// split widely tracked all-caps text into single letters (12 px letter gaps).
/// </summary>
public class NOcrSpaceDetectorTests
{
    private static NOcrChar Mark(string text, int x, int height = 9) =>
        new(text) { ImageSplitterItem = new ImageSplitterItem2(x, 0, new NikseBitmap2(9, height)) };

    private static string Fix(params NOcrChar[] chars) =>
        string.Concat(NOcrSpaceDetector.FixSpacingAfterRecognition(chars.ToList(), 9).Select(c => c.Text));

    // Actual glyphs and positions from the two VobSub samples in #18089.
    [Theory]
    [InlineData("nn", true, 15, 6, "nn")] // Gewinner
    [InlineData("nn", true, 15, 5, "nn")]
    [InlineData("un", true, 14, 6, "un")] // Umgebung
    [InlineData("mt", false, 21, 6, "mt")] // Kommt
    [InlineData("mm", false, 23, 7, "mm")] // komm
    [InlineData("rs", true, 16, 6, "r s")] // Gewinner sind
    [InlineData("rv", false, 13, 6, "r v")] // Keiner von
    public void DvdWordGaps_RespectLetterSpacing(string pair, bool italic, int offset, int threshold, string expected)
    {
        NOcrChar Glyph(char letter, int x)
        {
            var name = "dvd-" + (italic ? "italic-" : "") + letter + ".png";
            using var image = SkiaSharp.SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", name));
            return new NOcrChar(letter.ToString())
            {
                Italic = italic,
                ImageSplitterItem = new ImageSplitterItem2(x, 0, new NikseBitmap2(image)) { Top = 19 - image.Height, Baseline = 19 }
            };
        }

        var matches = NOcrSpaceDetector.FixSpacingAfterRecognition([Glyph(pair[0], 0), Glyph(pair[1], offset)], threshold);
        Assert.Equal(expected, string.Concat(matches.Select(m => m.Text)));
    }

    [Fact]
    public void JoinedLetters_DoNotSetTheWordGapFromTheirCombinedWidth()
    {
        var joined = new NOcrChar("oo")
        {
            ImageSplitterItem = new ImageSplitterItem2(0, 0, Ink(26, 13, (0, 0, 26, 13))) { Top = 6, Baseline = 19 }
        };
        var next = new NOcrChar("a")
        {
            ImageSplitterItem = new ImageSplitterItem2(34, 0, Ink(12, 13, (0, 0, 12, 13))) { Top = 6, Baseline = 19 }
        };

        Assert.Equal("oo a", Fix(joined, next));
    }

    [Theory]
    [InlineData("t", "J", 11, false, "t. J")]
    [InlineData("rt", "J", 12, false, "rt. J")]
    [InlineData("t", "J", 7, true, "t. J")]
    [InlineData("a", "V", 16, false, "a. V")]
    [InlineData("A", "J", 11, false, "A.J")]
    [InlineData("t", "J", 3, false, "t.J")]
    public void SentenceGap_AccountsForOverhang(string last, string first, int gap, bool italic, string expected)
    {
        var capital = Mark(first, 20 + gap, 55);
        capital.Italic = italic;
        Assert.Equal(expected, Fix(Mark(last, 0, 32), Mark(".", 11, 7), capital));
    }

    [Fact]
    public void OneLetterPreposition_LeavesSpaceBeforeName()
    {
        Assert.Equal("k J", Fix(Mark("k", 0, 53), Mark("J", 24, 52)));
    }

    [Fact]
    public void TightCapitals_KeepLargerWordGap()
    {
        Assert.Equal("VEN DI", Fix(Mark("V", 0, 43), Mark("E", 14, 43), new NOcrChar(" "), Mark("N", 35, 43),
            new NOcrChar(" "), Mark("D", 63, 43), new NOcrChar(" "), Mark("I", 82, 43)));
    }

    [Fact]
    public void ItalicElision_KeepsApostropheWithArticle()
    {
        var article = Mark("L", 0, 42);
        var apostrophe = Mark("'", 22, 15);
        article.Italic = apostrophe.Italic = true;
        Assert.Equal("L'e", Fix(article, new NOcrChar(" "), apostrophe, Mark("e", 32, 32)));
    }

    [Theory]
    [InlineData(30, "f b")]
    [InlineData(24, "fb")]
    public void ItalicOverhang_UsesInkClearance(int offset, string expected)
    {
        NOcrChar Glyph(string name, string text, int x, int top)
        {
            using var image = SkiaSharp.SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", name + ".png"));
            return new NOcrChar(text)
            {
                Italic = true,
                ImageSplitterItem = new ImageSplitterItem2(x, 0, new NikseBitmap2(image)) { Top = top }
            };
        }

        Assert.Equal(expected, Fix(Glyph("italic-of-f", "f", 0, 0), Glyph("italic-boy-b", "b", offset, 1)));
    }

    [Fact]
    public void SplitQuote_MixedStrokesCanOverlapInItalics()
    {
        var first = Mark("’", 0, 15);
        var second = Mark("'", 8, 15);
        Assert.Equal("’'", Fix(first, second));
        first.Italic = second.Italic = true;
        Assert.Equal("\"", Fix(first, second));
    }

    [Fact]
    public void OpeningQuote_SecondStrokeTouchesCapital()
    {
        var first = Mark("'", 0, 16);
        var initial = Mark("'A", 9, 43);
        first.Italic = initial.Italic = true;
        Assert.Equal("\"A", Fix(first, initial));
    }

    [Fact]
    public void ItalicDate_KeepsSpaceBeforeYear()
    {
        const string date = "May 25, 2026";
        var chars = date.Select(c => new NOcrChar(c.ToString()) { Italic = true }).ToList();
        chars[7].ImageSplitterItem = new ImageSplitterItem2(" ") { SpacePixels = 11 };
        Assert.Equal(date, string.Concat(NOcrSpaceDetector.RemoveFalseSpacesInNumbers(chars, 10).Select(c => c.Text)));
    }

    [Theory]
    [InlineData(11, "25,000m")]
    [InlineData(18, "25, 000m")]
    public void ItalicThousandsGroup_RespectsLargeSpaces(int gap, string expected)
    {
        var chars = "25, 000m".Select(c => new NOcrChar(c.ToString()) { Italic = true }).ToList();
        chars[3].ImageSplitterItem = new ImageSplitterItem2(" ") { SpacePixels = gap };
        Assert.Equal(expected, string.Concat(NOcrSpaceDetector.RemoveFalseSpacesInNumbers(chars, 10).Select(c => c.Text)));
    }

    [Theory]
    [InlineData("N", "o", 8, "No")]
    [InlineData("M", "r", 10, "Mr")]
    [InlineData("I", "a", 9, "I a")]
    [InlineData("A", "t", 9, "A t")]
    [InlineData("À", "t", 9, "À t")]
    [InlineData("C", "m", 18, "C m")]
    public void InitialCapital_RequiresCloseLowercaseNeighbor(string capital, string next, int gap, string expected)
    {
        Assert.Equal(expected, Fix(Mark(capital, 0, 42), new(" "), Mark(next, 9 + gap, 33)));
    }

    [Theory]
    [InlineData("¿", "T", 2, "¿To")]
    [InlineData("¡", "T", 2, "¡To")]
    [InlineData("¿", "T", 12, "¿T o")]
    [InlineData("¿", "Y", 2, "¿Y o")]
    public void InvertedPunctuation_AllowsTightInitialsButPreservesWordGaps(string mark, string initial, int gap, string expected)
    {
        Assert.Equal(expected, Fix(Mark(mark, 0, 36), Mark(initial, 11, 35), new(" "), Mark("o", 20 + gap, 27)));
    }

    [Theory]
    [InlineData(12, "f y")]
    [InlineData(4, "fy")]
    public void UprightOverhang_RequiresClearanceAcrossRows(int gap, string expected)
    {
        var f = Ink(20, 47, (0, 0, 20, 4), (5, 0, 6, 47));
        var y = Ink(28, 44, (0, 0, 28, 44));
        var left = new NOcrChar("f") { ImageSplitterItem = new ImageSplitterItem2(0, 0, f) };
        var right = new NOcrChar("y") { ImageSplitterItem = new ImageSplitterItem2(20 + gap, 16, y) { Top = 16 } };
        Assert.Equal(expected, Fix(left, right));
    }

    [Fact]
    public void SplitClosingQuote_MovesSpaceAfterTheQuote()
    {
        var first = Mark("’", 23, 15);
        var second = Mark("'", 31, 15);
        var next = Mark("I", 49, 42);
        first.Italic = second.Italic = next.Italic = true;
        Assert.Equal(",\" I", Fix(Mark(",", 0, 15), new(" "), first, second, next));
    }

    [Fact]
    public void TightSpacing_RespectsWordBoundaries()
    {
        Assert.Equal("Ik.", Fix(Mark("I", 0, 43), new(" "), Mark("k", 18, 43), Mark(".", 49)));
        Assert.Equal("I know", Fix(Mark("I", 0, 43), new(" "), Mark("k", 18, 43), Mark("n", 49), Mark("o", 75), Mark("w", 99)));
        Assert.Equal("1re", Fix(Mark("1", 0, 44), new(" "), Mark("r", 24), Mark("e", 42)));
        Assert.Equal("1 red", Fix(Mark("1", 0, 44), new(" "), Mark("r", 24), Mark("e", 42), Mark("d", 62)));
    }

    [Fact]
    public void ItalicClosingQuote_CanFollowALetter()
    {
        var e = Mark("e", 0, 33);
        var quote = Mark("\"", 18, 15);
        e.Italic = quote.Italic = true;
        Assert.Equal("e\".", Fix(e, new(" "), quote, Mark(".", 39)));
        Assert.Equal("e \"a", Fix(e, new(" "), quote, Mark("a", 39)));
    }

    [Fact]
    public void CondensedDoubleQuote_StrokesMayBeFivePixelsApart()
    {
        NOcrChar Stroke(int x) => new("'") { ImageSplitterItem = new ImageSplitterItem2(x, 0, new NikseBitmap2(3, 16)) };
        Assert.Equal("\"", Fix(Stroke(0), Stroke(8)));
        Assert.Equal("''", Fix(Stroke(0), Stroke(9)));
    }

    [Fact]
    public void SplitQuote_RequiresTwoCloseAlignedStrokes()
    {
        var first = Mark("'", 0, 15);
        var second = Mark("'", 12, 15);
        Assert.Equal("''", Fix(first, Mark("'", 18, 15)));
        Assert.Equal("''", Fix(first, Mark("'", 14, 15)));
        second.ImageSplitterItem!.Top = 5;
        Assert.Equal("''", Fix(first, second));
        second.ImageSplitterItem.Top = 0;
        Assert.Equal("\"", Fix(first, second));
        Assert.Equal(2, first.ExpandCount);
    }

    [Theory]
    [InlineData(",")]
    [InlineData(".")]
    public void ItalicQuote_ClosesAfterPunctuationButCanOpenTheNextWord(string punctuation)
    {
        var mark = Mark(punctuation, 0);
        var quote = Mark("\"", 23, 15);
        quote.Italic = true;
        quote.ExpandCount = 2;
        Assert.Equal(punctuation + "\"", Fix(mark, new(" "), quote));
        Assert.Equal(punctuation + "\" a", Fix(mark, new(" "), quote, new(" "), Mark("a", 59)));
        Assert.Equal(punctuation + " \"a", Fix(mark, new(" "), quote, Mark("a", 42)));
    }

    [Fact]
    public void ItalicContraction_KeepsSpaceBeforeQuotedWord()
    {
        var e = Mark("e", 0, 33);
        var apostrophe = Mark("'", 18, 15);
        e.Italic = apostrophe.Italic = true;
        Assert.Equal("e'd", Fix(e, new(" "), apostrophe, Mark("d", 26)));
        Assert.Equal("e 'd'", Fix(e, new(" "), apostrophe, Mark("d", 26), Mark("'", 46)));
        Assert.Equal("e 'do'", Fix(e, new(" "), apostrophe, Mark("d", 26), Mark("o", 46), Mark("'", 65)));
    }

    [Theory]
    [InlineData("¿")]
    [InlineData("¡")]
    public void OpeningPunctuation_RemovesOnlyTightGap(string mark)
    {
        Assert.Equal(mark + "A", Fix(Mark(mark, 0, 40), new(" "), Mark("A", 18, 38)));
        Assert.Equal(mark + " A", Fix(Mark(mark, 0, 40), new(" "), Mark("A", 25, 38)));
    }

    [Fact]
    public void ClosingQuestionMark_OnlyJoinsAcrossTightGapAfterInvertedQuestionMark()
    {
        Assert.Equal("¿a?", Fix(Mark("¿", 0), Mark("a", 10), new(" "), Mark("?", 24, 34)));
        Assert.Equal("¿a ?", Fix(Mark("¿", 0), Mark("a", 10), new(" "), Mark("?", 31, 34)));
        Assert.Equal("a ?", Fix(Mark("a", 10), new(" "), Mark("?", 24, 34)));
        Assert.Equal("¿a? b ?", Fix(Mark("¿", 0), Mark("a", 10), Mark("?", 24, 34), new(" "), Mark("b", 50), new(" "), Mark("?", 64, 34)));
    }

    [Fact]
    public void SmallPeriod_UsesPrecedingLetterHeight()
    {
        Assert.Equal("d.", Fix(Mark("d", 0, 40), new(" "), Mark(".", 18, 6)));
        Assert.Equal("d .", Fix(Mark("d", 0, 40), new(" "), Mark(".", 25, 6)));
        Assert.Equal("n.", Fix(Mark("n", 0, 26), new(" "), Mark(".", 17, 6)));
        Assert.Equal("n .", Fix(Mark("n", 0, 26), new(" "), Mark(".", 18, 6)));
    }

    [Theory]
    [InlineData(3, 15, "IA A S")]
    [InlineData(8, 15, "IAA S")]
    [InlineData(3, 9, "IAA S")]
    public void StandaloneCapitalA_RequiresMoreThanOrdinaryTracking(int tracking, int gap, string expected)
    {
        var second = 18 + tracking + gap;
        var matches = new List<NOcrChar>
        {
            Mark("I", 0, 42), Mark("A", 9 + tracking, 42), Mark("A", second, 42),
            new(" ") { ImageSplitterItem = new ImageSplitterItem2(" ") { SpacePixels = 20 } },
            Mark("S", second + 29, 42),
        };

        Assert.Equal(expected, string.Concat(NOcrSpaceDetector.FixSpacingAfterRecognition(matches, 16).Select(c => c.Text)));
    }

    [Theory]
    [InlineData(2, "ÍA AN")]
    [InlineData(9, "ÍAAN")]
    public void AdjacentCapitals_CompareGapWithBothNeighbours(int tracking, string expected)
    {
        var matches = new List<NOcrChar> { Mark("Í", 0, 49), Mark("A", 9 + tracking, 38),
            Mark("A", 29 + tracking, 38), Mark("N", 38 + 2 * tracking, 38) };
        Assert.Equal(expected, string.Concat(NOcrSpaceDetector.FixSpacingAfterRecognition(matches, 13).Select(c => c.Text)));
    }

    [Theory]
    [InlineData(".", 9)]
    [InlineData("!", 43)]
    public void TightPunctuation_DropsOnlyTheNarrowGap(string text, int height)
    {
        Assert.Equal("a" + text, Fix(Mark("a", 0), new(" "), Mark(text, 19, height)));
        Assert.Equal("a " + text, Fix(Mark("a", 0), new(" "), Mark(text, 31, height)));
        Assert.Equal("a ?", Fix(Mark("a", 0), new(" "), Mark("?", 19, height)));
    }

    [Theory]
    [InlineData(11, "Pull!")]
    [InlineData(12, "Pull !")]
    public void ExclamationMark_RoundsQuarterHeightToNearestPixel(int gap, string expected)
    {
        Assert.Equal(expected, Fix(Mark("P", 0), Mark("u", 12), Mark("l", 24), Mark("l", 36),
            new(" "), Mark("!", 45 + gap, 42)));
    }

    [Fact]
    public void TrailingEllipsis_AllowsMoreTrackingThanASinglePeriod()
    {
        Assert.Equal("n...", Fix(Mark("n", 0, 62), new(" "), Mark(".", 29, 12),
            new(" "), Mark(".", 62, 12), new(" "), Mark(".", 95, 12)));
        Assert.Equal("n . . .", Fix(Mark("n", 0, 62), new(" "), Mark(".", 29, 12),
            new(" "), Mark(".", 90, 12), new(" "), Mark(".", 152, 12)));
        Assert.Equal("n .", Fix(Mark("n", 0, 62), new(" "), Mark(".", 29, 12)));
        Assert.Equal("n ...", Fix(Mark("n", 0, 62), new(" "), Mark(".", 49, 12),
            Mark(".", 82, 12), Mark(".", 115, 12)));
    }

    [Fact]
    public void Ellipsis_JoinsDotsAndOnlyAttachesToFollowingWordAtLineStart()
    {
        Assert.Equal("...in", Fix(Mark(".", 0), new(" "), Mark(".", 21), new(" "), Mark(".", 43),
            new(" "), Mark("i", 64), Mark("n", 78)));
        Assert.Equal("a... b", Fix(Mark("a", 0), Mark(".", 16), Mark(".", 37), new(" "), Mark(".", 58),
            new(" "), Mark("b", 79)));
        Assert.Equal("... b", Fix(Mark(".", 0), Mark(".", 21), Mark(".", 42), new(" "), Mark("b", 76)));
        Assert.Equal(". .", Fix(Mark(".", 0), new(" "), Mark(".", 21)));
        Assert.Equal(". . .", Fix(Mark(".", 0), new(" "), Mark(".", 21), new(" "), Mark(".", 63)));
        Assert.Equal(". . .", Fix(Mark(".", 0), new(" "), Mark(".", 42), new(" "), Mark(".", 84)));
    }

    [Fact]
    public void StandaloneEllipsis_ThreeSquareQuotesBecomeDotsOnlyOnTheirOwnLine()
    {
        var raised = Mark("'", 21);
        raised.ImageSplitterItem!.Top = 10;
        Assert.Equal("' ' '", Fix(Mark("'", 0), new(" "), raised, new(" "), Mark("'", 43)));
        Assert.Equal("...", Fix(Mark("'", 0), new(" "), Mark("'", 21), new(" "), Mark("'", 43)));
        Assert.Equal("a" + Environment.NewLine + "...", Fix(Mark("a", 0), new(Environment.NewLine),
            Mark("'", 0), new(" "), Mark("'", 21), new(" "), Mark(".", 43)));
        Assert.Equal("' ' 'a", Fix(Mark("'", 0), new(" "), Mark("'", 21), new(" "), Mark("'", 43), Mark("a", 59)));
        Assert.Equal("' ' '", Fix(Mark("'", 0, 16), new(" "), Mark("'", 21, 16), new(" "), Mark("'", 43, 16)));
        Assert.Equal("' ' '", Fix(Mark("'", 0), new(" "), Mark("'", 21), new(" "), Mark("'", 60)));
    }

    [Fact]
    public void DotLine_DoesNotRaiseWordThresholdForOtherLine()
    {
        var letters = Line(5, 9, 8);
        letters.Add(new ImageSplitterItem2(Environment.NewLine));
        letters.AddRange(Line(35, 3, 4, 12, 3, 13));
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(letters, out var threshold);
        Assert.Equal(8, threshold);
        Assert.Equal(new[] { 9, 8, 12, 13 }, SpacesKept(result));
    }

    // One text line: a glyph of the given height, then for each gap a space item and a glyph.
    private static List<ImageSplitterItem2> Line(int height, params int[] gaps)
    {
        var list = new List<ImageSplitterItem2> { Glyph(height) };
        foreach (var gap in gaps)
        {
            list.Add(new ImageSplitterItem2(" ") { SpacePixels = gap });
            list.Add(Glyph(height));
        }

        return list;
    }

    private static ImageSplitterItem2 Glyph(int height)
    {
        return new ImageSplitterItem2(0, 0, new NikseBitmap2(10, height)) { Top = 0 };
    }

    private static List<int> SpacesKept(List<ImageSplitterItem2> letters)
    {
        return letters.Where(p => p.SpecialCharacter == " ").Select(p => p.SpacePixels).ToList();
    }

    [Fact]
    public void DvdSizedText_KeepsSmallWordSpaces()
    {
        var detector = new NOcrSpaceDetector();

        // 28 px line: letter gaps 2-3 px, word spaces 8-9 px (all dropped by the old fixed 12).
        var result = detector.RemoveFalseSpaces(Line(28, 2, 3, 8, 2, 3, 9, 2), out _);

        Assert.Equal(new List<int> { 8, 9 }, SpacesKept(result));
    }

    [Fact]
    public void TrackedAllCaps_LetterGapsAreNotSpaces()
    {
        var detector = new NOcrSpaceDetector();

        // 40 px all-caps line with wide tracking: 10-13 px letter gaps, 22-24 px word spaces.
        var result = detector.RemoveFalseSpaces(Line(40, 12, 11, 13, 22, 10, 12, 24, 11), out var pixelsAreSpace);

        Assert.Equal(new List<int> { 22, 24 }, SpacesKept(result));
        Assert.InRange(pixelsAreSpace, 14, 22);
    }

    [Fact]
    public void OverlappingLinesDoNotShrinkTheThresholdForOrdinaryText()
    {
        var detector = new NOcrSpaceDetector();
        detector.RemoveFalseSpaces(Line(25, 2, 8), out _);

        var lineBreak = new ImageSplitterItem2(Environment.NewLine) { OverlapsPreviousLine = true };
        for (var i = 0; i < 2; i++)
        {
            detector.RemoveFalseSpaces([.. Line(32, 2, 6), lineBreak, .. Line(32, 2, 6)], out _);
        }

        var normal = detector.RemoveFalseSpaces(Line(25, 4), out _);
        var overlapping = detector.RemoveFalseSpaces([.. Line(32, 5), lineBreak, .. Line(32, 5)], out _);
        Assert.Empty(SpacesKept(normal));
        Assert.Equal(new[] { 5, 5 }, SpacesKept(overlapping));
    }

    [Fact]
    public void OneWordLine_UsesThresholdOfEarlierImages()
    {
        var detector = new NOcrSpaceDetector();
        detector.RemoveFalseSpaces(Line(40, 12, 11, 13, 22, 10, 12, 24, 11), out _);

        // No word space to calibrate on - the 13 px letter gaps must not turn into spaces,
        // which the default relative threshold (0.22 x 40 = 9 px) would do.
        var result = detector.RemoveFalseSpaces(Line(40, 12, 13, 11), out _);

        Assert.Empty(SpacesKept(result));
    }

    [Fact]
    public void NoHistory_FallsBackToDefaultRelativeThreshold()
    {
        var detector = new NOcrSpaceDetector();

        // 50 px line, 0.22 x 50 = 11 px.
        var result = detector.RemoveFalseSpaces(Line(50, 4, 4), out var pixelsAreSpace);

        Assert.Empty(SpacesKept(result));
        Assert.Equal(11, pixelsAreSpace);
    }

    [Fact]
    public void LineBreaks_AreKept_AndEachLineUsesItsOwnHeight()
    {
        var detector = new NOcrSpaceDetector();
        var letters = Line(30, 2, 9, 2);
        letters.Add(new ImageSplitterItem2(Environment.NewLine));
        letters.AddRange(Line(60, 4, 18, 4));

        var result = detector.RemoveFalseSpaces(letters, out _);

        Assert.Single(result, p => p.SpecialCharacter == Environment.NewLine);
        Assert.Equal(new List<int> { 9, 18 }, SpacesKept(result));
    }

    private static NikseBitmap2 Ink(int width, int height, params (int X, int Y, int W, int H)[] rects)
    {
        var bitmap = new NikseBitmap2(width, height);
        foreach (var (x0, y0, w, h) in rects)
        {
            for (var y = y0; y < y0 + h; y++)
            {
                for (var x = x0; x < x0 + w; x++)
                {
                    bitmap.SetPixel(x, y, SkiaSharp.SKColors.White);
                }
            }
        }

        return bitmap;
    }

    /// <summary>
    /// "of you": the hook of "f" and the tail of "y" reach into the space, so their boxes are only
    /// 4 px apart on a line whose word spaces are 10 px - the bodies are 16 px apart.
    /// </summary>
    private static List<ImageSplitterItem2> OverhangLine(NikseBitmap2 right, int rightTop)
    {
        // Calibration: letter gaps 2 px and word spaces 10 px on a 30 px line (threshold ~6 px).
        var list = Line(30, 2, 10, 2, 10, 2);
        var f = Ink(16, 30, (0, 0, 4, 30), (4, 0, 12, 4)); // stem + hook over the gap
        list.Add(new ImageSplitterItem2(" ") { SpacePixels = 10 });
        list.Add(new ImageSplitterItem2(100, 0, f) { Top = 0 });
        list.Add(new ImageSplitterItem2(" ") { SpacePixels = 4 });
        list.Add(new ImageSplitterItem2(100 + 16 + 4, rightTop, right) { Top = rightTop });
        return list;
    }

    [Fact]
    public void OverhangingLetters_GapBetweenBodiesCounts()
    {
        var y = Ink(12, 20, (4, 0, 8, 16), (0, 16, 6, 4)); // x-high body + tail reaching left
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(OverhangLine(y, 10), out _);

        Assert.Contains(4, SpacesKept(result));
    }

    /// <summary>
    /// Calibration line (letter gaps 2 px, word spaces 10 px) followed by the pair under test at
    /// <paramref name="boxGap"/> px. Letters 30 px high: the jump 5 -> 10 px puts the threshold
    /// at 8 px, 2 -> 10 at 6 px.
    /// </summary>
    private static List<ImageSplitterItem2> PairLine(NikseBitmap2 left, int leftTop, NikseBitmap2 right, int rightTop, int boxGap)
    {
        var list = Line(30, 2, 10, 2, 10, 2);
        list.Add(new ImageSplitterItem2(" ") { SpacePixels = 10 });
        list.Add(new ImageSplitterItem2(100, leftTop, left) { Top = leftTop });
        list.Add(new ImageSplitterItem2(" ") { SpacePixels = boxGap });
        list.Add(new ImageSplitterItem2(100 + left.Width + boxGap, rightTop, right) { Top = rightTop });
        return list;
    }

    // Stem with an arm over the gap on the top rows ("f", "r", "T"): the box ends 12 px right of the foot.
    private static NikseBitmap2 ArmedGlyph() => Ink(16, 30, (0, 0, 4, 30), (4, 0, 12, 12));

    // Stem with 6 px of empty box to its left on every row ("j" seen from above its hook).
    private static NikseBitmap2 OffsetStem() => Ink(14, 30, (6, 0, 8, 30));

    [Fact]
    public void OverhangingPair_MostOfASpaceApart_GetsHalfTheBodyGap()
    {
        // "f j" in a bold font: boxes 5 px apart (threshold 8), bodies 11 px apart. A quarter of
        // the extra (6.5) is not a space, half of it (8) is.
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(PairLine(ArmedGlyph(), 0, OffsetStem(), 0, 5), out var threshold);

        Assert.Equal(8, threshold);
        Assert.Contains(5, SpacesKept(result));
    }

    [Theory]
    [InlineData(5, 8, true)]  // "Vijf van": the crossbar reaches over most of the gap
    [InlineData(2, 8, false)] // a close pair inside a word
    [InlineData(5, 0, false)] // two full-height stems, as in "ff"
    public void NarrowF_MeasuresFromStemWhenNextLetterStartsLower(int boxGap, int nextTop, bool keep)
    {
        // The arm projects 6 px past the stem. The crossbar leaves just
        // 1 px extra on the closest row, even when the stems are 11 px apart.
        var f = Ink(12, 30, (2, 0, 4, 30), (2, 0, 10, 4), (0, 8, 11, 3));
        var next = Ink(14, 30 - nextTop, (0, 0, 4, 30 - nextTop), (10, 0, 4, 30 - nextTop));
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(PairLine(f, 0, next, nextTop, boxGap), out _);

        Assert.Equal(keep, result[^2].SpecialCharacter == " ");
    }

    [Fact]
    public void KernedPair_BoxesAlmostTouching_StaysALetterGap()
    {
        // "To": the same glyphs 2 px apart (threshold 6, bodies 8 apart) - only a quarter counts.
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(PairLine(ArmedGlyph(), 0, OffsetStem(), 0, 2), out var threshold);

        Assert.Equal(6, threshold);
        Assert.DoesNotContain(2, SpacesKept(result));
    }

    [Fact]
    public void WideCapitalAfterArm_StaysInSameWord()
    {
        // The sloping side of A sits under the crossbar of T in "SECRETARY".
        var t = Ink(24, 30, (10, 0, 4, 30), (0, 0, 24, 4));
        var a = Ink(26, 30, (10, 0, 6, 15), (0, 15, 26, 15));
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(PairLine(t, 0, a, 0, 2), out _);

        Assert.DoesNotContain(2, SpacesKept(result));
    }

    [Fact]
    public void HookUnderPreviousLetter_WideClearanceKeepsWordSpace()
    {
        var stem = Ink(12, 22, (0, 0, 12, 22));
        var j = Ink(12, 30, (7, 0, 5, 30), (0, 26, 10, 4));
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(PairLine(stem, 0, j, 0, 2), out _);

        Assert.Equal(" ", result[^2].SpecialCharacter);
    }

    [Theory]
    [InlineData(0, false)] // full-height T in "To"
    [InlineData(8, true)]  // x-height r in "maar er"
    public void ArmOverNextLetter_OnlyShortArmGetsFullClearance(int top, bool keep)
    {
        var arm = Ink(14, 30 - top, (0, 0, 4, 30 - top), (0, 0, 14, 4));
        var next = Ink(14, 22, (0, 5, 14, 17), (8, 0, 6, 5));
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(PairLine(arm, top, next, 8, 2), out _);

        Assert.Equal(keep, result[^2].SpecialCharacter == " ");
    }

    [Fact]
    public void SlantedStem_WideClearanceKeepsWordSpace()
    {
        var stem = Ink(14, 30, (9, 0, 5, 10), (4, 10, 6, 10), (0, 20, 5, 10));
        var next = Ink(12, 19, (4, 0, 8, 9), (0, 9, 12, 10));
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(PairLine(stem, 0, next, 11, 2), out _);

        Assert.Equal(" ", result[^2].SpecialCharacter);
    }

    [Fact]
    public void HollowNeighbourWithoutOverhang_StaysALetterGap()
    {
        // "n?": the hook of "?" is hollow where it shares rows with "n", so the bodies are 13 px
        // apart on boxes 7 px apart (threshold 9) - but neither glyph overhangs its own box.
        var n = Ink(16, 30, (0, 0, 16, 30));
        var questionMark = Ink(14, 40, (0, 0, 14, 4), (6, 4, 8, 36));
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(PairLine(n, 10, questionMark, 0, 7), out var threshold);

        Assert.Equal(9, threshold);
        Assert.DoesNotContain(7, SpacesKept(result));
    }

    [Fact]
    public void Colon_IsNoLetterForTheBodyGap()
    {
        // Two dots: its "body gap" to the "f" says nothing about a space.
        var colon = Ink(6, 17, (0, 0, 6, 5), (0, 12, 6, 5));
        var result = new NOcrSpaceDetector().RemoveFalseSpaces(OverhangLine(colon, 10), out _);

        Assert.DoesNotContain(4, SpacesKept(result));
    }
}
