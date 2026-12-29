using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class WhisperRawTest
{
    [Fact]
    public void KeepsSegmentSpanningTheFirstHour()
    {
        var lines = new List<string>
        {
            "[59:57.000 --> 59:59.125] Before",
            "[59:59.125 --> 01:00:01.250] Across the hour",
            "[01:00:01.250 --> 01:00:03.000] After",
        };
        var format = new WhisperRaw();
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, lines, "transcript.txt");

        Assert.Equal(3, subtitle.Paragraphs.Count);
        var middle = subtitle.Paragraphs[1];
        Assert.Equal("Across the hour", middle.Text);
        Assert.Equal(3599125, middle.StartTime.TotalMilliseconds);
        Assert.Equal(3601250, middle.EndTime.TotalMilliseconds);
        Assert.Equal(middle.StartTime.TotalMilliseconds, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(middle.EndTime.TotalMilliseconds, subtitle.Paragraphs[2].StartTime.TotalMilliseconds);
    }

    [Fact]
    public void ShortTimeCodesEndAtTheClosingBracket()
    {
        var lines = new List<string>
        {
            "[00:02,500 --> 00:04,250]Hello",
            "[00:04,250 --> 00:05,000]",
        };
        var subtitle = new Subtitle();
        new WhisperRaw().LoadSubtitle(subtitle, lines, "transcript.txt");

        var p = Assert.Single(subtitle.Paragraphs);
        Assert.Equal("Hello", p.Text);
        Assert.Equal(2500, p.StartTime.TotalMilliseconds);
        Assert.Equal(4250, p.EndTime.TotalMilliseconds);
    }
}
