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
}
