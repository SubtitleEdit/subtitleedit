using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System.Text;

namespace LibSETests.SubtitleFormats;

public class Cavena890Test
{
    private static Subtitle SaveAndReload(Subtitle subtitle, int languageId)
    {
        var oldLanguageId = Configuration.Settings.SubtitleSettings.CurrentCavena89LanguageId;
        Configuration.Settings.SubtitleSettings.CurrentCavena89LanguageId = languageId;
        var path = Path.GetTempFileName();
        try
        {
            new Cavena890().Save(path, subtitle, batchMode: true);
            var loaded = new Subtitle();
            new Cavena890().LoadSubtitle(loaded, new List<string>(), path);
            return loaded;
        }
        finally
        {
            Configuration.Settings.SubtitleSettings.CurrentCavena89LanguageId = oldLanguageId;
            File.Delete(path);
        }
    }

    // The Chinese text field is UTF-16BE. The writer used to emit only the high byte of
    // each character (and lone italic-marker bytes), so no Chinese text could round-trip.
    [Fact]
    public void ChineseTextRoundTrips()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("早上好", 0, 2000));
        subtitle.Paragraphs.Add(new Paragraph("你好世界" + Environment.NewLine + "第二行", 3000, 5000));

        var loaded = SaveAndReload(subtitle, Cavena890.LanguageIdChineseSimplified);

        Assert.Equal(2, loaded.Paragraphs.Count);
        Assert.Equal("早上好", loaded.Paragraphs[0].Text);
        Assert.Equal("你好世界" + Environment.NewLine + "第二行", loaded.Paragraphs[1].Text);
    }

    [Fact]
    public void ChineseItalicRoundTrips()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("<i>你好世界</i>", 0, 2000));

        var loaded = SaveAndReload(subtitle, Cavena890.LanguageIdChineseSimplified);

        Assert.Single(loaded.Paragraphs);
        Assert.Equal("<i>你好世界</i>", loaded.Paragraphs[0].Text);
    }

    // A Hebrew line is stored with its numbers back to front. The writer reversed them twice
    // and the reader once, so 1948 came back as 8491.
    [Theory]
    [InlineData("בשנת 1948 הוקמה המדינה")]
    [InlineData("היא אמרה בגיל 25.")]
    [InlineData("ניפגש ב-12:30")]
    [InlineData("50% הנחה")]
    [InlineData("<i>המחיר הוא 1,250.75</i>")]
    public void HebrewNumbersRoundTrip(string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 0, 2000));

        var loaded = SaveAndReload(subtitle, Cavena890.LanguageIdHebrew);

        Assert.Single(loaded.Paragraphs);
        Assert.Equal(text, loaded.Paragraphs[0].Text);
    }

    // Left-to-right text is stored back to front in a Hebrew line. The file attached to #4281,
    // which Subtitle Edit did not write, stores NASA as ASAN.
    [Fact]
    public void HebrewNumbersAreStoredBackToFront()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("בשנת 1948 הוקמה המדינה", 0, 2000));
        var oldLanguageId = Configuration.Settings.SubtitleSettings.CurrentCavena89LanguageId;
        Configuration.Settings.SubtitleSettings.CurrentCavena89LanguageId = Cavena890.LanguageIdHebrew;
        using var stream = new MemoryStream();
        try
        {
            new Cavena890().Save(string.Empty, stream, subtitle, batchMode: true);
        }
        finally
        {
            Configuration.Settings.SubtitleSettings.CurrentCavena89LanguageId = oldLanguageId;
        }

        Assert.Contains(" 8491 ", Encoding.ASCII.GetString(stream.ToArray()));
    }
}
