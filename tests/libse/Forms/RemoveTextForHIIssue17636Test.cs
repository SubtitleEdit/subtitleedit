using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms;

namespace LibSETests.Forms;

/// <summary>
/// Issue #17636: RemoveEmptyFontTag only removed the first empty
/// &lt;font ...&gt;&lt;/font&gt; pair, so later empty pairs survived
/// RemoveTextFromHearImpaired.
/// </summary>
public class RemoveTextForHIIssue17636Test
{
    private static string Run(string text)
    {
        var settings = new RemoveTextForHISettings(new Subtitle())
        {
            OnlyIfInSeparateLine = false,
            RemoveTextBetweenSquares = false,
            RemoveTextBetweenBrackets = false,
            RemoveTextBetweenParentheses = false,
            RemoveTextBetweenQuestionMarks = false,
            RemoveTextBetweenCustomTags = false,
            RemoveInterjections = false,
            RemoveIfAllUppercase = false,
            RemoveTextBeforeColon = false,
            RemoveWhereContains = false,
            RemoveIfOnlyMusicSymbols = false,
        };
        return new RemoveTextForHI(settings).RemoveTextFromHearImpaired(text, "en");
    }

    [Fact]
    public void TwoEmptyFontTags_BothRemoved()
    {
        Assert.Equal("Hello world again",
            Run("Hello <font color=\"#ff0000\"></font> world <font color=\"#00ff00\"></font> again"));
    }

    [Fact]
    public void ThreeEmptyFontTags_AllRemoved()
    {
        Assert.Equal("Hello world again done",
            Run("Hello <font color=\"#ff0000\"></font> world <font color=\"#00ff00\"></font> again <font color=\"#0000ff\"></font> done"));
    }

    [Fact]
    public void EmptyFontTagWithSpace_RemovedKeepingSingleSpace()
    {
        Assert.Equal("Hello world again",
            Run("Hello <font color=\"#ff0000\"> </font> world <font color=\"#00ff00\"> </font> again"));
    }

    [Fact]
    public void NonEmptyFontTag_Untouched()
    {
        Assert.Equal("Hello <font color=\"#ff0000\">red</font> world",
            Run("Hello <font color=\"#ff0000\">red</font> world"));
    }

    [Fact]
    public void EmptyFontTagAfterNonEmptyFontTag_RemovedNonEmptyKept()
    {
        Assert.Equal("Hello <font color=\"#ff0000\">red</font> world again",
            Run("Hello <font color=\"#ff0000\">red</font> world <font color=\"#00ff00\"></font> again"));
    }

    [Fact]
    public void EmptyFontTagBeforeNonEmptyFontTag_RemovedNonEmptyKept()
    {
        Assert.Equal("Hello world <font color=\"#00ff00\">green</font> again",
            Run("Hello <font color=\"#ff0000\"></font> world <font color=\"#00ff00\">green</font> again"));
    }

    [Fact]
    public void UnclosedFontTag_Unchanged()
    {
        Assert.Equal("Hello <font color=\"#ff0000\"> world",
            Run("Hello <font color=\"#ff0000\"> world"));
    }

    [Fact]
    public void NestedEmptyFontTags_AllRemoved()
    {
        Assert.Equal("Hello world",
            Run("Hello <font color=\"#ff0000\"><font color=\"#00ff00\"></font></font> world"));
    }

    [Fact]
    public void NestedNonEmptyFontTags_Untouched()
    {
        Assert.Equal("Hello <font color=\"#ff0000\">red <font color=\"#00ff00\">green</font></font> world",
            Run("Hello <font color=\"#ff0000\">red <font color=\"#00ff00\">green</font></font> world"));
    }

    [Fact]
    public void FontTagContentEndingWithArrowAndSpace_Untouched()
    {
        Assert.Equal("Hello <font color=\"#ff0000\">see -> </font> world",
            Run("Hello <font color=\"#ff0000\">see -> </font> world"));
    }

    [Fact]
    public void FontTagContentEndingWithGreaterThanAfterNonEmpty_Untouched()
    {
        Assert.Equal("Hello <font color=\"#ff0000\">red</font> mid <font color=\"#00ff00\">foo></font> world",
            Run("Hello <font color=\"#ff0000\">red</font> mid <font color=\"#00ff00\">foo></font> world"));
    }

    [Fact]
    public void NestedFontTagWithGreaterThanContent_Untouched()
    {
        Assert.Equal("Hello <font color=\"a\"><font color=\"b\">></font></font> world",
            Run("Hello <font color=\"a\"><font color=\"b\">></font></font> world"));
    }

    [Fact]
    public void EmptyFontTagContainingLfLineBreak_PreservesLineBreak()
    {
        // Maintainer follow-up: removing the empty pair must not join the lines.
        Assert.Equal("<font color='red'>Hi</font> A" + Environment.NewLine + "B",
            Run("<font color='red'>Hi</font> A<font color='blue'>\n</font>B"));
    }

    [Fact]
    public void EmptyFontTagContainingCrLfLineBreak_PreservesLineBreak()
    {
        Assert.Equal("<font color='red'>Hi</font> A" + Environment.NewLine + "B",
            Run("<font color='red'>Hi</font> A<font color='blue'>\r\n</font>B"));
    }

    [Fact]
    public void AttributeFreeEmptyFontTag_Removed()
    {
        Assert.Equal("AB", Run("A<font></font>B"));
    }

    [Fact]
    public void MixedAttributedAndAttributeFreeEmptyFontTags_BothRemoved()
    {
        Assert.Equal("ABC", Run("A<font color='red'></font>B<font></font>C"));
    }

    [Fact]
    public void SimilarTagName_Untouched()
    {
        // "<foobar>" is not a font tag and must not be matched.
        Assert.Equal("A<foobar></foobar>B", Run("A<foobar></foobar>B"));
    }

    [Fact]
    public void EmptyFontTagWithTab_PreservesTab()
    {
        Assert.Equal("A\tB", Run("A<font>\t</font>B"));
    }

    [Fact]
    public void EmptyFontTagWithNonBreakingSpace_PreservesNonBreakingSpace()
    {
        Assert.Equal("A\u00A0B", Run("A<font>\u00A0</font>B"));
    }

    [Fact]
    public void EmptyFontTagWithDoubleLineBreak_PreservesBothBreaks()
    {
        Assert.Equal("A" + Environment.NewLine + Environment.NewLine + "B",
            Run("A<font>\n\n</font>B"));
    }

    [Fact]
    public void EmptyFontTagWithSpaceBreakSpace_PreservesFullContent()
    {
        Assert.Equal("A " + Environment.NewLine + " B",
            Run("A<font> \n </font>B"));
    }

    [Fact]
    public void EmptyFontTagWithQuotedLessThan_Removed()
    {
        Assert.Equal("AB", Run("A<font title='a<b'></font>B"));
    }

    [Fact]
    public void EmptyFontTagWithQuotedGreaterThan_Removed()
    {
        Assert.Equal("AB", Run("A<font title=\"a>b\"></font>B"));
    }

    [Fact]
    public void EmptyFontTagWithMixedQuotesInAttribute_Removed()
    {
        Assert.Equal("AB", Run("A<font title=\"a'b<c>d\"></font>B"));
        Assert.Equal("AB", Run("A<font title='a\"b<c>d'></font>B"));
    }

    [Fact]
    public void UnclosedQuoteInStartTag_Unchanged()
    {
        Assert.Equal("A<font title=\"abc></font>B", Run("A<font title=\"abc></font>B"));
    }

    [Fact]
    public void UnclosedStartTag_Unchanged()
    {
        Assert.Equal("A<font color=\"red\"", Run("A<font color=\"red\""));
    }

    [Fact]
    public void StrayClosingFontTag_BarePairStillRemoved()
    {
        Assert.Equal("A</font>BC", Run("A</font>B<font></font>C"));
    }

    [Fact]
    public void NestedEmptyFontTagWithTab_PreservesTab()
    {
        Assert.Equal("A\tB", Run("A<font><font color=\"red\">\t</font></font>B"));
    }

    [Fact]
    public void UppercaseFontTagWithQuotedLessThanAndDoubleBreak_RemovedPreservingBreaks()
    {
        Assert.Equal("A" + Environment.NewLine + Environment.NewLine + "B",
            Run("A<FONT title='a<b'>\n\n</FONT>B"));
    }

    [Fact]
    public void ConsecutiveEmptyFontTagsWithMixedWhitespace_AllPreservedVerbatim()
    {
        Assert.Equal("A\t\u00A0" + Environment.NewLine + Environment.NewLine + "B",
            Run("A<font>\t</font><font>\u00A0</font><font>\n\n</font>B"));
    }

    [Fact]
    public void ApostropheInUnquotedAttribute_InnerEmptyPairStillRemoved()
    {
        // The unquoted apostrophe in title=don't opens a quote that never closes
        // before the next </font>; the scan must not pair it with a later tag's
        // apostrophe and skip the well-formed empty pair in between.
        Assert.Equal("A<font title=don't><font title=don't>B",
            Run("A<font title=don't><font color=\"red\"></font><font title=don't>B"));
    }

    [Fact]
    public void UnquotedLessThanBeforeClose_MalformedStartKeptLaterEmptyPairRemoved()
    {
        // The first <font is missing its '>'; the scan must reject it at the
        // unquoted '<' of the next tag instead of deleting "KEEP ME".
        Assert.Equal("A<font color='red' KEEP MEB",
            Run("A<font color='red' KEEP ME<font></font>B"));
    }

    [Fact]
    public void UnquotedLessThanBeforeCloseWithAttributedNextTag_MalformedStartKeptLaterEmptyPairRemoved()
    {
        Assert.Equal("A<font color='red' KEEP MEB",
            Run("A<font color='red' KEEP ME<font color='blue'></font>B"));
    }

    [Theory]
    [InlineData("A<font title='</font>'></font>B", "AB")]
    [InlineData("A<font title='<font></font>'>keep</font>B", "A<font title='<font></font>'>keep</font>B")]
    [InlineData("A<font>one<font>\t</font>two</font>B", "A<font>one\ttwo</font>B")]
    [InlineData("A<font><font></font>\t<font></font></font>B", "A\tB")]
    [InlineData("A<fontastic></font>B", "A<fontastic></font>B")]
    [InlineData("A<font title='oops>KEEP</font><font color='red'></font>B", "A<font title='oops>KEEP</font>B")]
    [InlineData("A<font title=don't>KEEP</font><font title=dogs'></font>B", "A<font title=don't>KEEP</font><font title=dogs'></font>B")]
    [InlineData("A <font> </font> <font> </font> B", "A B")]
    public void RemoveOnlyEmptyFontWrappers(string input, string expected)
    {
        Assert.Equal(expected, Run(input));
    }
}
