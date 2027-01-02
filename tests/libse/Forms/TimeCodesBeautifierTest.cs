using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms;

namespace LibSETests.Forms;

public class TimeCodesBeautifierTest
{
    [Theory]
    [InlineData(71571)]
    [InlineData(71572)] // frame 1716 at 23.976 is exactly 71571.5 ms: either whole ms is on the frame
    [InlineData(500)] // frame 12 is 500.5 ms, but computes as 500.49999999999994
    [InlineData(501)]
    public void Beautify_TimeWithinHalfMsOfFrame_IsNotMoved(double startMs)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello", startMs, startMs + 2000));

        new TimeCodesBeautifier(subtitle, 23.976, new List<double>(), new List<double>()).Beautify();

        Assert.Equal(startMs, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData(499, 500)]
    [InlineData(502, 501)]
    public void Beautify_HalfMillisecondFrame_ChoosesCloserTimestamp(double startMs, double expected)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello", startMs, startMs + 2000));

        new TimeCodesBeautifier(subtitle, 23.976, new List<double>(), new List<double>()).Beautify();

        Assert.Equal(expected, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
    }

    /// <summary>
    /// With a video starting at 0.02 s the 25 fps frames are at 20, 60, 100... ms (#17149). A time on
    /// the 0-based grid (1000 ms) is half a frame off that grid and must still be moved.
    /// </summary>
    [Fact]
    public void Beautify_WithTimelineOffset_MovesTimeOnTheZeroBasedGrid()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello", 1000, 3000));

        new TimeCodesBeautifier(subtitle, 25, new List<double>(), new List<double>(), 20).Beautify();

        var startFrames = (subtitle.Paragraphs[0].StartTime.TotalMilliseconds - 20) / 40.0;
        Assert.Equal(Math.Round(startFrames), startFrames, 3);
    }

    [Theory]
    [InlineData(71571 + 42)]
    [InlineData(71572 + 42)] // frame 1716 at 23.976 on a video starting at 42 ms
    public void Beautify_WithTimelineOffset_TimeWithinHalfMsOfFrame_IsNotMoved(double startMs)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello", startMs, startMs + 2000));

        new TimeCodesBeautifier(subtitle, 23.976, new List<double>(), new List<double>(), 42).Beautify();

        Assert.Equal(startMs, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
    }
}
