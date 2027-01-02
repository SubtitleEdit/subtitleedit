using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

[Collection("NonParallelTests")]
public class DropFrameTimeCodeTests
{
    [Theory]
    [InlineData(29.97, 60027, "00:00:59;29")]
    [InlineData(29.97, 60060, "00:01:00;02")]
    [InlineData(59.94, 60043, "00:00:59;59")]
    [InlineData(59.94, 60060, "00:01:00;04")]
    [InlineData(30000.0 / 1001, 599999, "00:10:00;00")]
    [InlineData(60000.0 / 1001, 35999964, "10:00:00;00")]
    [InlineData(29.97, 3596400, "01:00:00;00", true)]
    public void FormatsRoundTripFrameBoundaries(double rate, int ms, string label, bool smpte = false)
    {
        var general = Configuration.Settings.General;
        var oldRate = general.CurrentFrameRate;
        var oldSmpte = general.CurrentVideoIsSmpte;
        try
        {
            general.CurrentFrameRate = rate;
            general.CurrentVideoIsSmpte = smpte;
            Assert.Equal(label, new TimeCode(ms).ToHHMMSSFFDropFrame());
            Assert.Equal(ms, TimeCode.ParseHHMMSSFFToMilliseconds(label, rate));
            Assert.Equal("-" + label, new TimeCode(-ms).ToHHMMSSFFDropFrame());
            Assert.Equal(-ms, TimeCode.ParseHHMMSSFFToMilliseconds("-" + label, rate));
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("Hi", ms, ms + 1001));
            var formats = new List<SubtitleFormat> { new AvidCaptionDropFrame(), new CheetahCaptionAsc(), Utilities.GetSubtitleFormatByFriendlyName("MediaTransData") };
            if (rate < 30)
            {
                formats.Add(new IssXml());
            }

            foreach (var format in formats)
            {
                format.KeepDeclaredFrameRateLocal = true;
                var text = format.ToText(subtitle, "test");
                Assert.Contains(format is AvidCaptionDropFrame ? label : label.Replace(';', ':'), text);
                var loaded = new Subtitle();
                format.LoadSubtitle(loaded, text.SplitToLines(), "test" + format.Extension);
                Assert.Equal(ms, Assert.Single(loaded.Paragraphs).StartTime.TotalMilliseconds);
            }
        }
        finally
        {
            general.CurrentFrameRate = oldRate;
            general.CurrentVideoIsSmpte = oldSmpte;
        }
    }

    [Theory]
    [InlineData("00:01:00;00", 30)]
    [InlineData("00:01:00;03", 60)]
    public void LegacySkippedLabelsAdvanceToFirstValidFrame(string text, int nominal)
    {
        Assert.Equal(60060, DropFrameTimeCode.ToMilliseconds(text, nominal, mediaTime: true));
    }

    [Theory]
    [InlineData("00:01:00;30", 29.97)]
    [InlineData("00:00:60;00", 59.94)]
    [InlineData("00:60:00;00", 29.97)]
    public void Parse_InvalidFieldsDoNotRollOver(string text, double rate)
    {
        Assert.Equal(0, TimeCode.ParseHHMMSSFFToMilliseconds(text, rate));
    }
}
