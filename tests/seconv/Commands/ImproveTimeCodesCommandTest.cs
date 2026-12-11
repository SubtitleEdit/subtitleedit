using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using SeConv.Commands;
using Xunit;

namespace SeConvTests.Commands;

public class ImproveTimeCodesCommandTest
{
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
}
