using System.Xml.Linq;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

[Collection("NonParallelTests")]
public class TimedTextImsc11Test
{
    [Theory]
    [InlineData(nameof(TimedText10), "params", 60)]
    [InlineData(nameof(TimedText10), "ttp", 120)]
    [InlineData(nameof(TimedTextImsc11), "ttp", 15)]
    [InlineData(nameof(TimedTextImsc11), "params", 60)]
    [InlineData(nameof(TimedTextImscRosetta), "ttp", 60)]
    [InlineData(nameof(NetflixImsc11Japanese), "ttp", 24)]
    [InlineData(nameof(TimedTextNoNs), "params", 30)]
    public void FrameOffsetsUseDocumentParametersAcrossProfiles(string profile, string prefix, int rate)
    {
        SubtitleFormat format = profile switch
        {
            nameof(TimedText10) => new TimedText10(),
            nameof(TimedTextImsc11) => new TimedTextImsc11(),
            nameof(TimedTextImscRosetta) => new TimedTextImscRosetta(),
            nameof(NetflixImsc11Japanese) => new NetflixImsc11Japanese(),
            _ => new TimedTextNoNs(),
        };
        format.KeepDeclaredFrameRateLocal = true;
        var ns = format is TimedTextNoNs ? "" : "xmlns=\"http://www.w3.org/ns/ttml\"";
        var times = $"begin=\"{rate * 1000}f\" end=\"{rate * 1001}f\"";
        var cue = format is TimedTextImscRosetta ? $"<div {times}><p>Test</p></div>" : $"<div><p {times}>Test</p></div>";
        var input = $"""
            <tt {ns} xmlns:{prefix}="http://www.w3.org/ns/ttml#parameter"
                {prefix}:frameRate="{rate}" {prefix}:frameRateMultiplier="1000 1001">
              <body>{cue}</body>
            </tt>
            """;
        var general = Configuration.Settings.General;
        var oldRate = general.CurrentFrameRate;
        var oldSmpte = general.CurrentVideoIsSmpte;
        var oldSource = Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource;
        try
        {
            general.CurrentFrameRate = 25;
            general.CurrentVideoIsSmpte = false;
            var subtitle = new Subtitle();
            format.LoadSubtitle(subtitle, input.SplitToLines(), "test.ttml");
            var line = Assert.Single(subtitle.Paragraphs);
            Assert.Equal(1001000, line.StartTime.TotalMilliseconds);
            Assert.Equal(1002001, line.EndTime.TotalMilliseconds);
            Assert.Equal(25, general.CurrentFrameRate);
        }
        finally
        {
            general.CurrentFrameRate = oldRate;
            general.CurrentVideoIsSmpte = oldSmpte;
            Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = oldSource;
        }
    }

    [Theory]
    [InlineData(25, "Frames", 0, 600, "0f", "15f")]
    [InlineData(25, "Frames", 1000, 1600, "25f", "40f")]
    [InlineData(23.976, "Frames", 1001000, 1002001, "24000f", "24024f")]
    [InlineData(29.97, "Frames", 1001000, 1002001, "30000f", "30030f")]
    [InlineData(25, "hh:mm:ss:ff", 1000, 1600, "00:00:01:00", "00:00:01:15")]
    public void FrameTimesRoundTripWithSource(double fps, string mode, int start, int end, string beginText, string endText)
    {
        var settings = Configuration.Settings.SubtitleSettings;
        var general = Configuration.Settings.General;
        var oldRate = general.CurrentFrameRate;
        var oldMode = settings.TimedTextImsc11TimeCodeFormat;
        var oldSource = settings.TimedText10TimeCodeFormatSource;
        var oldSmpte = general.CurrentVideoIsSmpte;
        try
        {
            general.CurrentVideoIsSmpte = false;
            general.CurrentFrameRate = fps;
            settings.TimedTextImsc11TimeCodeFormat = mode;
            var format = new TimedTextImsc11();
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("Test", start, end));
            var xml = format.ToText(subtitle, "test");
            Assert.Contains($"begin=\"{beginText}\"", xml);
            Assert.Contains($"end=\"{endText}\"", xml);

            // Offset times must use the document rate even when the editor rate differs.
            if (mode == "Frames")
            {
                general.CurrentFrameRate = 30;
            }

            var loaded = new Subtitle();
            format.LoadSubtitle(loaded, xml.SplitToLines(), "test.ttml");
            var cue = Assert.Single(loaded.Paragraphs);
            Assert.Equal(start, cue.StartTime.TotalMilliseconds);
            Assert.Equal(end, cue.EndTime.TotalMilliseconds);

            settings.TimedTextImsc11TimeCodeFormat = "Source";
            var saved = format.ToText(loaded, "test");
            Assert.Contains($"begin=\"{beginText}\"", saved);
            Assert.Contains($"end=\"{endText}\"", saved);
        }
        finally
        {
            general.CurrentFrameRate = oldRate;
            general.CurrentVideoIsSmpte = oldSmpte;
            settings.TimedTextImsc11TimeCodeFormat = oldMode;
            settings.TimedText10TimeCodeFormatSource = oldSource;
        }
    }

    [Theory]
    [InlineData("ttp")]
    [InlineData("params")]
    public void SourceWithNoMultiplierKeepsItsIntegerFrameRate(string prefix)
    {
        var input = $"""
            <tt xmlns="http://www.w3.org/ns/ttml" xmlns:{prefix}="http://www.w3.org/ns/ttml#parameter"
                {prefix}:frameRate="25" {prefix}:timeBase="media" {prefix}:profile="http://www.w3.org/ns/ttml/profile/imsc1.1/text">
              <body><div><p begin="1500f" end="1525f">Test</p></div></body>
            </tt>
            """;
        var settings = Configuration.Settings.SubtitleSettings;
        var general = Configuration.Settings.General;
        var oldRate = general.CurrentFrameRate;
        var oldMode = settings.TimedTextImsc11TimeCodeFormat;
        var oldSource = settings.TimedText10TimeCodeFormatSource;
        try
        {
            var format = new TimedTextImsc11();
            var subtitle = new Subtitle();
            general.CurrentFrameRate = 30;
            format.LoadSubtitle(subtitle, input.SplitToLines(), "test.ttml");
            Assert.Equal(60000, Assert.Single(subtitle.Paragraphs).StartTime.TotalMilliseconds);
            general.CurrentFrameRate = 29.97;
            settings.TimedTextImsc11TimeCodeFormat = "Source";
            var saved = format.ToText(subtitle, "test");
            Assert.Contains("begin=\"1500f\"", saved);
            Assert.Contains("end=\"1525f\"", saved);
            Assert.DoesNotContain("1000 1001", saved);
        }
        finally
        {
            general.CurrentFrameRate = oldRate;
            settings.TimedTextImsc11TimeCodeFormat = oldMode;
            settings.TimedText10TimeCodeFormatSource = oldSource;
        }
    }

    [Fact]
    public void NewFileUsesRowAnchorsAndColumnAlignmentForAllNineRegions()
    {
        var doc = XDocument.Parse(new TimedTextImsc11().ToText(new Subtitle(), "test"));
        XNamespace tts = "http://www.w3.org/ns/ttml#styling";
        var regions = doc.Descendants(doc.Root!.Name.Namespace + "region")
            .ToDictionary(r => r.Attribute(XNamespace.Xml + "id")!.Value);
        Assert.Equal(9, regions.Count);

        foreach (var (row, origin, anchor) in new[]
                 {
                     ("top", "10% 10%", "before"),
                     ("center", "10% 30%", "center"),
                     ("bottom", "10% 50%", "after"),
                 })
        {
            foreach (var (column, align) in new[] { ("Left", "start"), ("Center", "center"), ("Right", "end") })
            {
                var region = regions[$"region.{row}{column}"];
                Assert.Equal(origin, region.Attribute(tts + "origin")?.Value);
                Assert.Equal("80% 40%", region.Attribute(tts + "extent")?.Value);
                Assert.Equal(anchor, region.Attribute(tts + "displayAlign")?.Value);
                Assert.Equal(align, region.Attribute(tts + "textAlign")?.Value);
            }
        }
    }

    [Fact]
    public void SimultaneousCuesKeepDistinctRegionsAndLineBreaksOnRoundTrip()
    {
        var format = new TimedTextImsc11();
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(@"{\an9}Top", 1000, 3000));
        subtitle.Paragraphs.Add(new Paragraph(@"{\an4}Middle", 1000, 3000));
        subtitle.Paragraphs.Add(new Paragraph("Bottom" + Environment.NewLine + "Second line", 1000, 3000));

        var loaded = new Subtitle();
        format.LoadSubtitle(loaded, format.ToText(subtitle, "test").SplitToLines(), "test.ttml");
        var doc = XDocument.Parse(format.ToText(loaded, "test"));
        var tt = doc.Root!.Name.Namespace;
        var cues = doc.Descendants(tt + "p").ToArray();
        Assert.Equal(new[] { "region.topRight", "region.centerLeft", "region.bottomCenter" },
            cues.Select(p => p.Attribute("region")?.Value));
        Assert.Single(cues[2].Elements(tt + "br"));
    }

    [Fact]
    public void EditingTextKeepsLegacyBottomCenterGeometryAndAlignment()
    {
        const string xml = """
            <tt xmlns="http://www.w3.org/ns/ttml" xmlns:tts="http://www.w3.org/ns/ttml#styling">
              <head><layout>
                <region xml:id="region.bottomCenter" tts:origin="17.583% 73.414%" tts:extent="64.844% 16.667%" tts:displayAlign="center" tts:textAlign="center"/>
              </layout></head>
              <body><div><p begin="00:00:01.000" end="00:00:02.000" region="region.bottomCenter">Hello</p></div></body>
            </tt>
            """;
        var format = new TimedTextImsc11();
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, xml.SplitToLines(), "test.ttml");
        Assert.Single(subtitle.Paragraphs).Text = "Edited";
        var saved = XDocument.Parse(format.ToText(subtitle, "test"));
        var tt = saved.Root!.Name.Namespace;
        var region = Assert.Single(saved.Descendants(tt + "region"));
        Assert.True(XNode.DeepEquals(XDocument.Parse(xml).Descendants(tt + "region").Single(), region));
        Assert.Equal("region.bottomCenter", saved.Descendants(tt + "p").Single().Attribute("region")?.Value);

        subtitle.Paragraphs[0].Text = @"{\an9}Moved";
        var moved = XDocument.Parse(format.ToText(subtitle, "test"));
        Assert.Equal("region.topRight", moved.Descendants(tt + "p").Single().Attribute("region")?.Value);
        var regions = moved.Descendants(tt + "region").ToDictionary(r => r.Attribute(XNamespace.Xml + "id")!.Value);
        Assert.Equal(2, regions.Count);
        Assert.True(XNode.DeepEquals(region, regions["region.bottomCenter"]));
        Assert.Contains("region.topRight", regions.Keys);
    }

    [Theory]
    [InlineData("lower", "70%", "")]
    [InlineData("upper", "5%", @"{\an8}")]
    public void PreserveCustomRegionAfterEditingText(string id, string y, string tag)
    {
        var format = new TimedTextImsc11();
        var xml = $"""
            <tt xmlns="http://www.w3.org/ns/ttml" xmlns:tts="http://www.w3.org/ns/ttml#styling">
              <head><layout>
                <region xml:id="{id}" tts:origin="10% {y}" tts:extent="80% 15%" tts:displayAlign="before"/>
              </layout></head>
              <body region="region.centerCenter"><div>
                <p begin="00:00:01.000" end="00:00:02.000" region="{id}">Hello</p>
              </div></body>
            </tt>
            """;
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, xml.SplitToLines(), "test.ttml");
        var cue = Assert.Single(subtitle.Paragraphs);
        Assert.Equal(tag + "Hello", cue.Text);
        cue.Text += "!";

        string SavedRegion()
        {
            var doc = XDocument.Parse(format.ToText(subtitle, "test"));
            return Assert.Single(doc.Descendants(doc.Root!.Name.Namespace + "p")).Attribute("region")!.Value;
        }

        Assert.Equal(id, SavedRegion());
        cue.Text = @"{\an9}Hello!";
        Assert.Equal("region.topRight", SavedRegion());
        cue.Region = "missing";
        cue.Text = "Hello!";
        Assert.Equal("region.centerCenter", SavedRegion());
    }

    [Fact]
    public void Italic_Trailing_Space_Preserved()
    {
        var sut = new TimedTextImsc11();

        var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                  "<tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:tts=\"http://www.w3.org/ns/ttml#styling\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" ttp:profile=\"http://www.w3.org/ns/ttml/profile/imsc1/text\" ttp:timeBase=\"media\" xml:lang=\"en\">" +
                  "<head><styling>" +
                  "<style xml:id=\"italic\" tts:fontStyle=\"italic\"/>" +
                  "</styling></head>" +
                  "<body><div>" +
                  "<p begin=\"00:00:01.000\" end=\"00:00:03.000\"><span style=\"italic\">word </span><span>next</span></p>" +
                  "</div></body></tt>";

        var subtitle = new Subtitle();
        sut.LoadSubtitle(subtitle, xml.SplitToLines(), "test.xml");

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("<i>word </i>next", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void Italic_Leading_Space_Preserved()
    {
        var sut = new TimedTextImsc11();

        var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                  "<tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:tts=\"http://www.w3.org/ns/ttml#styling\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" ttp:profile=\"http://www.w3.org/ns/ttml/profile/imsc1/text\" ttp:timeBase=\"media\" xml:lang=\"en\">" +
                  "<head><styling>" +
                  "<style xml:id=\"italic\" tts:fontStyle=\"italic\"/>" +
                  "</styling></head>" +
                  "<body><div>" +
                  "<p begin=\"00:00:01.000\" end=\"00:00:03.000\"><span>word</span><span style=\"italic\"> next</span></p>" +
                  "</div></body></tt>";

        var subtitle = new Subtitle();
        sut.LoadSubtitle(subtitle, xml.SplitToLines(), "test.xml");

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("word<i> next</i>", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void ToText_Uses_Properties_From_Header()
    {
        var oldFrameRate = Configuration.Settings.General.CurrentFrameRate;
        var oldTimeCodeFormat = Configuration.Settings.SubtitleSettings.TimedTextImsc11TimeCodeFormat;

        try
        {
            Configuration.Settings.General.CurrentFrameRate = 25;
            Configuration.Settings.SubtitleSettings.TimedTextImsc11TimeCodeFormat = "hh:mm:ss.ms";

            var sut = new TimedTextImsc11();
            var subtitle = new Subtitle
            {
                Header = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                         "<tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:ttm=\"http://www.w3.org/ns/ttml#metadata\" xmlns:tts=\"http://www.w3.org/ns/ttml#styling\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" " +
                         "xml:lang=\"de-DE\" ttp:profile=\"http://www.w3.org/ns/ttml/profile/imsc1/text\" ttp:timeBase=\"smpte\" ttp:frameRate=\"30\" ttp:frameRateMultiplier=\"1000 1001\" ttp:dropMode=\"dropNTSC\">" +
                         "<head>" +
                         "<metadata><ttm:title>Original title</ttm:title></metadata>" +
                         "<styling><style xml:id=\"style.center\" tts:color=\"#00ff00\"/></styling>" +
                         "<layout><region xml:id=\"region.bottomCenter\" tts:origin=\"10% 70%\" tts:extent=\"80% 20%\" tts:displayAlign=\"after\" tts:textAlign=\"center\"/></layout>" +
                         "</head>" +
                         "<body style=\"style.center\" region=\"region.bottomCenter\"><div /></body>" +
                         "</tt>",
            };
            subtitle.Paragraphs.Add(new Paragraph("Default region", 1000, 2000));
            subtitle.Paragraphs.Add(new Paragraph("{\\an8}Top region", 3000, 4000));

            var xml = sut.ToText(subtitle, "Fallback title");

            Assert.Contains("xml:lang=\"de-DE\"", xml);
            Assert.Contains("ttp:timeBase=\"smpte\"", xml);
            Assert.Contains("ttp:frameRate=\"30\"", xml);
            Assert.Contains("ttp:frameRateMultiplier=\"1000 1001\"", xml);
            Assert.Contains("ttp:dropMode=\"dropNTSC\"", xml);
            Assert.Contains("<ttm:title>Original title</ttm:title>", xml);
            Assert.Contains("xml:id=\"style.center\" tts:color=\"#00ff00\"", xml);
            Assert.Contains("xml:id=\"region.bottomCenter\" tts:origin=\"10% 70%\"", xml);
            Assert.DoesNotContain("xml:id=\"style.center\" tts:color=\"#ffffff\"", xml);
            Assert.DoesNotContain("xml:id=\"region.bottomCenter\" tts:origin=\"10% 50%\"", xml);
            Assert.Contains("<body style=\"style.center\" region=\"region.bottomCenter\">", xml);
            Assert.Contains("<p begin=\"00:00:01.000\" end=\"00:00:02.000\" region=\"region.bottomCenter\">", xml);
            Assert.Contains("<p begin=\"00:00:03.000\" end=\"00:00:04.000\" region=\"region.topCenter\">", xml);
        }
        finally
        {
            Configuration.Settings.General.CurrentFrameRate = oldFrameRate;
            Configuration.Settings.SubtitleSettings.TimedTextImsc11TimeCodeFormat = oldTimeCodeFormat;
        }
    }

    [Theory]
    [InlineData("test.xml")]
    [InlineData("test.ttml")]
    [InlineData("test.dfxp")]
    public void IsMine_Accepts_All_Imsc_Extensions_And_Keeps_Consecutive_Line_Breaks(string fileName)
    {
        var oldExtension = Configuration.Settings.SubtitleSettings.TimedTextImsc11FileExtension;
        try
        {
            Configuration.Settings.SubtitleSettings.TimedTextImsc11FileExtension = ".xml";
            var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                      "<tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" xml:lang=\"en\" ttp:profile=\"http://www.w3.org/ns/ttml/profile/imsc1/text\" ttp:timeBase=\"media\">" +
                      "<body><div>" +
                      "<p begin=\"00:00:01.000\" end=\"00:00:03.000\">A<br/><br/><br/>B</p>" +
                      "</div></body></tt>";
            var lines = xml.SplitToLines();

            Assert.True(new TimedTextImsc11().IsMine(lines, fileName));

            var subtitle = new Subtitle();
            var format = subtitle.ReloadLoadSubtitle(lines, fileName, null);
            Assert.IsType<TimedTextImsc11>(format);
            Assert.Equal("A" + Environment.NewLine + Environment.NewLine + Environment.NewLine + "B", subtitle.Paragraphs[0].Text);
        }
        finally
        {
            Configuration.Settings.SubtitleSettings.TimedTextImsc11FileExtension = oldExtension;
        }
    }

    private static string TrailingBreaksXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
        "<tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" xml:lang=\"en\" ttp:profile=\"http://www.w3.org/ns/ttml/profile/imsc1/text\" ttp:timeBase=\"media\">" +
        "<body><div>" +
        "<p begin=\"00:00:01.000\" end=\"00:00:03.000\">A<br/><br/><br/>B</p>" +
        "<p begin=\"00:00:04.000\" end=\"00:00:06.000\">C<br/><br/><br/></p>" +
        "</div></body></tt>";

    [Fact]
    public void Trailing_Forced_Line_Breaks_Are_Preserved()
    {
        // #15289: the reader ran TrimEnd() over ReadParagraph(), so every trailing <br/> was
        // dropped - three of them is a layout-significant blank line in TTML.
        var sut = new TimedTextImsc11();
        var subtitle = new Subtitle();

        sut.LoadSubtitle(subtitle, TrailingBreaksXml().SplitToLines(), "test.xml");

        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal("A" + Environment.NewLine + Environment.NewLine + Environment.NewLine + "B",
            subtitle.Paragraphs[0].Text);
        Assert.Equal("C" + Environment.NewLine + Environment.NewLine + Environment.NewLine,
            subtitle.Paragraphs[1].Text);
    }

    [Fact]
    public void Trailing_Source_Whitespace_Is_Still_Trimmed()
    {
        // The TrimEnd() also kept source formatting out of the text: an inline trailing space and
        // an indented paragraph must both come back without trailing whitespace.
        var sut = new TimedTextImsc11();
        var compact = TrailingBreaksXml().Replace("C<br/><br/><br/>", "C  ");
        var indented = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                      "<tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" xml:lang=\"en\" ttp:profile=\"http://www.w3.org/ns/ttml/profile/imsc1/text\" ttp:timeBase=\"media\">" +
                      "<body><div>\n" +
                      "  <p begin=\"00:00:01.000\" end=\"00:00:03.000\">Hello world</p>\n" +
                      "</div></body></tt>";

        var compactSubtitle = new Subtitle();
        sut.LoadSubtitle(compactSubtitle, compact.SplitToLines(), "test.xml");
        var indentedSubtitle = new Subtitle();
        sut.LoadSubtitle(indentedSubtitle, indented.SplitToLines(), "test.xml");

        Assert.Equal("C", compactSubtitle.Paragraphs[1].Text);
        Assert.Equal("Hello world", indentedSubtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void LoadSaveLoad_Keeps_Trailing_Forced_Line_Breaks()
    {
        var sut = new TimedTextImsc11();
        var subtitle = new Subtitle();
        sut.LoadSubtitle(subtitle, TrailingBreaksXml().SplitToLines(), "test.xml");

        var saved = sut.ToText(subtitle, "title");
        var reloaded = new Subtitle();
        new TimedTextImsc11().LoadSubtitle(reloaded, saved.SplitToLines(), "test.xml");

        Assert.Equal(subtitle.Paragraphs.Count, reloaded.Paragraphs.Count);
        Assert.Equal("A" + Environment.NewLine + Environment.NewLine + Environment.NewLine + "B",
            reloaded.Paragraphs[0].Text);
        Assert.Equal("C" + Environment.NewLine + Environment.NewLine + Environment.NewLine,
            reloaded.Paragraphs[1].Text);
    }

    [Fact]
    public void ToText_Declares_Imsc11_Profile()
    {
        // tts:shear is IMSC 1.1 only, so declaring the IMSC 1.0.1 profile failed validation (#17548)
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("<i>Hello</i>", 1000, 3000));
        var xml = new TimedTextImsc11().ToText(subtitle, "test");

        var doc = new System.Xml.XmlDocument { XmlResolver = null };
        doc.LoadXml(xml);
        const string profile = "http://www.w3.org/ns/ttml/profile/imsc1.1/text";
        Assert.Equal(profile, doc.DocumentElement!.GetAttribute("profile", "http://www.w3.org/ns/ttml#parameter"));
        Assert.Equal(profile, doc.DocumentElement.GetAttribute("contentProfiles", "http://www.w3.org/ns/ttml#parameter"));

        var reloaded = new Subtitle();
        new TimedTextImsc11().LoadSubtitle(reloaded, xml.SplitToLines(), "test.ttml");
        Assert.Single(reloaded.Paragraphs);
        Assert.Equal("<i>Hello</i>", reloaded.Paragraphs[0].Text);
    }
}
