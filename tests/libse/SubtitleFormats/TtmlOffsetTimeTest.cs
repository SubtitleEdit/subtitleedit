using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

// TTML offset times: "h" and "m" metrics, and "t" ticks counted at the file's ttp:tickRate.
[Collection("NonParallelTests")]
public class TtmlOffsetTimeTest : IDisposable
{
    private readonly string _originalFormat = Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormat;
    private readonly string? _originalSource = Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource;

    public TtmlOffsetTimeTest()
    {
        Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormat = "Source";
    }

    public void Dispose()
    {
        Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormat = _originalFormat;
        Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = _originalSource;
    }

    private static string MakeTtml(string rootAttributes, string begin, string end)
    {
        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
               "<tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" " + rootAttributes + " xml:lang=\"en\">\n" +
               "  <head><styling><style xml:id=\"s0\" /></styling></head>\n" +
               "  <body>\n" +
               "    <div>\n" +
               $"      <p begin=\"{begin}\" end=\"{end}\">Hello</p>\n" +
               "    </div>\n" +
               "  </body>\n" +
               "</tt>";
    }

    private static Subtitle Load(SubtitleFormat format, string xml)
    {
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, xml.SplitToLines(), "test.ttml");
        return subtitle;
    }

    [Theory]
    [InlineData("", "1.5h", 5_400_000)]
    [InlineData("", "1,5h", 5_400_000)]
    [InlineData("", "90m", 5_400_000)]
    [InlineData("", "0.5m", 30_000)]
    [InlineData("ttp:tickRate=\"90000\"", "90000t", 1_000)]
    [InlineData("ttp:tickRate=\"1000\"", "1500t", 1_500)]
    [InlineData("ttp:tickRate=\"60\"", "120t", 2_000)]
    [InlineData("xmlns:p=\"http://www.w3.org/ns/ttml#parameter\" p:tickRate=\"90000\"", "90000t", 1_000)] // another prefix
    [InlineData("ttp:tickRate=\"10000000\"", "15000000t", 1_500)] // as before
    [InlineData("", "15000000t", 1_500)] // no tickRate: 10,000,000, which is what SE writes
    [InlineData("ttp:tickRate=\"0\"", "15000000t", 1_500)]
    public void ReadsOffsetTime(string rootAttributes, string begin, double expectedMs)
    {
        var subtitle = Load(new TimedText10(), MakeTtml(rootAttributes, begin, "02:00:00.000"));

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal(expectedMs, subtitle.Paragraphs[0].StartTime.TotalMilliseconds, 3);
    }

    [Theory]
    [InlineData(typeof(TimedTextImsc11))]
    [InlineData(typeof(NetflixImsc11Japanese))]
    [InlineData(typeof(EbuTtD))]
    public void OtherReadersUseTickRate(Type formatType)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;

        var subtitle = Load(format, MakeTtml("ttp:tickRate=\"90000\"", "90000t", "270000t"));

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal(1_000, subtitle.Paragraphs[0].StartTime.TotalMilliseconds, 3);
        Assert.Equal(3_000, subtitle.Paragraphs[0].EndTime.TotalMilliseconds, 3);
    }

    [Fact]
    public void ImageReaderUsesTickRate()
    {
        var xml = MakeTtml("ttp:tickRate=\"90000\"", "90000t", "270000t").Replace(">Hello</p>", "><image src=\"1.png\" /></p>");

        var subtitle = Load(new TimedTextImage(), xml);

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal(1_000, subtitle.Paragraphs[0].StartTime.TotalMilliseconds, 3);
        Assert.Equal(3_000, subtitle.Paragraphs[0].EndTime.TotalMilliseconds, 3);
    }

    [Theory]
    [InlineData("90000", "90000t", "270000t")]
    [InlineData("60", "121t", "181t")]
    [InlineData("10000000", "10000000t", "30000000t")]
    public void SavesTicksAtTheTickRateOfTheHeader(string tickRate, string begin, string end)
    {
        var format = new TimedText10();
        var subtitle = Load(format, MakeTtml($"ttp:tickRate=\"{tickRate}\"", begin, end));

        var saved = format.ToText(subtitle, "test");

        Assert.Contains($"ttp:tickRate=\"{tickRate}\"", saved);
        Assert.Contains($"begin=\"{begin}\"", saved);
        Assert.Contains($"end=\"{end}\"", saved);
    }

    [Fact]
    public void MixedUnitsKeepShortCueAtLowTickRate()
    {
        var format = new TimedText10();
        var subtitle = Load(format, MakeTtml("ttp:tickRate=\"1\"", "0.75s", "1t"));

        var saved = format.ToText(subtitle, "test");
        var cue = Assert.Single(Load(format, saved).Paragraphs);

        Assert.Equal(750, cue.StartTime.TotalMilliseconds);
        Assert.Equal(1000, cue.EndTime.TotalMilliseconds);
    }

    [Fact]
    public void FractionalTicksWorkForBeginAndDuration()
    {
        var xml = MakeTtml("ttp:tickRate=\"10\"", "1.5t", "2.25t").Replace(" end=", " dur=");
        var format = new TimedText10();
        var subtitle = Load(format, xml);
        var cue = Assert.Single(subtitle.Paragraphs);

        Assert.Equal(150, cue.StartTime.TotalMilliseconds);
        Assert.Equal(375, cue.EndTime.TotalMilliseconds);
        var saved = format.ToText(subtitle, "test");
        Assert.Contains("begin=\"1.5t\"", saved);
        Assert.Contains("end=\"3.75t\"", saved);
    }

    [Fact]
    public void NoNamespaceWriterUsesTickRateOfSuppliedHeader()
    {
        var xml = MakeTtml("ttp:tickRate=\"90000\"", "90000t", "270000t").Replace(" xmlns=\"http://www.w3.org/ns/ttml\"", "");
        var format = new TimedTextNoNs();
        var subtitle = Load(format, xml);
        subtitle.Header = xml;

        var saved = format.ToText(subtitle, "test");
        var cue = Assert.Single(Load(format, saved).Paragraphs);
        Assert.Equal(1000, cue.StartTime.TotalMilliseconds);
        Assert.Equal(3000, cue.EndTime.TotalMilliseconds);
    }

    [Fact]
    public void ItunesSavesTicksAtTheTickRateOfTheHeader()
    {
        var oldFormat = Configuration.Settings.SubtitleSettings.TimedTextItunesTimeCodeFormat;
        try
        {
            Configuration.Settings.SubtitleSettings.TimedTextItunesTimeCodeFormat = "Ticks";
            var subtitle = Load(new TimedText10(), MakeTtml("ttp:tickRate=\"90000\"", "90000t", "270000t"));

            var saved = new ItunesTimedText().ToText(subtitle, "test");

            Assert.Contains("ttp:tickRate=\"90000\"", saved);
            Assert.Contains("begin=\"90000t\"", saved);
            Assert.Contains("end=\"270000t\"", saved);
        }
        finally
        {
            Configuration.Settings.SubtitleSettings.TimedTextItunesTimeCodeFormat = oldFormat;
        }
    }
}
