using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms;

namespace LibSETests.Forms;

/// <summary>
/// The second half of a split subtitle ended half the minimum gap later than the
/// original, so it ran into a following subtitle that started right away.
/// </summary>
public class SplitLongLinesHelperTest
{
    private const string LongText = "I never thought that we would make it back home before the storm arrived, but here we are and the roof is still standing.";

    private static Subtitle Split(int minimumGap, double start, double end)
    {
        var oldGap = Configuration.Settings.General.MinimumMillisecondsBetweenLines;
        try
        {
            Configuration.Settings.General.MinimumMillisecondsBetweenLines = minimumGap;

            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph(LongText, start, end));
            subtitle.Paragraphs.Add(new Paragraph("Next one.", end, end + 2000));

            return SplitLongLinesHelper.SplitLongLinesInSubtitle(subtitle, 86, 43);
        }
        finally
        {
            Configuration.Settings.General.MinimumMillisecondsBetweenLines = oldGap;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(84)]
    public void SecondPartEndsWhereTheOriginalEnded(int minimumGap)
    {
        var result = Split(minimumGap, 1000, 7000);

        Assert.Equal(3, result.Paragraphs.Count);
        Assert.Equal(7000, result.Paragraphs[1].EndTime.TotalMilliseconds);
    }

    [Fact]
    public void LineShorterThanTheGap_SecondPartKeepsAPositiveDuration()
    {
        var result = Split(24, 1000, 1020);

        Assert.True(result.Paragraphs[1].DurationTotalMilliseconds > 0);
    }
}
