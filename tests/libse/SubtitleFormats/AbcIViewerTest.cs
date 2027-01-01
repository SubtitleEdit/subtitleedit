using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class AbcIViewerTest
{
    [Fact]
    public void RoundTripKeepsMillisecondsBelowOneHundred()
    {
        var format = new AbcIViewer();
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("First", 1050, 2080));
        source.Paragraphs.Add(new Paragraph("Second", 3005, 4099));

        var xml = format.ToText(source, "");
        var parsed = Subtitle.Parse(xml.SplitToLines(), ".xml");

        Assert.NotNull(parsed);
        Assert.IsType<AbcIViewer>(parsed.OriginalFormat);
        Assert.Equal(source.Paragraphs.Select(p => p.StartTime.TotalMilliseconds), parsed.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
        Assert.Equal(source.Paragraphs.Select(p => p.EndTime.TotalMilliseconds), parsed.Paragraphs.Select(p => p.EndTime.TotalMilliseconds));
    }

    [Fact]
    public void StillReadsTwoDigitFractionsAsCentiseconds()
    {
        const string xml = """<root><reel><title start="00:00:01:50" end="00:00:02:08">First</title></reel></root>""";
        var parsed = Subtitle.Parse(xml.SplitToLines(), ".xml");

        Assert.NotNull(parsed);
        var cue = Assert.Single(parsed.Paragraphs);
        Assert.Equal(1500, cue.StartTime.TotalMilliseconds);
        Assert.Equal(2080, cue.EndTime.TotalMilliseconds);
    }
}
