using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class FfmpegChapterTimeBaseTest
{
    [Fact]
    public void OmittedTimeBaseMeansNanoseconds()
    {
        var lines = new List<string>
        {
            ";FFMETADATA1", "[CHAPTER]", "START=1250000000", "END=2000000000", "title=Intro",
        };
        var subtitle = new Subtitle();
        new FfmpegMetadataChapters().LoadSubtitle(subtitle, lines, "test.ffmeta");
        var chapter = Assert.Single(subtitle.Paragraphs);

        Assert.Equal(1250, chapter.StartTime.TotalMilliseconds);
        Assert.Equal("Intro", chapter.Text);
    }

    [Fact]
    public void EachChapterStartsWithItsOwnDefault()
    {
        var lines = new List<string>
        {
            ";FFMETADATA1",
            "[CHAPTER]", "TIMEBASE=1/1000", "START=250", "END=1000", "title=One",
            "[CHAPTER]", "START=1000000000", "END=3000000000", "title=Two",
            "[CHAPTER]", "TIMEBASE=1/25", "START=75", "END=100", "title=Three",
        };

        var chapters = FfmpegMetadataChapters.ParseChapters(lines);

        Assert.Equal(new double[] { 250, 1000, 3000 }, chapters.Select(c => c.StartMilliseconds));
    }
}
