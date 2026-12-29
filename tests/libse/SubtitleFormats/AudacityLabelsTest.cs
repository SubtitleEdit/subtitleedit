using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class AudacityLabelsTest
{
    [Fact]
    public void DetectsExtendedLabelsWithFrequencyRanges()
    {
        var lines = new List<string>
        {
            "1.250000\t1.250000\tClick",
            "\\\t6928.456055\t6928.456055",
            "2.000000\t3.500000\tVoice",
            "\\\t-1.000000\t6334.588867",
        };
        var format = SubtitleFormat.AllSubtitleFormats.First(f => f.IsTextBased && f.IsMine(lines, "labels.txt"));
        Assert.IsType<AudacityLabels>(format);

        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, lines, "labels.txt");
        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal("Click", subtitle.Paragraphs[0].Text);
        Assert.Equal(1250, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(1250, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal("Voice", subtitle.Paragraphs[1].Text);
        Assert.Equal(2000, subtitle.Paragraphs[1].StartTime.TotalMilliseconds);
        Assert.Equal(3500, subtitle.Paragraphs[1].EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData("\\\tNaN\t200")]
    [InlineData("\\\t100\tInfinity")]
    [InlineData("\\\t-20.000000\t500")]
    public void RejectsInvalidFrequencies(string row)
    {
        var lines = new List<string> { "1.000000\t2.000000\tVoice", row };
        Assert.False(new AudacityLabels().IsMine(lines, "labels.txt"));
    }

    [Fact]
    public void OnlyOneNumericFrequencyRowMayFollowALabel()
    {
        const string label = "1.000000\t2.000000\tVoice";
        const string range = "\\\t100.000000\t900.000000";
        var format = new AudacityLabels();

        Assert.True(format.IsMine(new List<string> { label }, "labels.txt"));
        Assert.True(format.IsMine(new List<string> { label, "\\\t8908.015625\t-1.000000" }, "labels.txt"));
        Assert.False(format.IsMine(new List<string> { range, label }, "labels.txt"));
        Assert.False(format.IsMine(new List<string> { label, range, range }, "labels.txt"));
        Assert.False(format.IsMine(new List<string> { label, "\\\tlow\thigh" }, "labels.txt"));
    }
}
