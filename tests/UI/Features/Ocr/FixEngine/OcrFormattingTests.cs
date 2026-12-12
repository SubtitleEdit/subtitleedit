using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;

namespace UITests.Features.Ocr.FixEngine;

public class OcrFormattingTests
{
    [Theory]
    [InlineData("i")]
    [InlineData("b")]
    public void FormattingPreservesSpellingAndCorrections(string tag)
    {
        var result = new OcrFixLineResult
        {
            Words =
            [
                new() { Word = "l", FixedWord = "I", IsSpellCheckedOk = true },
                new() { Word = " ", WordIndex = 1 },
                new() { Word = "knwo", WordIndex = 2, IsSpellCheckedOk = false, Suggestions = ["know"] },
            ],
        };

        var formatted = result.WithFormatting(4, tag, true);
        Assert.Equal($"<{tag}>I knwo</{tag}>", formatted.GetText());
        Assert.Equal(4, formatted.LineIndex);
        Assert.Null(formatted.Words[0].IsSpellCheckedOk);
        Assert.True(formatted.Words[1].IsSpellCheckedOk);
        Assert.False(formatted.Words[3].IsSpellCheckedOk);
        Assert.Equal(5, formatted.Words[3].WordIndex);
        Assert.Equal(2, result.Words[2].WordIndex);

        var restored = formatted.WithFormatting(4, tag, false);
        Assert.Equal("I knwo", restored.GetText());
        Assert.Equal("know", Assert.Single(restored.Words[2].Suggestions));
        Assert.Equal(2, restored.Words[2].WordIndex);
        Assert.False(restored.Words[2].IsSpellCheckedOk);
    }

    [Fact]
    public void UncheckedLine_PreservesOtherMarkup()
    {
        var result = new OcrFixLineResult(0, "<I><b>Text</b></I>");
        Assert.Equal("<b>Text</b>", result.WithFormatting(0, "i", false).GetText());
        Assert.Empty(new OcrFixLineResult(0, "").WithFormatting(0, "i", true).GetText());
    }
}
