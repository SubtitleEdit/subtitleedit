using static Nikse.SubtitleEdit.UiLogic.Media.FileNameLengthHelper;

namespace UITests.Logic.Media;

public class SubtitleFileNameLimitTests
{
    [Fact]
    public void JapaneseUsesDestinationUnits()
    {
        var stem = new string('日', 100);
        Assert.Equal(new string('日', 82), FitStem(stem, ".id.srt", Unit.Utf8Bytes));
        Assert.Equal(stem, FitStem(stem, ".id.srt", Unit.Utf16Units));
    }

    [Fact]
    public void EmojiUsesDestinationUnits()
    {
        var stem = string.Concat(Enumerable.Repeat("😀", 200));
        Assert.Equal(stem[..124], FitStem(stem, ".ja.srt", Unit.Utf8Bytes));
        Assert.Equal(stem[..248], FitStem(stem, ".ja.srt", Unit.Utf16Units));
    }

    [Fact]
    public void FittedEmojiNameCanBeCreatedOnThisVolume()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var stem = string.Concat(Enumerable.Repeat("😀", 125));
            var name = Fit(stem, ".ja.srt");
            Assert.Equal(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()
                ? stem[..248] + ".ja.srt" : stem[..124] + ".ja.srt", name);
            File.WriteAllText(Path.Combine(folder.FullName, name), "test");
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData("e\u0301")]
    [InlineData("👩‍💻")]
    [InlineData("👍🏽")]
    public void NeverSplitsTextElements(string element)
    {
        var prefix = new string('a', 250);
        Assert.Equal(prefix, FitStem(prefix + element, ".srt", Unit.Utf16Units));
    }

    [Theory]
    [InlineData(".id", ".srt")]
    [InlineData("_10.id", ".srt")]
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
