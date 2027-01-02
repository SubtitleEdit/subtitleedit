using System.Xml.Linq;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

[Collection("NonParallelTests")]
public class IssXmlTest
{
    [Theory]
    [InlineData(25, 1800, "0")]
    [InlineData(30, 1800, "0")]
    [InlineData(29.97, 1667, "1")]
    [InlineData(30000.0 / 1001, 1667, "1")]
    public void ExportUsesTheSelectedFrameRate(double frameRate, int start, string flag)
    {
        var general = Configuration.Settings.General;
        var oldFrameRate = general.CurrentFrameRate;
        var oldSmpte = general.CurrentVideoIsSmpte;
        try
        {
            general.CurrentFrameRate = frameRate;
            general.CurrentVideoIsSmpte = false;
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("Hello", start, 3800));
            var format = new IssXml();

            var output = format.ToText(subtitle, "test");
            var property = Assert.Single(XDocument.Parse(output).Descendants("FcpProperty"));
            Assert.Equal(flag, property.Attribute("Use2997DropFrame")?.Value);

            var reloaded = new Subtitle();
            format.LoadSubtitle(reloaded, output.SplitToLines(), "test.ats");
            var cue = Assert.Single(reloaded.Paragraphs);
            Assert.Equal(start, cue.StartTime.TotalMilliseconds);
            Assert.Equal(3800, cue.EndTime.TotalMilliseconds);
        }
        finally
        {
            general.CurrentFrameRate = oldFrameRate;
            general.CurrentVideoIsSmpte = oldSmpte;
        }
    }
}
