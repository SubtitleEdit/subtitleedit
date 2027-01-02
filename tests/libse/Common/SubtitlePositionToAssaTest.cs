using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.Common;

public class SubtitlePositionToAssaTest
{
    private const string TtmlHeader = @"<?xml version=""1.0"" encoding=""utf-8""?>
<tt xmlns=""http://www.w3.org/ns/ttml"" xmlns:tts=""http://www.w3.org/ns/ttml#styling"">
  <head>
    <layout>
      <region xml:id=""bottom"" tts:origin=""10% 80%"" tts:extent=""80% 15%"" tts:displayAlign=""after"" tts:textAlign=""center"" />
      <region xml:id=""top"" tts:origin=""10% 10%"" tts:extent=""80% 15%"" tts:displayAlign=""before"" tts:textAlign=""start"" />
    </layout>
  </head>
  <body><div /></body>
</tt>";

    private static Subtitle SubtitleWith(Paragraph paragraph)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(paragraph);
        return subtitle;
    }

    private static Paragraph ParagraphWithRegion(string text, string region)
    {
        return new Paragraph(text, 1000, 3000) { Region = region };
    }

    [Fact]
    public void TtmlBottomRegionKeepsTheLineJustAboveTheRegionBottom()
    {
        var subtitle = SubtitleWith(ParagraphWithRegion("Hi there!", "bottom"));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, TtmlHeader));

        var p = subtitle.Paragraphs[0];
        Assert.Equal(@"{\an2}Hi there!", p.Text);
        Assert.Equal("14", p.Margin.Vertical); // 100% - (80% + 15%) of 288
        Assert.Equal("38", p.Margin.Left); // 10% of 384
        Assert.Equal("38", p.Margin.Right);
    }

    [Fact]
    public void TtmlTopLeftRegionIsMeasuredFromTheTop()
    {
        var subtitle = SubtitleWith(ParagraphWithRegion("Hi there!", "top"));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, TtmlHeader));

        var p = subtitle.Paragraphs[0];
        Assert.Equal(@"{\an7}Hi there!", p.Text); // before + start
        Assert.Equal("29", p.Margin.Vertical); // 10% of 288
    }

    [Fact]
    public void TtmlRegionInPixelsUsesTheRootExtent()
    {
        const string header = @"<tt xmlns=""http://www.w3.org/ns/ttml"" xmlns:tts=""http://www.w3.org/ns/ttml#styling"" tts:extent=""1920px 1080px"">
  <head><layout><region xml:id=""r1"" tts:origin=""192px 108px"" tts:extent=""1536px 216px"" tts:displayAlign=""before"" /></layout></head>
</tt>";
        var subtitle = SubtitleWith(ParagraphWithRegion("Hi there!", "r1"));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, header));

        var p = subtitle.Paragraphs[0];
        Assert.Equal(@"{\an8}Hi there!", p.Text);
        Assert.Equal("29", p.Margin.Vertical); // 108 of 1080 = 10% of 288
    }

    [Fact]
    public void TtmlRegionStyleReferenceIsResolved()
    {
        const string header = @"<tt xmlns=""http://www.w3.org/ns/ttml"" xmlns:tts=""http://www.w3.org/ns/ttml#styling"">
  <head>
    <styling><style xml:id=""s1"" tts:origin=""10% 5%"" tts:extent=""80% 20%"" tts:displayAlign=""before"" tts:textAlign=""end"" /></styling>
    <layout><region xml:id=""r1"" style=""s1"" /></layout>
  </head>
</tt>";
        var subtitle = SubtitleWith(ParagraphWithRegion("Hi there!", "r1"));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, header));

        var p = subtitle.Paragraphs[0];
        Assert.Equal(@"{\an9}Hi there!", p.Text);
        Assert.Equal("14", p.Margin.Vertical); // 5% of 288
    }

    [Fact]
    public void AnAlignmentTagInTheTextWins()
    {
        // TimedTextImsc11 already puts a tag in front when reading - it must not get a second one.
        var subtitle = SubtitleWith(ParagraphWithRegion(@"{\an8}Hi there!", "bottom"));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, TtmlHeader));

        var p = subtitle.Paragraphs[0];
        Assert.Equal(@"{\an8}Hi there!", p.Text);
        Assert.Equal("230", p.Margin.Vertical); // top of the region, 80% of 288
    }

    [Theory]
    [InlineData("bottom", @"{\an8}Hello", @"{\an8}Hello", "29")]
    [InlineData("bottom", @"{\an8\i1}Hello", @"{\an8\i1}Hello", "29")]
    [InlineData("top", @"{\an2}Hello", @"{\an2}Hello", "14")]
    [InlineData("top", "Hello", @"{\an2}Hello", "14")]
    public void ItunesPreviewFollowsEditedAlignmentBeforeReload(string loadedRegion, string text, string expectedText, string expectedMargin)
    {
        var subtitle = SubtitleWith(ParagraphWithRegion(text, loadedRegion));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, TtmlHeader, typeof(ItunesTimedText), true));

        var p = Assert.Single(subtitle.Paragraphs);
        Assert.Equal(expectedText, p.Text);
        Assert.Equal(expectedMargin, p.Margin.Vertical);
    }

    [Theory]
    [InlineData(typeof(TimedText10), "bottom")]
    [InlineData(typeof(ItunesTimedText), "custom")]
    public void PreviewPreservesOtherTtmlRegions(Type formatType, string region)
    {
        var header = TtmlHeader.Replace("bottom", region);
        var subtitle = SubtitleWith(ParagraphWithRegion(@"{\an8}Hello", region));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, header, formatType, true));
        Assert.Equal("230", Assert.Single(subtitle.Paragraphs).Margin.Vertical);
    }

    [Fact]
    public void UnknownRegionIsLeftAlone()
    {
        var subtitle = SubtitleWith(ParagraphWithRegion("Hi there!", "no-such-region"));

        Assert.False(SubtitlePositionToAssa.ApplyPositions(subtitle, TtmlHeader));

        var p = subtitle.Paragraphs[0];
        Assert.Equal("Hi there!", p.Text);
        Assert.Null(p.Margin.Vertical);
    }

    // The header of the file a subtitle was read from stays on it when the format is switched in
    // the toolbar, so a subtitle now shown as SubRip asks for the positioning to be left off - see
    // SubtitleFormat.HasPositionSupport.
    [Fact]
    public void TtmlRegionIsIgnoredWhenPositionsAreOff()
    {
        var subtitle = SubtitleWith(ParagraphWithRegion("Hi there!", "top"));

        Assert.False(SubtitlePositionToAssa.ApplyPositions(subtitle, TtmlHeader, false));

        var p = subtitle.Paragraphs[0];
        Assert.Equal("Hi there!", p.Text);
        Assert.Null(p.Margin.Vertical);
        Assert.Null(p.Margin.Left);
    }

    [Fact]
    public void PacPercentageBecomesAMargin()
    {
        var subtitle = SubtitleWith(new Paragraph("Hi there!", 1000, 3000) { Margin = new Margin(vertical: "16.6666666666667%") });

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, null));

        Assert.Equal("48", subtitle.Paragraphs[0].Margin.Vertical); // 1/6 of 288
    }

    [Fact]
    public void PacPercentageIsRemovedWhenPositionsAreOff()
    {
        var subtitle = SubtitleWith(new Paragraph("Hi there!", 1000, 3000) { Margin = new Margin(vertical: "50%") });

        Assert.False(SubtitlePositionToAssa.ApplyPositions(subtitle, null, false));

        Assert.Null(subtitle.Paragraphs[0].Margin.Vertical);
    }

    [Fact]
    public void EbuTeletextRowNearTheBottomLeavesTheRowsBelowItFree()
    {
        var subtitle = SubtitleWith(new Paragraph("Hi" + Environment.NewLine + "there!", 1000, 3000) { Margin = new Margin(vertical: "20") });

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, MakeEbuHeader()));

        var p = subtitle.Paragraphs[0];
        Assert.StartsWith(@"{\an2}", p.Text, StringComparison.Ordinal);
        Assert.Equal("13", p.Margin.Vertical); // one row of 23 left below the two lines (rows 20 and 22)
    }

    [Fact]
    public void EbuTeletextRowNearTheTopIsMeasuredFromTheTop()
    {
        var subtitle = SubtitleWith(new Paragraph("Hi there!", 1000, 3000) { Margin = new Margin(vertical: "3") });

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, MakeEbuHeader()));

        var p = subtitle.Paragraphs[0];
        Assert.StartsWith(@"{\an8}", p.Text, StringComparison.Ordinal);
        Assert.Equal("25", p.Margin.Vertical); // 2 of 23 rows
    }

    [Fact]
    public void EbuTeletextRowIsNotLeftBehindAsAPixelMargin()
    {
        // A row number means nothing to libass - it used to move every line by a near random amount.
        var subtitle = SubtitleWith(new Paragraph("Hi there!", 1000, 3000) { Margin = new Margin(vertical: "20") });

        Assert.False(SubtitlePositionToAssa.ApplyPositions(subtitle, MakeEbuHeader(), false));

        Assert.Null(subtitle.Paragraphs[0].Margin.Vertical);
    }

    [Fact]
    public void DvbTeletextRowNearTheBottomLeavesTheRowsBelowItFree()
    {
        var subtitle = SubtitleWith(new Paragraph("Hi" + Environment.NewLine + "there!", 1000, 3000) { Margin = new Margin(vertical: "20") });

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, DvbTeletext.CreateHeader(888, "eng")));

        var p = subtitle.Paragraphs[0];
        Assert.StartsWith(@"{\an2}", p.Text, StringComparison.Ordinal);
        Assert.Equal("13", p.Margin.Vertical); // one row of 23 left below the two lines (rows 20 and 22)
    }

    [Fact]
    public void EbuOpenSubtitlingWithTwoRowHeaderPreviewsAtTheBottomLikeTheWriter()
    {
        // Open subtitling STL files from other tools commonly carry "02" as the maximum number of
        // displayable rows - the rows a subtitle may occupy, not a page height. The writer lays
        // such a file out on a 15 row page; the preview used a 2 row page and centered every line.
        var header = new Ebu.EbuGeneralSubtitleInformation { DisplayStandardCode = "0", MaximumNumberOfDisplayableRows = "02" }.ToString();
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hi there!", 1000, 3000));
        subtitle.Paragraphs.Add(new Paragraph("Line one" + Environment.NewLine + "Line two", 4000, 6000));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, header));

        foreach (var p in subtitle.Paragraphs)
        {
            Assert.StartsWith(@"{\an2}", p.Text, StringComparison.Ordinal);
            Assert.Equal("38", p.Margin.Vertical); // rows 13 (and 11+13) of 15, two rows left below - as Ebu.Save writes it
        }
    }

    [Fact]
    public void DvbTeletextWithoutARowLandsOnTheWritersDefaultRow()
    {
        // ManzanitaTeletextWriter puts a single line on row 22 (a double height row covers 22
        // and 23) - the preview should show it there, not wherever the EBU margins point.
        var subtitle = SubtitleWith(new Paragraph("Hi there!", 1000, 3000));

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, DvbTeletext.CreateHeader(888, "eng")));

        var p = subtitle.Paragraphs[0];
        Assert.StartsWith(@"{\an2}", p.Text, StringComparison.Ordinal);
        Assert.Equal("13", p.Margin.Vertical); // row 22 of 23, one row left below
    }

    [Fact]
    public void DvbTeletextRowIsNotLeftBehindAsAPixelMargin()
    {
        var subtitle = SubtitleWith(new Paragraph("Hi there!", 1000, 3000) { Margin = new Margin(vertical: "20") });

        Assert.False(SubtitlePositionToAssa.ApplyPositions(subtitle, DvbTeletext.CreateHeader(888, "eng"), false));

        Assert.Null(subtitle.Paragraphs[0].Margin.Vertical);
    }

    [Fact]
    public void AssaMarginsAreLeftAlone()
    {
        var subtitle = SubtitleWith(new Paragraph("Hi there!", 1000, 3000) { Margin = new Margin(vertical: "60") });

        Assert.False(SubtitlePositionToAssa.ApplyPositions(subtitle, AdvancedSubStationAlphaHeader));

        Assert.Equal("60", subtitle.Paragraphs[0].Margin.Vertical);
    }

    [Fact]
    public void TimedTextFileIsPositionedFromItsRegions()
    {
        var lines = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<tt xmlns=""http://www.w3.org/ns/ttml"" xmlns:tts=""http://www.w3.org/ns/ttml#styling"" xml:lang=""en"">
 <head>
  <layout>
   <region xml:id=""speaker"" tts:origin=""10% 10%"" tts:extent=""80% 20%"" tts:displayAlign=""before"" tts:textAlign=""center""/>
   <region xml:id=""subtitle"" tts:origin=""10% 70%"" tts:extent=""80% 25%"" tts:displayAlign=""after"" tts:textAlign=""center""/>
  </layout>
 </head>
 <body><div>
   <p begin=""00:00:01.000"" end=""00:00:03.000"" region=""subtitle"">Down here at the bottom.</p>
   <p begin=""00:00:04.000"" end=""00:00:06.000"" region=""speaker"">Up here, out of the way.</p>
 </div></body>
</tt>".SplitToLines();

        var subtitle = new Subtitle();
        new TimedText10().LoadSubtitle(subtitle, lines, null);

        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, subtitle.Header));

        Assert.Equal(@"{\an2}Down here at the bottom.", subtitle.Paragraphs[0].Text);
        Assert.Equal("14", subtitle.Paragraphs[0].Margin.Vertical); // 5% left below the region
        Assert.Equal(@"{\an8}Up here, out of the way.", subtitle.Paragraphs[1].Text);
        Assert.Equal("29", subtitle.Paragraphs[1].Margin.Vertical); // region starts 10% down
    }

    [Fact]
    public void Imsc11FileIsPositionedFromItsRegions()
    {
        var lines = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<tt xmlns=""http://www.w3.org/ns/ttml"" xmlns:tts=""http://www.w3.org/ns/ttml#styling"" xml:lang=""en"">
 <head>
  <layout>
   <region xml:id=""r1"" tts:origin=""10% 60%"" tts:extent=""80% 30%"" tts:displayAlign=""after"" tts:textAlign=""center""/>
  </layout>
 </head>
 <body><div>
   <p begin=""00:00:01.000"" end=""00:00:03.000"" region=""r1"">Hi there!</p>
 </div></body>
</tt>".SplitToLines();

        var subtitle = new Subtitle();
        new TimedTextImsc11().LoadSubtitle(subtitle, lines, null);

        Assert.Equal("r1", subtitle.Paragraphs[0].Region);
        Assert.True(SubtitlePositionToAssa.ApplyPositions(subtitle, subtitle.Header));

        // The region bottom is at 90%, where the reader-snapped-to-thirds alignment tag alone
        // would have left the line at the preview margin.
        Assert.Equal("29", subtitle.Paragraphs[0].Margin.Vertical);
    }

    private const string AdvancedSubStationAlphaHeader = @"[Script Info]
ScriptType: v4.00+

[V4+ Styles]
Format: Name, Fontname
Style: Default,Arial

[Events]";

    private static string MakeEbuHeader()
    {
        // Code page number + disk format code, padded to the 1024 byte GSI block Ebu.LoadSubtitle keeps.
        return ("850" + "STL25.01").PadRight(1024, ' ');
    }
}
