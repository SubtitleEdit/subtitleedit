using Nikse.SubtitleEdit.UiLogic.Ocr;

namespace LibUiLogicTests.Ocr;

/// <summary>
/// The narrow "1" leaves most of its advance width empty, so the gap next to it beats the
/// word-space threshold while the rest of the number stays glued: "1 5", "1 940", "15 1",
/// "1 :18". <see cref="NOcrSpaceDetector.RemoveFalseSpacesInNumbers"/> drops those spaces after
/// matching, when the glyphs are known (shared by the OCR window, batch convert and seconv).
/// </summary>
public class NOcrSpaceDetectorNumberSpaceTests
{
    private static NOcrChar Glyph(string text, bool italic = false)
    {
        return new NOcrChar(text) { Italic = italic, ImageSplitterItem = new ImageSplitterItem2(0, 0, new NikseBitmap2(10, 30)) };
    }

    private static NOcrChar Space(int pixels)
    {
        return new NOcrChar(" ") { ImageSplitterItem = new ImageSplitterItem2(" ") { SpacePixels = pixels } };
    }

    private static string Fix(int pixelsAreSpace, params NOcrChar[] matches)
    {
        return string.Concat(NOcrSpaceDetector.RemoveFalseSpacesInNumbers(matches.ToList(), pixelsAreSpace).Select(p => p.Text));
    }

    [Theory]
    [InlineData("$", "1", 12, "r $1")]
    [InlineData("£", "2", 12, "r £2")]
    [InlineData("€", "3", 12, "r €3")]
    [InlineData("$", "1", 3, "r$1")]
    [InlineData("$", "s", 12, "r$s")]
    public void CurrencyNeedsWordClearanceAndAFollowingDigit(string symbol, string next, int gap, string expected)
    {
        var left = Glyph("r");
        var currency = Glyph(symbol);
        currency.ImageSplitterItem = new ImageSplitterItem2(10 + gap, 0, new NikseBitmap2(10, 30));
        left.ImageSplitterItem!.NikseBitmap!.Fill(SkiaSharp.SKColors.White);
        currency.ImageSplitterItem.NikseBitmap!.Fill(SkiaSharp.SKColors.White);
        var result = NOcrSpaceDetector.FixSpacingAfterRecognition([left, currency, Glyph(next)], 16);
        Assert.Equal(expected, string.Concat(result.Select(m => m.Text)));
    }

    [Fact]
    public void WideGapAfterOnePreservesWordsButStillJoinsDigits()
    {
        Assert.Equal("1 min", Fix(16, Glyph("1"), Space(19), Glyph("m"), Glyph("i"), Glyph("n")));
        Assert.Equal("12", Fix(16, Glyph("1"), Space(19), Glyph("2")));
    }

    [Theory]
    [InlineData(14, "1O o")]
    [InlineData(4, "1Oo")]
    public void WideGapSeparatesNumberFromLowercaseWord(int gap, string expected)
    {
        var ring = Glyph("O");
        var word = Glyph("o");
        word.ImageSplitterItem = new ImageSplitterItem2(10 + gap, 0, new NikseBitmap2(10, 22));
        var result = NOcrSpaceDetector.FixSpacingAfterRecognition([Glyph("1"), ring, word], 19);
        Assert.Equal(expected, string.Concat(result.Select(m => m.Text)));
    }

    [Theory]
    [InlineData("One")]
    [InlineData("O’Connor")]
    [InlineData("O'clock")]
    [InlineData("OOps")]
    public void NarrowGapBeforeWordIsNotPartOfANumber(string word)
    {
        var letters = word.Select(c => Glyph(c.ToString())).ToArray();
        Assert.Equal("1 " + word, Fix(8, [Glyph("1"), Space(9), .. letters]));
    }

    [Fact]
    public void OneBeforeRingJoinsNumbersButPreservesWords()
    {
        Assert.Equal("1OO", Fix(8, Glyph("1"), Space(11), Glyph("O"), Glyph("O")));
        Assert.Equal("1 One", Fix(8, Glyph("1"), Space(11), Glyph("O"), Glyph("n"), Glyph("e")));
        Assert.Equal("1 O", Fix(8, Glyph("1"), Space(17), Glyph("O")));
    }

    [Fact]
    public void OneBeforeDigit_GapUnderTwiceTheThreshold_IsNoSpace()
    {
        // "11" split 16 px apart on a line whose threshold is 12 (word spaces 20-27 px).
        Assert.Equal("11", Fix(12, Glyph("1"), Space(16), Glyph("1")));
        Assert.Equal("1940", Fix(10, Glyph("1"), Space(13), Glyph("9"), Glyph("4"), Glyph("0")));
    }

    [Theory]
    [InlineData("3", "1", "2", "3 1/2")]
    [InlineData("1", "3", "4", "1 3/4")]
    public void MixedFraction_PreservesTheSpaceBeforeTheNumerator(string whole, string numerator, string denominator, string expected)
    {
        Assert.Equal(expected, Fix(12, Glyph(whole), Space(16), Glyph(numerator), Glyph("/"), Glyph(denominator)));
    }

    [Theory]
    [InlineData("2/31/2026", "12/31/2026")]
    [InlineData("1/5/24", "11/5/24")]
    [InlineData("3/16", "1 3/16")]
    public void DigitGapBeforeSlash_DistinguishesDatesFromMixedFractions(string rest, string expected)
    {
        Assert.Equal(expected, Fix(12, [Glyph("1"), Space(16), .. rest.Select(c => Glyph(c.ToString()))]));
    }

    [Fact]
    public void DigitBeforeOne_IsTreatedTheSame()
    {
        // "151": the left bearing of the last "1" opens the gap after the "5".
        Assert.Equal("151", Fix(10, Glyph("1"), Glyph("5"), Space(15), Glyph("1")));
    }

    [Fact]
    public void OtherDigitPairs_KeepTheirSpace()
    {
        // No "1" on either side: a 15 px gap after "4" is a word space ("4 5").
        Assert.Equal("4 5", Fix(10, Glyph("4"), Space(15), Glyph("5")));
    }

    [Fact]
    public void OneBeforePunctuation_GapUnderTwiceTheThreshold_IsNoSpace()
    {
        Assert.Equal("1.21", Fix(11, Glyph("1"), Space(15), Glyph("."), Glyph("2"), Glyph("1")));
        Assert.Equal("1:18", Fix(12, Glyph("1"), Space(15), Glyph(":"), Glyph("1"), Glyph("8")));
        Assert.Equal("groep 11.", Fix(11, Glyph("g"), Glyph("r"), Glyph("o"), Glyph("e"), Glyph("p"), Space(20), Glyph("1"), Space(16), Glyph("1"), Space(15), Glyph(".")));
    }

    [Fact]
    public void OneBeforeLetter_OnlySlightlyOverTheThreshold_IsNoSpace()
    {
        Assert.Equal("1van", Fix(12, Glyph("1"), Space(15), Glyph("v"), Glyph("a"), Glyph("n")));
        Assert.Equal("1 van", Fix(12, Glyph("1"), Space(27), Glyph("v"), Glyph("a"), Glyph("n")));
        Assert.Equal("141 -", Fix(15, Glyph("1"), Glyph("4"), Glyph("1"), Space(28), Glyph("-")));
    }

    [Theory]
    [InlineData(".", 9, true, "50.000")]
    [InlineData(",", 9, true, "50,000")]
    [InlineData(".", 10, true, "50. 000")]
    [InlineData(",", 10, true, "50, 000")]
    [InlineData(".", 9, false, "50. 000")]
    public void ThousandsSeparator_RequiresTightItalicGroup(string separator, int gap, bool italic, string expected)
    {
        Assert.Equal(expected, Fix(6, Glyph("5", italic), Glyph("0", italic), Glyph(separator), Space(gap),
            Glyph("0", italic), Glyph("0", italic), Glyph("0", italic)));
    }

    [Theory]
    [InlineData("200", 9, "200.100")]
    [InlineData("2024", 9, "2024. 100")]
    [InlineData("200", 0, "200. 100")]
    public void ItalicPeriod_RequiresAValidLeadingGroupAndMeasuredGap(string prefix, int gap, string expected)
    {
        var digits = prefix.Select(c => Glyph(c.ToString(), true));
        Assert.Equal(expected, Fix(6, [.. digits, Glyph("."), Space(gap), Glyph("1", true), Glyph("0", true), Glyph("0", true)]));
    }

    [Fact]
    public void ItalicDigits_OnlyDigitPairsAreJoined()
    {
        // The slant of italic digits opens the gap between "1" and "8" too.
        Assert.Equal("18", Fix(9, Glyph("1", italic: true), Space(12), Glyph("8", italic: true)));
        // Italic "1" before a word or punctuation is left alone: the slant already closes real spaces.
        Assert.Equal("1 v", Fix(12, Glyph("1", italic: true), Space(14), Glyph("v", italic: true)));
        Assert.Equal("1 .", Fix(12, Glyph("1", italic: true), Space(14), Glyph(".", italic: true)));
    }

    [Fact]
    public void SpaceWithoutSplitterItem_IsLeftAlone()
    {
        var space = new NOcrChar(" ");
        var result = NOcrSpaceDetector.RemoveFalseSpacesInNumbers(new List<NOcrChar> { Glyph("1"), space, Glyph("1") }, 12);

        Assert.Equal(3, result.Count);
    }
}
