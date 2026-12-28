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

    private static Subtitle Split(int minimumGap, double start, double end, string text = LongText)
    {
        var oldGap = Configuration.Settings.General.MinimumMillisecondsBetweenLines;
        try
        {
            Configuration.Settings.General.MinimumMillisecondsBetweenLines = minimumGap;

            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph(text, start, end));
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
        var first = result.Paragraphs[0];
        var second = result.Paragraphs[1];
        Assert.Equal(1000, first.StartTime.TotalMilliseconds);
        Assert.True(first.DurationTotalMilliseconds >= 1);
        Assert.Equal(minimumGap, second.StartTime.TotalMilliseconds - first.EndTime.TotalMilliseconds, 6);
        Assert.True(second.DurationTotalMilliseconds >= 1);
        Assert.Equal(result.Paragraphs[2].StartTime.TotalMilliseconds, second.EndTime.TotalMilliseconds);
        Assert.Equal(7000, second.EndTime.TotalMilliseconds);
    }

    [Fact]
    public void ExactlyOneMillisecondPerHalf_AllowsSplit()
    {
        const string line = "This sentence is long enough to need a split on its own.";
        var result = Split(24, 1000, 1026, line + Environment.NewLine + line);

        Assert.Equal(3, result.Paragraphs.Count);
        Assert.Equal(1001, result.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(1025, result.Paragraphs[1].StartTime.TotalMilliseconds);
        Assert.Equal(1026, result.Paragraphs[1].EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(25)]
    public void InsufficientTimeForTwoCuesAndGap_LeavesCueIntact(int duration)
    {
        AssertUnchanged(LongText, duration);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnevenSplitWithoutTimeForOneHalf_LeavesCueIntact(bool shortFirst)
    {
        const string longer = "This sentence is long enough to need a split on its own.";
        var text = shortFirst ? "Hi." + Environment.NewLine + longer : longer + Environment.NewLine + "Hi.";
        AssertUnchanged(text, 100);
    }

    private static void AssertUnchanged(string text, int duration)
    {
        var result = Split(24, 1000, 1000 + duration, text);

        Assert.Equal(2, result.Paragraphs.Count);
        Assert.Equal(text, result.Paragraphs[0].Text);
        Assert.Equal(1000, result.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(1000 + duration, result.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(1000 + duration, result.Paragraphs[1].StartTime.TotalMilliseconds);
    }
}
