using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class PremiereMarkerTextTest
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\u2028")]
    public void TabsAndLineBreaksKeepMarkerTextInItsColumns(string lineBreak)
    {
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Left\tRight" + lineBreak + "Bottom", 1000, 3000));
        source.Paragraphs.Add(new Paragraph("Next", 4000, 6000));
        var format = new AdobePremiereMarkersCsv();
        var lines = format.ToText(source, "markers").SplitToLines();

        Assert.All(lines.Where(l => l.Length > 0), l => Assert.Equal(6, l.Split('\t').Length));
        var columns = lines[1].Split('\t');
        Assert.Equal("Left Right Bottom", columns[0]);
        Assert.Equal("Left Right Bottom", columns[1]);
        Assert.Equal("00:00:01:00", columns[2]);
        Assert.Equal("00:00:03:00", columns[3]);

        var result = Subtitle.Parse(lines, ".csv");
        Assert.IsType<AdobePremiereMarkersCsv>(result.OriginalFormat);
        Assert.Equal(new[] { "Left Right Bottom", "Next" }, result.Paragraphs.Select(p => p.Text));
        Assert.Equal(1000, result.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(3000, result.Paragraphs[0].EndTime.TotalMilliseconds);
    }
}
