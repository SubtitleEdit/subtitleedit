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

    [Theory]
    [InlineData(@"{\an8\pos(100,50)\clip(0,0,320,240)}ONE|TWO", @"{\an8\pos(100,50)\clip(0,0,320,240)}ONE", @"{\an8\pos(100,50)\clip(0,0,320,240)}TWO")]
    [InlineData(@"{\iclip(0,0,320,240)\q2}ONE|TWO", @"{\iclip(0,0,320,240)\q2}ONE", @"{\iclip(0,0,320,240)\q2}TWO")]
    [InlineData(@"ONE|{\clip(0,0,320,240)}TWO", @"{\clip(0,0,320,240)}ONE", @"{\clip(0,0,320,240)}TWO")]
    [InlineData(@"{\an8}ONE|TWO", @"{\an8}ONE", @"{\an8}TWO")]
    [InlineData(@"{\an8\pos(192,40)\fad(200,200)}ONE|TWO", @"{\an8\pos(192,40)\fad(200,200)}ONE", @"{\an8\pos(192,40)}TWO")]
    [InlineData(@"{\an2}ONE|TWO{\a6}", @"{\an2}ONE", @"{\an2}TWO{\a6}")]
    [InlineData(@"{\i1\c&H00FFFF&}ONE|TWO", @"{\i1\c&H00FFFF&}ONE", @"{\i1\c&H00FFFF&}TWO")]
    // Both the dialogue style and a named style can enable formatting by default.
    [InlineData(@"{\i1}ONE{\i0}|TWO", @"{\i1}ONE{\i0}", @"{\i0}TWO")]
    [InlineData(@"{\rItalic\i0}ONE|TWO", @"{\rItalic\i0}ONE", @"{\rItalic\i0}TWO")]
    [InlineData(@"{\rBold\b0}ONE|TWO", @"{\rBold\b0}ONE", @"{\rBold\b0}TWO")]
    [InlineData(@"{\u0\s0}ONE{\r}|TWO", @"{\u0\s0}ONE{\r}", "TWO")]
    [InlineData(@"{\fs40}ONE{\fs+5}|TWO", @"{\fs40}ONE{\fs+5}", @"{\fs40\fs+5}TWO")]
    [InlineData(@"{\fs+3}ONE{\fs-2}|TWO", @"{\fs+3}ONE{\fs-2}", @"{\fs+3\fs-2}TWO")]
    [InlineData(@"{\fs40\fs+5}ONE{\fs20}|TWO", @"{\fs40\fs+5}ONE{\fs20}", @"{\fs20}TWO")]
    [InlineData(@"{\fs40\fs+5}ONE{\fs}|TWO", @"{\fs40\fs+5}ONE{\fs}", "TWO")]
    [InlineData("<font color=\"#ffff00\"><i>ONE|TWO</i></font>", "<font color=\"#ffff00\"><i>ONE</i></font>", "<font color=\"#ffff00\"><i>TWO</i></font>")]
    [InlineData(@"{\alpha&H00&}ONE{\1a&HFF&}{\alpha&H80&}|TWO", @"{\alpha&H00&}ONE{\1a&HFF&}{\alpha&H80&}", @"{\alpha&H80&}TWO")]
    // one channel cannot be reset inside "\alpha", so no overrides are carried
    [InlineData(@"{\rHid\alpha&H80&}ONE{\1a}|TWO", @"{\rHid\alpha&H80&}ONE{\1a}", "TWO")]
    // A later style reset or replacement removes the ambiguous channel reset.
    [InlineData(@"{\alpha&H80&\1a}ONE{\rItalic\i0}|TWO", @"{\alpha&H80&\1a}ONE{\rItalic\i0}", @"{\rItalic\i0}TWO")]
    [InlineData(@"{\alpha&H80&\1a}ONE{\alpha&H20&}|TWO", @"{\alpha&H80&\1a}ONE{\alpha&H20&}", @"{\alpha&H20&}TWO")]
    // Movement prevents copying position and alignment, but a static clip still applies.
    [InlineData(@"{\an8\move(1,2,3,4)\clip(0,0,320,240)}ONE|TWO", @"{\an8\move(1,2,3,4)\clip(0,0,320,240)}ONE", @"{\clip(0,0,320,240)}TWO")]
    // Animated, drawing and karaoke overrides stay with their original text.
    [InlineData(@"{\an8\alpha&HFF&\t(0,500,\alpha&H00&)}ONE|TWO", @"{\an8\alpha&HFF&\t(0,500,\alpha&H00&)}ONE", @"{\an8}TWO")]
    [InlineData(@"{\alpha&HFF&}ONE|{\t(0,500,\alpha&H00&)}TWO", @"{\alpha&HFF&}ONE", @"{\t(0,500,\alpha&H00&)}TWO")]
    [InlineData(@"{\an8\move(1,2,3,4)\frz30}ONE|TWO", @"{\an8\move(1,2,3,4)\frz30}ONE", "TWO")]
    [InlineData(@"{\org(320,240)\frz180}ONE|TWO", @"{\org(320,240)\frz180}ONE", "TWO")]
    [InlineData(@"{\2a&HFF&\k50}ONE|{\k50}TWO", @"{\2a&HFF&\k50}ONE", @"{\k50}TWO")]
    public void BothPartsKeepTheTagsOfTheLine(string text, string first, string second)
    {
        static string Expand(string s) => s
            .Replace("ONE", "We never thought we would win.")
            .Replace("TWO", "But the roof is still standing.")
            .Replace("|", Environment.NewLine);

        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(Expand(text), 1000, 7000));

        var result = SplitLongLinesHelper.SplitLongLinesInSubtitle(subtitle, 40, 43);

        Assert.Equal(2, result.Paragraphs.Count);
        Assert.Equal(Expand(first), result.Paragraphs[0].Text);
        Assert.Equal(Expand(second), result.Paragraphs[1].Text);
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
