using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class NVivoTranscriptTest
{
    [Fact]
    public void RoundTripsAcrossTheFirstHour()
    {
        var format = new NVivoTranscript();
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Before the hour", 3_599_000, 3_599_999) { Actor = "HOST:" });
        source.Paragraphs.Add(new Paragraph("At the hour", 3_600_000, 3_602_000) { Actor = "GUEST:" });
        source.Paragraphs.Add(new Paragraph("After the hour", 3_723_000, 3_725_000));

        var parsed = Subtitle.Parse(format.ToText(source, "").SplitToLines(), ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(source.Paragraphs.Select(p => p.StartTime.TotalMilliseconds), parsed.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
        Assert.Equal(source.Paragraphs.Select(p => p.Text), parsed.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { "HOST:", "GUEST:", "UNKNOWN1:" }, parsed.Paragraphs.Select(p => p.Actor));
    }

    [Fact]
    public void KeepsDialogueAfterAnExtraTab()
    {
        var lines = new List<string> { "59:59\tHOST:\tFirst", "1:00:00\tHOST:\tSecond\tcontinued" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(new[] { "First", "Second continued" }, parsed.Paragraphs.Select(p => p.Text));
    }

    [Theory]
    [InlineData("1:00:02\tGuest:\tSecond")]
    [InlineData("1:00:02 Second")]
    [InlineData("1:00:02.000\tSecond")]
    public void DoesNotClaimPartOfAMixedTranscript(string middle)
    {
        var lines = new List<string> { "1:00:00\tHOST:\tFirst", middle, "1:00:04\tHOST:\tThird" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.Equal(3, parsed.Paragraphs.Count);
        Assert.EndsWith("Second", parsed.Paragraphs[1].Text);
    }

    [Fact]
    public void DoesNotClaimMixedInputAfterTooManyUnrecognizedLines()
    {
        var lines = new List<string> { "9:59:49\tGuest:\tKeep me" };
        lines.AddRange(Enumerable.Range(50, 10).Select(i => $"9:59:{i}\tHOST:\tText"));
        lines.AddRange(Enumerable.Range(0, 12).Select(i => $"10:00:{i:00}\tHOST:\tText"));

        var parsed = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(parsed);
        Assert.Equal(lines.Count, parsed.Paragraphs.Count);
        Assert.EndsWith("Keep me", parsed.Paragraphs[0].Text);
    }

    [Fact]
    public void EmptyDialogueDoesNotMakeAMixedTranscriptMatch()
    {
        var lines = new List<string>
        {
            "01:00:00\tHOST:\tFirst", "01:00:02\tHOST:\t\u200B",
            "01:00:04\tHOST:\tThird\tcontinued", "01:00:06\tGuest:\tKeep me",
        };

        var parsed = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(parsed);
        Assert.EndsWith("Keep me", parsed.Paragraphs.Last().Text);
    }

    [Fact]
    public void LeavesExplicitEndTimesToUnknown59()
    {
        var lines = new List<string> { "00:00:01\t1:\tHello\t00:00:02", "00:00:05\t2:\tGoodbye\t00:00:06" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<UnknownSubtitle59>(parsed.OriginalFormat);
        Assert.Equal(new double[] { 2000, 6000 }, parsed.Paragraphs.Select(p => p.EndTime.TotalMilliseconds));
    }

    [Theory]
    [InlineData("01:00:00", "01:00:02", "01:00:04", 3_600_000, 3_602_000)]
    [InlineData("59:59", "1:00:00", "1:00:04", 3_599_000, 3_600_000)]
    public void KeepsCompleteCuesBeforeATrailingTimestamp(string first, string second, string last, double start, double nextStart)
    {
        var lines = new List<string> { $"{first}\tHOST:\tFirst", $"{second}\tGUEST:\tSecond", last, "" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(new[] { "First", "Second" }, parsed.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { "HOST:", "GUEST:" }, parsed.Paragraphs.Select(p => p.Actor));
        Assert.Equal(new[] { start, nextStart }, parsed.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
    }

    [Fact]
    public void KeepsSingleCueBeforeATrailingTimestamp()
    {
        var parsed = Subtitle.Parse(new List<string> { "1:00:00\tHOST:\tOnly\tline", "1:00:04" }, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal("Only line", Assert.Single(parsed.Paragraphs).Text);
    }

    [Theory]
    [InlineData("01:00:02")]
    [InlineData("01:00:02\tGuest:\tKeep me")]
    public void TrailingTimestampDoesNotRelaxDetectionForMixedInput(string middle)
    {
        var lines = new List<string> { "01:00:00\tHOST:\tFirst", middle, "01:00:03\tHOST:\tThird", "01:00:04" };

        Assert.False(new NVivoTranscript().IsMine(lines, ""));
    }

    [Theory]
    [InlineData("1:02:03", 3_723_000)]
    [InlineData("01:02:03", 3_723_000)]
    [InlineData("10:02:03", 36_123_000)]
    public void ReadsHourTimestamps(string timestamp, double expectedStart)
    {
        var parsed = Subtitle.Parse(new List<string> { $"{timestamp}\tHOST:\tWelcome" }, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(expectedStart, Assert.Single(parsed.Paragraphs).StartTime.TotalMilliseconds);
    }
}
