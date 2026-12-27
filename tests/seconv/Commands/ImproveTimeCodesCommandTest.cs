using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using SeConv.Commands;
using Xunit;

namespace SeConvTests.Commands;

public class ImproveTimeCodesCommandTest
{
    [Theory]
    [InlineData(0, "aresample=async=1:first_pts=0")]
    [InlineData(-0.02, "aresample=async=1:first_pts=0")]
    [InlineData(0.9, "aresample=async=1:first_pts=0,adelay=delays=900:all=1")]
    public void BuildExtractArguments_KeepsTheAudioOnTheSubtitleTimeline(double startSeconds, string filter)
    {
        var arguments = ImproveTimeCodesCommand.BuildExtractArguments("in.mkv", "out.wav", startSeconds);

        Assert.Equal(filter, arguments[Array.IndexOf(arguments, "-af") + 1]);
        Assert.Equal("out.wav", arguments[^1]);
    }

    [Theory]
    [InlineData(0.9, 0.9)]
    [InlineData(3600, 0)] // every cue is over before the file starts, so they count from its start
    public void GetTimelineStart_FollowsTheCues(double startSeconds, double expected)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("First", 500, 800));
        subtitle.Paragraphs.Add(new Paragraph("Last", 2000, 3000));

        Assert.Equal(expected, ImproveTimeCodesCommand.GetTimelineStart(subtitle, startSeconds));
    }

    [Fact]
    public void Apply_LeavesUnconfirmedCueUntouchedAndKeepsText()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Retimed cue", 2000, 3000));
        subtitle.Paragraphs.Add(new Paragraph("Cue to review", 5000, 6000));
        SubtitleRetimer.Line[] lines = [new("Retimed cue", 2, 3), new("Cue to review", 5, 6)];
        SubtitleRetimer.LineResult[] results =
        [
            new(1, 2, SubtitleRetimer.LineStatus.Retimed),
            new(3.6, 4.6, SubtitleRetimer.LineStatus.LargeMoveUnconfirmed),
        ];

        Assert.Equal((1, 1), ImproveTimeCodesCommand.Apply(subtitle, lines, results, 0));
        Assert.Equal(1000, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(2000, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(5000, subtitle.Paragraphs[1].StartTime.TotalMilliseconds);
        Assert.Equal(6000, subtitle.Paragraphs[1].EndTime.TotalMilliseconds);
        Assert.Equal("Cue to review", subtitle.Paragraphs[1].Text);
    }

    [Fact]
    public void Apply_UnconfirmedCueWithFallback_TakesTheFallbackAndKeepsTheGap()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Follows its neighbours", 10000, 11800));
        subtitle.Paragraphs.Add(new Paragraph("Retimed next", 12000, 13800));
        SubtitleRetimer.Line[] lines = [new("Follows its neighbours", 10, 11.8), new("Retimed next", 12, 13.8)];
        SubtitleRetimer.LineResult[] results =
        [
            new(9.8, 11.6, SubtitleRetimer.LineStatus.LargeMoveUnconfirmed) { Fallback = (9, 10.8) },
            new(11, 12.8, SubtitleRetimer.LineStatus.Retimed),
        ];

        Assert.Equal((2, 1), ImproveTimeCodesCommand.Apply(subtitle, lines, results, 0.024));
        Assert.Equal(9000, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(10800, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(11000, subtitle.Paragraphs[1].StartTime.TotalMilliseconds);
    }
}
