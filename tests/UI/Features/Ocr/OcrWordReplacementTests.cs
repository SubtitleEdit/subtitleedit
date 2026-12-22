using Nikse.SubtitleEdit.Features.Ocr;

namespace UITests.Features.Ocr;

public class OcrWordReplacementTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(100)]
    [InlineData(-5)]
    public void CorrectsExactShiftedAndStaleOffsets(int offset)
    {
        Assert.Equal("Hi there!", OcrViewModel.ReplaceOcrWord("Hi thre!", offset, "thre", "there"));
    }

    [Theory]
    [InlineData("cafe\u0301!", "café")]
    [InlineData("café!", "cafe\u0301")]
    [InlineData("café", "cafe\u0301")]
    public void ReplacesTheFullMatchedSpelling(string text, string original)
    {
        Assert.Equal(text.EndsWith('!') ? "tea!" : "tea", OcrViewModel.ReplaceOcrWord(text, 0, original, "tea"));
    }

    [Fact]
    public void DoesNotSplitAnAccentedLetter()
    {
        Assert.Null(OcrViewModel.ReplaceOcrWord("cafe\u0301!", 0, "cafe", "tea"));
    }

    [Fact]
    public void FallbackOnlyMatchesWholeWords()
    {
        Assert.Null(OcrViewModel.ReplaceOcrWord("another", 100, "the", "a"));
        Assert.Equal("another a", OcrViewModel.ReplaceOcrWord("another the", 100, "the", "a"));
    }
}
