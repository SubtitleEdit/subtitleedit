using System.Xml.Linq;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

// The space in "<i>very</i> <b>loud</b>" is the whole content of an XML text node
public class TtmlSpaceBetweenTagsTest
{
    [Theory]
    [InlineData(typeof(TimedText10))]
    [InlineData(typeof(TimedTextImsc11))]
    [InlineData(typeof(NetflixImsc11Japanese))]
    [InlineData(typeof(TimedTextNoNs))]
    public void SaveKeepsSpaceBetweenTwoTags(Type formatType)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("I said <i>very</i> <b>loud</b> words", 1000, 3000));

        var xml = XDocument.Parse(format.ToText(subtitle, "test"), LoadOptions.PreserveWhitespace);

        var p = xml.Descendants().Single(e => e.Name.LocalName == "p");
        Assert.Equal("I said very loud words", p.Value.Trim());
    }

    [Theory]
    [InlineData(typeof(TimedText10))]
    [InlineData(typeof(TimedTextImsc11))]
    [InlineData(typeof(NetflixImsc11Japanese))]
    [InlineData(typeof(TimedTextNoNs))]
    public void SpaceBetweenTwoStyledWordsSurvivesSaveAndLoad(Type formatType)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("<i>Hello</i> <b>world</b>", 1000, 3000));

        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, format.ToText(subtitle, "test").SplitToLines(), "test.xml");

        var text = Assert.Single(reloaded.Paragraphs).Text;
        Assert.Equal("Hello world", HtmlUtil.RemoveHtmlTags(text));
    }

    [Theory]
    [InlineData(typeof(TimedTextImsc11))]
    [InlineData(typeof(NetflixImsc11Japanese))]
    public void LoadKeepsSpaceBetweenTwoSpansButNotIndentation(Type formatType)
    {
        const string xml = """
            <tt xmlns="http://www.w3.org/ns/ttml" xmlns:tts="http://www.w3.org/ns/ttml#styling">
              <body>
                <div>
                  <p begin="00:00:01.000" end="00:00:03.000">
                    <span tts:fontStyle="italic">Hello</span> <span tts:fontStyle="italic">world</span>
                  </p>
                </div>
              </body>
            </tt>
            """;
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;

        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, xml.SplitToLines(), "test.xml");

        Assert.Equal("<i>Hello</i> <i>world</i>", Assert.Single(subtitle.Paragraphs).Text);
    }

    [Theory]
    [InlineData(typeof(TimedText10))]
    [InlineData(typeof(TimedTextImsc11))]
    [InlineData(typeof(NetflixImsc11Japanese))]
    [InlineData(typeof(TimedTextNoNs))]
    public void LoadRespectsXmlSpaceAroundLineBreaks(Type formatType)
    {
        var ns = formatType == typeof(TimedTextNoNs) ? "" : "xmlns=\"http://www.w3.org/ns/ttml\"";
        var xml = $"""
            <tt {ns} xmlns:tt="http://www.w3.org/ns/ttml" xml:lang="en">
              <body>
                <div>
                  <p begin="00:00:01.000" end="00:00:03.000" xml:space="default"><span>A</span> <br/> <span>B</span> <tt:br/> <span>C</span></p>
                  <p begin="00:00:04.000" end="00:00:06.000" xml:space="preserve"><span>A</span> <br/> <span>B</span></p>
                </div>
              </body>
            </tt>
            """;
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, xml.SplitToLines(), "test.xml");

        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal($"A{Environment.NewLine}B{Environment.NewLine}C", subtitle.Paragraphs[0].Text);
        Assert.Equal($"A {Environment.NewLine} B", subtitle.Paragraphs[1].Text);
    }
}
