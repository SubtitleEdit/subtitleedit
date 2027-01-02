using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

[Collection("NonParallelTests")]
public class SubtitleFormatFunctionsTest
{
    [Fact]
    public void MillisecondsToFrames1()
    {
        var frames = SubtitleFormat.MillisecondsToFrames(500, 25);
        Assert.Equal(13, frames);
    }

    [Fact]
    public void MillisecondsToFrames2()
    {
        var frames = SubtitleFormat.MillisecondsToFrames(499, 25);
        Assert.Equal(12, frames);
    }

    [Fact]
    public void FramesToMilliseconds1()
    {
        Configuration.Settings.General.CurrentFrameRate = 25.0;
        var ms = SubtitleFormat.FramesToMilliseconds(1);
        Assert.Equal(40, ms);
    }

    [Theory]
    [InlineData(23.976, 86400, 3603600)]
    [InlineData(29.97, 108000, 3603600)]
    [InlineData(59.94, 216000, 3603600)]
    [InlineData(25, 90000, 3600000)]
    public void FramesToMillisecondsWithoutSmpteUsesRealTime(double frameRate, int frames, int expectedMs)
    {
        Configuration.Settings.General.CurrentVideoIsSmpte = false;
        Assert.Equal(expectedMs, SubtitleFormat.FramesToMilliseconds(frames, frameRate));
        Assert.Equal(frames, SubtitleFormat.MillisecondsToFrames(expectedMs, frameRate));
    }

    [Theory]
    [InlineData(23.976, 86400)]
    [InlineData(23.976023976, 86400)]
    [InlineData(29.97, 108000)]
    [InlineData(59.94, 216000)]
    public void SmpteTimingCountsNonDropFrameTimeCode(double frameRate, int framesInOneHour)
    {
        // #15753: in SMPTE timing frame 86400 at 23.976 is time code 01:00:00:00 (the video is
        // stretched by 1.001 to match), so frame numbers convert at the whole-number rate.
        var old = Configuration.Settings.General.CurrentVideoIsSmpte;
        try
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = true;
            Assert.Equal(3600000, SubtitleFormat.FramesToMilliseconds(framesInOneHour, frameRate));
            Assert.Equal(framesInOneHour, SubtitleFormat.MillisecondsToFrames(3600000, frameRate));
        }
        finally
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = old;
        }
    }

    [Fact]
    public void SmpteTimingLeavesWholeFrameRatesAlone()
    {
        var old = Configuration.Settings.General.CurrentVideoIsSmpte;
        try
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = true;
            Assert.Equal(3600000, SubtitleFormat.FramesToMilliseconds(90000, 25));
            Assert.Equal(3600000, SubtitleFormat.FramesToMilliseconds(86400, 24));
        }
        finally
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = old;
        }
    }

    [Fact]
    public void SmpteTimingFramePartOfTimeCodeStaysBelowFrameRate()
    {
        var oldSmpte = Configuration.Settings.General.CurrentVideoIsSmpte;
        var oldRate = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = true;
            Configuration.Settings.General.CurrentFrameRate = 23.976;
            Assert.Equal(23, SubtitleFormat.MillisecondsToFramesMaxFrameRate(999));
            Assert.Equal(958, SubtitleFormat.FramesToMillisecondsMax999(23));
        }
        finally
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = oldSmpte;
            Configuration.Settings.General.CurrentFrameRate = oldRate;
        }
    }

    [Theory]
    [InlineData(23.976, 24, "TRUE", 3603600, 86400)]
    [InlineData(25, 25, "FALSE", 3600000, 90000)]
    [InlineData(29.97, 30, "TRUE", 3603600, 108000)]
    [InlineData(30, 30, "FALSE", 3600000, 108000)]
    [InlineData(50, 50, "FALSE", 3600000, 180000)]
    [InlineData(59.94, 60, "TRUE", 3603600, 216000)]
    [InlineData(47.952, 48, "TRUE", 3603600, 172800)]
    [InlineData(119.88, 120, "TRUE", 3603600, 432000)]
    public void FinalCut7_RateAndFrameNumbersAgree(double fps, int timebase, string ntsc, int ms, int frame)
    {
        var general = Configuration.Settings.General;
        var oldRate = general.CurrentFrameRate;
        var oldSmpte = general.CurrentVideoIsSmpte;
        try
        {
            general.CurrentVideoIsSmpte = false;
            general.CurrentFrameRate = fps;
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("Hi", ms, ms + 1001));
            foreach (var format in new SubtitleFormat[] { new FinalCutProXml(), new FinalCutProTestXml(), new FinalCutProTest2Xml() })
            {
                var xml = format.ToText(subtitle, "test");
                Assert.Contains($"<ntsc>{ntsc}</ntsc>", xml);
                Assert.Contains($"<timebase>{timebase}</timebase>", xml);
                Assert.Contains($"<start>{frame}</start>", xml);
                var loaded = new Subtitle();
                format.LoadSubtitle(loaded, xml.SplitToLines(), null);
                Assert.Equal(ms, Assert.Single(loaded.Paragraphs).StartTime.TotalMilliseconds, 0.001);
            }
        }
        finally
        {
            general.CurrentFrameRate = oldRate;
            general.CurrentVideoIsSmpte = oldSmpte;
        }
    }

    [Fact]
    public void FinalCut7_ItemRateDoesNotOverrideSequenceOrSiblingRate()
    {
        const string xml = """
            <xmeml><sequence><rate><timebase>25</timebase></rate><media><video><track>
            <generatoritem><rate><timebase>24</timebase></rate><start>240</start><end>264</end>
            <effect><parameter><parameterid>str</parameterid><value>One</value></parameter></effect></generatoritem>
            <generatoritem><start>500</start><end>525</end>
            <effect><parameter><parameterid>str</parameterid><value>Two</value></parameter></effect></generatoritem>
            </track></video></media></sequence></xmeml>
            """;
        foreach (var format in new SubtitleFormat[] { new FinalCutProXml(), new FinalCutProTestXml(), new FinalCutProTest2Xml() })
        {
            format.KeepDeclaredFrameRateLocal = true;
            var loaded = new Subtitle();
            format.LoadSubtitle(loaded, xml.SplitToLines(), null);
            Assert.Equal(25.0, format.DeclaredFrameRate);
            Assert.Equal(2, loaded.Paragraphs.Count);
            Assert.Equal(10000, loaded.Paragraphs[0].StartTime.TotalMilliseconds);
            Assert.Equal(20000, loaded.Paragraphs[1].StartTime.TotalMilliseconds);
        }
    }

    [Fact]
    public void FinalCut7_LongNtscSequence_UsesExactFrameRate()
    {
        var general = Configuration.Settings.General;
        var oldRate = general.CurrentFrameRate;
        var oldSmpte = general.CurrentVideoIsSmpte;
        try
        {
            general.CurrentVideoIsSmpte = false;
            general.CurrentFrameRate = 23.976;
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("Hi", 25025000, 25026001));
            var xml = new FinalCutProXml().ToText(subtitle, "test");
            Assert.Contains("<start>600000</start>", xml);
            Assert.Contains("<duration>600024</duration>", xml);
        }
        finally
        {
            general.CurrentFrameRate = oldRate;
            general.CurrentVideoIsSmpte = oldSmpte;
        }
    }

    [Fact]
    public void SmpteTimingFinalCutPro7XmlCountsTimeCodeFrames()
    {
        var oldSmpte = Configuration.Settings.General.CurrentVideoIsSmpte;
        var oldRate = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = true;
            Configuration.Settings.General.CurrentFrameRate = 23.976;
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("Hi", 3600000, 3602000));
            var format = new FinalCutProXml();
            var xml = format.ToText(subtitle, "test");
            Assert.Contains("<start>86400</start>", xml);
            Assert.Contains("<end>86448</end>", xml);

            var loaded = new Subtitle();
            format.LoadSubtitle(loaded, xml.SplitToLines(), null);
            Assert.Single(loaded.Paragraphs);
            Assert.Equal(3600000, loaded.Paragraphs[0].StartTime.TotalMilliseconds, 0.5);
            Assert.Equal(3602000, loaded.Paragraphs[0].EndTime.TotalMilliseconds, 0.5);
        }
        finally
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = oldSmpte;
            Configuration.Settings.General.CurrentFrameRate = oldRate;
        }
    }

    public static TheoryData<SubtitleFormat> FinalCutProXFormats => new TheoryData<SubtitleFormat>
    {
        new FinalCutProXml15(),
        new FinalCutProXml114(),
        new FinalCutProXml14(),
        new FinalCutProXml13(),
        new FinalCutProXXml(),
        new FinalCutProXmlGap(),
        new FinalCutProXmlName(),
        new FinalCutProXml14Text(),
        new FinalCutProXmlCaptions(),
    };

    [Theory]
    [MemberData(nameof(FinalCutProXFormats))]
    public void SmpteTimingFinalCutProXWritesMediaTime(SubtitleFormat format)
    {
        // #15753: FCP X stores real media time, so in SMPTE timing time code 01:00:00:00 is written
        // as 3603.6 s (frame 86400 at 1001/24000 s) and read back as 01:00:00:00.
        var oldSmpte = Configuration.Settings.General.CurrentVideoIsSmpte;
        var oldRate = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            Configuration.Settings.General.CurrentFrameRate = 23.976;
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("Hi", 3600000, 3602000));

            Configuration.Settings.General.CurrentVideoIsSmpte = false;
            var plain = format.ToText(subtitle, "test");
            Configuration.Settings.General.CurrentVideoIsSmpte = true;
            var smpte = format.ToText(subtitle, "test");
            Assert.NotEqual(plain, smpte);

            var stretched = new Subtitle();
            stretched.Paragraphs.Add(new Paragraph("Hi", 3603600, 3605602));
            Configuration.Settings.General.CurrentVideoIsSmpte = false;
            Assert.Equal(format.ToText(stretched, "test"), smpte);

            Configuration.Settings.General.CurrentFrameRate = 23.976;
            Configuration.Settings.General.CurrentVideoIsSmpte = true;
            var loaded = new Subtitle();
            format.LoadSubtitle(loaded, smpte.SplitToLines(), null);
            Assert.Single(loaded.Paragraphs);
            Assert.Equal(3600000, loaded.Paragraphs[0].StartTime.TotalMilliseconds, 1);
            Assert.Equal(3602000, loaded.Paragraphs[0].EndTime.TotalMilliseconds, 1);
        }
        finally
        {
            Configuration.Settings.General.CurrentVideoIsSmpte = oldSmpte;
            Configuration.Settings.General.CurrentFrameRate = oldRate;
        }
    }
}
