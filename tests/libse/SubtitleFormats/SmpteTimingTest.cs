using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

[Collection("NonParallelTests")]
public class SmpteTimingTest : IDisposable
{
    private readonly double _rate = Configuration.Settings.General.CurrentFrameRate;
    private readonly bool _smpte = Configuration.Settings.General.CurrentVideoIsSmpte;
    private readonly Subtitle _rows = new();

    public SmpteTimingTest()
    {
        Configuration.Settings.General.CurrentFrameRate = 29.97;
        Configuration.Settings.General.CurrentVideoIsSmpte = true;
        _rows.Paragraphs.Add(new Paragraph("Test", 3600000, 3602000));
    }

    public void Dispose()
    {
        Configuration.Settings.General.CurrentFrameRate = _rate;
        Configuration.Settings.General.CurrentVideoIsSmpte = _smpte;
    }

    [Theory]
    [InlineData(typeof(SubRip), "01:00:03,600 --> 01:00:05,602")]
    [InlineData(typeof(AdvancedSubStationAlpha), "1:00:03.60,1:00:05.60")]
    [InlineData(typeof(SubStationAlpha), "1:00:03.60,1:00:05.60")]
    [InlineData(typeof(YouTubeTimedText), "t=\"3603600\" d=\"2002\"")]
    [InlineData(typeof(TimedTextImsc11), "begin=\"01:00:03.600\" end=\"01:00:05.602\"")]
    [InlineData(typeof(NetflixTimedText), "begin=\"01:00:03.600\" end=\"01:00:05.602\"")]
    [InlineData(typeof(Csv), "3603600")]
    public void EditorSaveUsesMediaTimesAndRawSerializationDoesNotStretchAgain(Type type, string expected)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        var output = SmpteTiming.ForSave(_rows, format);
        Assert.Contains(expected, output.ToText(format));
        Assert.Equal(3600000, _rows.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(3602000, _rows.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(_rows.Paragraphs[0].Id, output.Paragraphs[0].Id);
    }

    [Fact]
    public void TextExportRespectsTheSelectedClock()
    {
        var rows = _rows.Paragraphs;
        Assert.Same(rows, SmpteTiming.ForTextExport(rows, "hh:mm:ss:ff"));
        Assert.Same(rows, SmpteTiming.ForTextExport(rows, "ff"));
        Assert.Equal(3603600, SmpteTiming.ForTextExport(rows, "hh:mm:ss.zzz")[0].StartTime.TotalMilliseconds);
        Assert.Equal(3600000, rows[0].StartTime.TotalMilliseconds);
    }

    [Fact]
    public void RawWritersLeaveBatchInputAndAlreadyStretchedVideoAlone()
    {
        var srt = new SubRip();
        var vtt = new WebVTT();
        Assert.Contains("01:00:00,000", _rows.ToText(srt));
        Assert.Contains("01:00:00.000", _rows.ToText(vtt));
        var video = SmpteTiming.CopyForVideo(_rows);
        Assert.Contains("01:00:03,600", video.ToText(srt));
        Assert.Contains("01:00:03.600", video.ToText(vtt));
    }

    [Fact]
    public void PreservesNativeTimeCodesAndFrameNumbers()
    {
        foreach (var format in new SubtitleFormat[] { new ItunesTimedText(), new MicroDvd(), new FinalCutProXXml(),
                     new Ebu(), new ScenaristClosedCaptions(), new AdobeEncore(), new Csv2() })
        {
            Assert.Same(_rows, SmpteTiming.ForSave(_rows, format));
        }
    }

    [Fact]
    public void TtmlUsesTheDeclaredTimeBaseAndDoesNotScaleFrameOffsetsTwice()
    {
        var settings = Configuration.Settings.SubtitleSettings;
        var old = settings.TimedText10TimeCodeFormat;
        var oldSource = settings.TimedText10TimeCodeFormatSource;
        try
        {
            var format = new TimedText10();
            settings.TimedText10TimeCodeFormat = "hh:mm:ss.ms";
            _rows.Header = "<tt xmlns:tp='http://www.w3.org/ns/ttml#parameter' tp:timeBase='smpte'/>";
            Assert.Same(_rows, SmpteTiming.ForSave(_rows, format));
            Assert.NotSame(_rows, SmpteTiming.ForSave(_rows, new SubRip()));
            _rows.Header = null;
            Assert.Contains("01:00:03.600", SmpteTiming.ForSave(_rows, format).ToText(format));
            settings.TimedText10TimeCodeFormat = "frames";
            var text = SmpteTiming.ForSave(_rows, format).ToText(format);
            Assert.Contains("108000f", text);
            foreach (var activeWhenRead in new[] { false, true })
            {
                // A recent file is read before restoring SMPTE, Source View while it is active.
                Configuration.Settings.General.CurrentVideoIsSmpte = activeWhenRead;
                var loaded = new Subtitle();
                format.LoadSubtitle(loaded, text.SplitToLines(), "sample.ttml");
                Assert.Equal(3603600, Assert.Single(loaded.Paragraphs).StartTime.TotalMilliseconds);
                Configuration.Settings.General.CurrentVideoIsSmpte = true;
                Assert.True(SmpteTiming.NeedsMediaTime(format, loaded.Header));
                Assert.Contains("108000f", loaded.ToText(format));
            }
        }
        finally
        {
            settings.TimedText10TimeCodeFormat = old;
            settings.TimedText10TimeCodeFormatSource = oldSource;
        }
    }
}
