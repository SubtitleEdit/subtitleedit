using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class VideoIndexerJsonTest
{
    [Fact]
    public void DetectsAnInsightsTranscriptStartingAtZero()
    {
        const string json = """
            {"insights":{"transcript":[
                {"text":"First","instances":[{"adjustedStart":"0:00:00","adjustedEnd":"0:00:05.75","start":"0:00:00","end":"0:00:05.75"}]},
                {"text":"Second","instances":[{"start":"0:00:05.75","end":"0:00:07.01"}]}
            ]}}
            """;

        var subtitle = Subtitle.Parse(json.SplitToLines(), ".json");

        Assert.NotNull(subtitle);
        Assert.IsType<VideoIndexerJson>(subtitle.OriginalFormat);
        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal("First", subtitle.Paragraphs[0].Text);
        Assert.Equal(0, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(5750, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(5750, subtitle.Paragraphs[1].StartTime.TotalMilliseconds);
        Assert.Equal(7010, subtitle.Paragraphs[1].EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData("0:00:01.5", "0:00:03", 1500, 3000)]
    [InlineData("1:00:00", "1:00:01", 3600000, 3601000)]
    [InlineData("00:00:02.1250000", "00:00:03.5000000", 2125, 3500)]
    [InlineData("0:00:00.0000001", "0:00:05.1234567", 0.0001, 5123.4567)]
    [InlineData("00:02:03:250", "00:02:04:875", 123250, 124875)]
    [InlineData("25:00:00.123", "25:00:00.456", 90000123, 90000456)]
    public void ReadsBothTimestamps(string start, string end, double startMs, double endMs)
    {
        var json = $$$"""
            {"transcript":[{"text":"Test","instances":[{"start":"{{{start}}}","end":"{{{end}}}"}]}]}
            """;
        var subtitle = new Subtitle();
        new VideoIndexerJson().LoadSubtitle(subtitle, json.SplitToLines(), "video.json");

        var cue = Assert.Single(subtitle.Paragraphs);
        Assert.Equal(startMs, cue.StartTime.TotalMilliseconds, 4);
        Assert.Equal(endMs, cue.EndTime.TotalMilliseconds, 4);
    }

    [Fact]
    public void SkipsMalformedEntriesAndKeepsTheNextCue()
    {
        const string json = """
            {"transcript":[
                {"text":"Incomplete","instances":[{"start":"00:01.500","end":"00:00:03.000"}]},
                {"instances":[{"start":"0:00:03.001","end":"0:00:03.003"}]},
                {"text":"Valid","instances":[{"start":"0:00:04.5","end":"0:00:05.25"}]}
            ]}
            """;
        var format = new VideoIndexerJson();
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, json.SplitToLines(), "video.json");

        Assert.Equal("Valid", Assert.Single(subtitle.Paragraphs).Text);
        Assert.Equal(2, format.ErrorCount);
    }
}
