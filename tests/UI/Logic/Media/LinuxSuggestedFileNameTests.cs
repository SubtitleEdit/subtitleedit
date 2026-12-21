using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Logic.Media;

public class LinuxSuggestedFileNameTests
{
    [Theory]
    [InlineData("/videos/movie.id", ".srt", "movie.id.srt")]
    [InlineData("movie.ja", ".srt", "movie.ja.srt")]
    [InlineData("movie.id", ".vtt", "movie.id.vtt")]
    [InlineData("movie.id.srt", ".srt", "movie.id.srt")]
    [InlineData("movie.ja.SRT", ".srt", "movie.ja.SRT")]
    [InlineData("movie", ".srt", "movie.srt")]
    public void PrefillsCompleteNameBeforeOpeningPicker(string suggestion, string extension, string expected)
    {
        Assert.Equal(expected, FileHelper.MakeLinuxSuggestedFileName(suggestion, extension));
    }
}
