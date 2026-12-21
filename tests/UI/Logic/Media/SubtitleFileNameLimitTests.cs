using Nikse.SubtitleEdit.Logic.Media;
using static Nikse.SubtitleEdit.Logic.Media.SubtitleFileNameLimit;

namespace UITests.Logic.Media;

public class SubtitleFileNameLimitTests
{
    [Fact]
    public void JapaneseUsesDestinationUnits()
    {
        var stem = new string('日', 100);
        Assert.Equal(new string('日', 82), FitStem(stem, ".id.srt", Unit.Utf8Bytes));
        Assert.Equal(stem, FitStem(stem, ".id.srt", Unit.Utf16Units));
        Assert.Equal(stem, FitStem(stem, ".id.srt", Unit.UnicodeScalars));
    }

    [Fact]
    public void EmojiUsesDestinationUnits()
    {
        var stem = string.Concat(Enumerable.Repeat("😀", 200));
        Assert.Equal(stem[..124], FitStem(stem, ".ja.srt", Unit.Utf8Bytes));
        Assert.Equal(stem[..248], FitStem(stem, ".ja.srt", Unit.Utf16Units));
        Assert.Equal(stem, FitStem(stem, ".ja.srt", Unit.UnicodeScalars));
    }

    [Theory]
    [InlineData("e\u0301")]
    [InlineData("👩‍💻")]
    [InlineData("👍🏽")]
    public void NeverSplitsTextElements(string element)
    {
        var prefix = new string('a', 250);
        Assert.Equal(prefix, FitStem(prefix + element, ".srt", Unit.UnicodeScalars));
    }

    [Theory]
    [InlineData(".id", ".srt")]
    [InlineData(".ja.SRT", ".srt")]
    [InlineData(".pt-BR.forced", ".vtt")]
    public void SuggestionPreservesSuffixAndReservesExtension(string suffix, string extension)
    {
        var name = new string('a', 255) + suffix;
        var result = Suggest(Path.Combine("folder", name), extension);
        var length = 255 - suffix.Length - (suffix.EndsWith(".SRT") ? 0 : extension.Length);
        Assert.Equal(new string('a', length) + suffix, result);
    }
}
