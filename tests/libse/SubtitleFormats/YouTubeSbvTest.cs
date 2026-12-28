using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class YouTubeSbvTest
{
    private static List<string> Sample(string line, bool blankLine)
    {
        var lines = new List<string> { "0:00:01.000,0:00:03.000", "First" };
        if (blankLine)
        {
            lines.Add(string.Empty);
        }

        lines.Add(line);
        lines.Add("Second، ¡hello!");
        return lines;
    }

    [Theory]
    [InlineData("0:00:04.000,0:00:06.000 ", true)]
    [InlineData("0:00:04.000,0:00:06.000\t", false)]
    [InlineData("0:00:04.000،0:00:06.000", true)]
    [InlineData("0¡00¡04.000,0¡00¡06.000", false)]
    [InlineData("0:00:04.000,0:00:06.000", true)]
    public void RecognizesTheNextCueWithOrWithoutABlankLine(string timing, bool blankLine)
    {
        var lines = Sample(timing, blankLine);
        var loaded = Subtitle.Parse(lines, ".sbv");

        Assert.NotNull(loaded);
        Assert.IsType<YouTubeSbv>(loaded.OriginalFormat);
        Assert.Equal(2, loaded.Paragraphs.Count);
        Assert.Equal("First", loaded.Paragraphs[0].Text);
        var next = loaded.Paragraphs[1];
        Assert.Equal(4000, next.StartTime.TotalMilliseconds);
        Assert.Equal(6000, next.EndTime.TotalMilliseconds);
        Assert.Equal("Second، ¡hello!", next.Text);
    }

    [Theory]
    [InlineData("2147483648:00:04.000,0:00:06.000 ", true)]
    [InlineData("2147483648:00:04.000,0:00:06.000 ", false)]
    [InlineData("٠:٠٠:٠٤.٠٠٠،٠:٠٠:٠٦.٠٠٠", true)]
    [InlineData("٠:٠٠:٠٤.٠٠٠،٠:٠٠:٠٦.٠٠٠", false)]
    [InlineData("10.0.0.1,10.0.0.2", false)]
    [InlineData("Then at 12:30.", true)]
    public void KeepsNonTimingLinesAsDialogue(string text, bool blankLine)
    {
        var lines = Sample(text, blankLine);
        var format = new YouTubeSbv();
        var loaded = new Subtitle();
        format.LoadSubtitle(loaded, lines, "sample.sbv");
        Assert.Equal(0, format.ErrorCount);
        Assert.Equal(string.Join(Environment.NewLine, "First", text.TrimEnd(), "Second، ¡hello!"), Assert.Single(loaded.Paragraphs).Text);
    }
}
