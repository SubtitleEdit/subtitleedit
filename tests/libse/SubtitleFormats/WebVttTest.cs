using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

[Collection("NonParallelTests")]
public class WebVttTest
{
    [Theory]
    [InlineData(true, 29.97, "01:00:03.600 --> 01:00:05.602")]
    [InlineData(true, 23.976, "01:00:03.600 --> 01:00:05.602")]
    [InlineData(true, 59.94, "01:00:03.600 --> 01:00:05.602")]
    [InlineData(false, 29.97, "01:00:00.000 --> 01:00:02.000")]
    [InlineData(true, 30, "01:00:00.000 --> 01:00:02.000")]
    public void ExportSmpteCuesUsesMediaTimeWithoutChangingRows(bool smpte, double fps, string expected)
    {
        var settings = Configuration.Settings.General;
        var oldRate = settings.CurrentFrameRate;
        var oldSmpte = settings.CurrentVideoIsSmpte;
        try
        {
            settings.CurrentFrameRate = fps;
            settings.CurrentVideoIsSmpte = smpte;
            var subtitle = new Subtitle();
            var cue = new Paragraph("Test", 3600000, 3602000);
            subtitle.Paragraphs.Add(cue);

            foreach (var format in new SubtitleFormat[] { new WebVTT(), new WebVTTFileWithLineNumber() })
            {
                var text = SmpteTiming.ForSave(subtitle, format).ToText(format);
                Assert.Contains(expected, text);
                Assert.Equal(text, SmpteTiming.ForSave(subtitle, format).ToText(format));
                Assert.Equal(3600000, cue.StartTime.TotalMilliseconds);
                Assert.Equal(3602000, cue.EndTime.TotalMilliseconds);

                format.BatchMode = true;
                Assert.Contains("01:00:00.000 --> 01:00:02.000", SmpteTiming.ForSave(subtitle, format).ToText(format));
            }
        }
        finally
        {
            settings.CurrentFrameRate = oldRate;
            settings.CurrentVideoIsSmpte = oldSmpte;
        }
    }

    [Fact]
    public void ExportItunesRgbaSpanToWebVtt()
    {
        const string itt = """
            <tt xmlns="http://www.w3.org/ns/ttml" xmlns:tts="http://www.w3.org/ns/ttml#styling" xml:lang="en">
              <body><div><p begin="00:00:01.000" end="00:00:03.000"><span tts:color="rgba(205,205,205,255)">Gray</span> plain</p></div></body>
            </tt>
            """;
        var subtitle = new Subtitle();
        new ItunesTimedText().LoadSubtitle(subtitle, itt.SplitToLines(), "sample.itt");

        Assert.EndsWith("<c.colorCDCDCD>Gray</c> plain", new WebVTT().ToText(subtitle, string.Empty));
    }

    [Theory]
    [InlineData("rgb(255, 0, 0)", "<c.red>")]
    [InlineData("rgba(12, 34, 56, 0.5)", "<c.color0C2238>")]
    [InlineData("rgba(255,0,0,0)", "<c>")]
    [InlineData("rgb(300,0,0)", "<c>")]
    [InlineData("#CDCDCD", "<c.colorCDCDCD>")]
    public void ExportFontColorsKeepsEachSpanSeparate(string color, string openingTag)
    {
        var subtitle = new Subtitle();
        var text = $"<font color=\"{color}\">One</font> <font color=blue>Two</font> plain";
        subtitle.Paragraphs.Add(new Paragraph(text, 1000, 3000));

        Assert.EndsWith($"{openingTag}One</c> <c.blue>Two</c> plain", new WebVTT().ToText(subtitle, string.Empty));
    }

    [Fact]
    public void ExportNestedFontColorsWithOtherAttributes()
    {
        var subtitle = new Subtitle();
        const string text = """<font face="A>B" color="rgba(205,205,205,255)">Gray <font size="12" color='red'>Red</font> gray</font> plain""";
        subtitle.Paragraphs.Add(new Paragraph(text, 1000, 3000));

        Assert.EndsWith("<c.colorCDCDCD>Gray <c.red>Red</c> gray</c> plain", new WebVTT().ToText(subtitle, string.Empty));
    }

    private static Subtitle LoadWebVttSubtitle(string vttContent, bool numbered = false)
    {
        var subtitle = new Subtitle();
        SubtitleFormat format = numbered ? new WebVTTFileWithLineNumber() : new WebVTT();
        var lines = new List<string>(vttContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
        format.LoadSubtitle(subtitle, lines, null);
        return subtitle;
    }

    private static Subtitle LoadWebVttFile(string fileName)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "Files", fileName);
        var content = File.ReadAllText(path, System.Text.Encoding.UTF8);
        return LoadWebVttSubtitle(content);
    }

    private static Subtitle LoadWithTimeCodeMerging(string content, bool numbered = false)
    {
        var settings = Configuration.Settings.SubtitleSettings;
        var original = settings.WebVttMergeCuesWithIdenticalTimeCodes;
        try
        {
            settings.WebVttMergeCuesWithIdenticalTimeCodes = true;
            return LoadWebVttSubtitle(content, numbered);
        }
        finally
        {
            settings.WebVttMergeCuesWithIdenticalTimeCodes = original;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SbvRemovesInlineTimingsOnlyForWebVtt(bool numbered)
    {
        const string text = "Hello <00:02.000>world <00:00:03.250> again <00:60.000>";
        var source = new YouTubeSbv();
        var subtitle = new Subtitle();
        source.LoadSubtitle(subtitle, new List<string> { "0:00:01.000,0:00:05.000", text }, "sample.sbv");
        source.RemoveNativeFormatting(subtitle, new SubRip());
        Assert.Equal(text, Assert.Single(subtitle.Paragraphs).Text);

        SubtitleFormat target = numbered ? new WebVTTFileWithLineNumber() : new WebVTT();
        source.RemoveNativeFormatting(subtitle, target);
        var reopened = LoadWebVttSubtitle(target.ToText(subtitle, ""), numbered);
        Assert.Equal("Hello world again <00:60.000>", Assert.Single(reopened.Paragraphs).Text);
    }

    [Fact]
    public void NumberedWebVttKeepsCueSettingsOutOfStyledDialogue()
    {
        const string input = "WEBVTT FILE\n\nSTYLE\n::cue(.em) { font-style: italic; }\n\n" +
            "1\n00:00:01.000 --> 00:00:05.000 region:r1 align:start\n<c.em>Example</c>";
        var numbered = new WebVTTFileWithLineNumber();
        var output = numbered.ToText(LoadWebVttSubtitle(input, true), "").SplitToLines();
        Assert.Equal("00:00:01.000 --> 00:00:05.000 region:r1 align:start", output[^2]);
        Assert.Equal("<c.em>Example</c>", output[^1]);
    }

    [Fact]
    public void NumberedWebVttKeepsStyleDefinitionsAndNativeTimings()
    {
        var subtitle = LoadWebVttSubtitle("WEBVTT\n\nSTYLE\n::cue(.em) { font-style: italic; }\n\n" +
            "00:00:01.000 --> 00:00:05.000\n<c.em>One<00:02.000> two</c>");
        var numbered = new WebVTTFileWithLineNumber();
        new WebVTT().RemoveNativeFormatting(subtitle, numbered);
        var output = numbered.ToText(subtitle, "");
        Assert.Contains("::cue(.em)", output);
        Assert.Contains("<00:02.000>", output);
        var reopened = LoadWebVttSubtitle(output, true);
        numbered.RemoveNativeFormatting(reopened, new SubRip());
        Assert.Equal("<i>One two</i>", Assert.Single(reopened.Paragraphs).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IdenticalTimeCodesOnlyMergeWhenEnabled(bool numbered)
    {
        var vtt = "WEBVTT FILE\n\n1\n00:00:01.000 --> 00:00:04.000\nHello\n\n2\n00:00:01.000 --> 00:00:04.000\nWorld";
        var subtitle = LoadWebVttSubtitle(vtt, numbered);
        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal("Hello", subtitle.Paragraphs[0].Text);
        Assert.Equal("World", subtitle.Paragraphs[1].Text);

        var merged = LoadWithTimeCodeMerging(vtt, numbered);
        Assert.Equal("Hello" + Environment.NewLine + "World", Assert.Single(merged.Paragraphs).Text);
    }

    [Fact]
    public void LoadSubtitleMergesThreeCuesWithIdenticalTimeCodes()
    {
        var vtt = "WEBVTT\r\n\r\n00:00:01.000 --> 00:00:04.000\r\nLine1\r\n\r\n00:00:01.000 --> 00:00:04.000\r\nLine2\r\n\r\n00:00:01.000 --> 00:00:04.000\r\nLine3";
        var subtitle = LoadWithTimeCodeMerging(vtt);
        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("Line1" + Environment.NewLine + "Line2" + Environment.NewLine + "Line3", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void LoadSubtitleDropsDuplicateCueWithIdenticalTimeCodesAndText()
    {
        // A file made of two concatenated WebVTT segments repeats the same cue (same number, same
        // times, same text) - that is a duplicate, not a second line, so it must not be stacked.
        var vtt = "WEBVTT\r\nX-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000\r\n\r\nSTYLE\r\n::cue(.styledotebebeb) { color:#ebebeb }\r\n\r\n" +
                  "14\r\n00:12:58.333 --> 00:13:00.125 align:middle line:85%,start position:50%,middle\r\n<c.styledotebebeb>Do not translate this.</c>\r\n\r\n" +
                  "WEBVTT\r\nX-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000\r\n\r\nSTYLE\r\n::cue(.styledotebebeb) { color:#ebebeb }\r\n\r\n" +
                  "14\r\n00:12:58.333 --> 00:13:00.125 align:middle line:85%,start position:50%,middle\r\n<c.styledotebebeb>Do not translate this.</c>";
        var subtitle = LoadWithTimeCodeMerging(vtt);
        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("<c.styledotebebeb>Do not translate this.</c>", subtitle.Paragraphs[0].Text);
    }

    [Theory]
    [InlineData("STYLE")]
    [InlineData("STYLE GUIDE")]
    [InlineData("REGION")]
    [InlineData("REGION TWO")]
    public void LoadSubtitleKeepsBlockKeywordsInFirstCue(string firstLine)
    {
        var vtt = string.Join(Environment.NewLine,
            "WEBVTT", "",
            "00:00:01.000 --> 00:00:03.000", firstLine, "Still speaking.", "",
            "00:00:04.000 --> 00:00:06.000", "Next cue.");

        var subtitle = LoadWebVttSubtitle(vtt);

        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal(firstLine + Environment.NewLine + "Still speaking.", subtitle.Paragraphs[0].Text);
        Assert.Equal("Next cue.", subtitle.Paragraphs[1].Text);
        Assert.Equal("WEBVTT", subtitle.Header);
    }

    [Theory]
    [InlineData("STYLE GUIDE")]
    [InlineData("REGION TWO")]
    public void LoadSubtitleSkipsTextIdentifiersWithoutCountingThemAsLineNumbers(string id)
    {
        var lines = new List<string>
        {
            "WEBVTT FILE", "",
            id, "00:00:01.000 --> 00:00:02.000", "First.", "",
            "b", "00:00:03.000 --> 00:00:04.000", "Second.", "",
            "c", "00:00:05.000 --> 00:00:06.000", "Third.", "",
            "d", "00:00:07.000 --> 00:00:08.000", "Fourth.",
        };
        var format = new WebVTT();
        var subtitle = new Subtitle();

        Assert.True(format.IsMine(lines, "test.vtt"));
        format.LoadSubtitle(subtitle, lines, "test.vtt");
        Assert.Equal(new[] { "First.", "Second.", "Third.", "Fourth." }, subtitle.Paragraphs.Select(p => p.Text));
    }

    [Theory]
    [InlineData("WEBVTT")]
    [InlineData("WEBVTT - segment 2")]
    [InlineData("WEBVTT\tsegment 2")]
    public void LoadSubtitleKeepsRepeatedHeadersOutOfTextAndEarlierStyles(string signature)
    {
        var vtt = string.Join(Environment.NewLine,
            "WEBVTT", "", "STYLE", "::cue(.speaker) { color: red; }", "",
            "REGION", "id:top", "",
            "00:00:01.000 --> 00:00:02.000", "<c.speaker>One</c>", "",
            "00:00:02.000 --> 00:00:03.000", "Two", "",
            signature, "Kind: captions", "Language: en", "", "STYLE", "::cue(.speaker) { color: blue; }", "",
            "REGION", "id:bottom", "",
            "00:00:04.000 --> 00:00:06.000", "Next cue.");

        var format = new WebVTT();
        var subtitle = LoadWebVttSubtitle(vtt);
        var reopened = LoadWebVttSubtitle(format.ToText(subtitle, string.Empty));

        foreach (var item in new[] { subtitle, reopened })
        {
            Assert.Contains("REGION" + Environment.NewLine + "id:top", item.Header);
            Assert.DoesNotContain("color: blue", item.Header);
            Assert.Equal("Two", item.Paragraphs[1].Text);
            Assert.Equal("Next cue.", item.Paragraphs[2].Text);
            format.RemoveNativeFormatting(item, new SubRip());
            Assert.Equal("<font color=\"red\">One</font>", item.Paragraphs[0].Text);
        }
    }

    [Fact]
    public void LoadSubtitleKeepsNotesAndRegionsBeforeTheSecondCue()
    {
        var vtt = string.Join(Environment.NewLine,
            "WEBVTT", "", "00:00:01.000 --> 00:00:02.000", "One", "",
            "NOTE", "WEBVTT", "A note", "",
            "WEBVTT", "", "REGION", "id:bottom", "",
            "STYLE", "::cue(.guest) { color: cyan; }", "",
            "00:00:04.000 --> 00:00:06.000 region:bottom", "<c.guest>Two</c>");

        var subtitle = LoadWebVttSubtitle(vtt);

        Assert.Contains("NOTE" + Environment.NewLine + "WEBVTT" + Environment.NewLine + "A note", subtitle.Header);
        Assert.Contains("REGION" + Environment.NewLine + "id:bottom", subtitle.Header);
        Assert.Equal("One", subtitle.Paragraphs[0].Text);
        new WebVTT().RemoveNativeFormatting(subtitle, new SubRip());
        Assert.Equal("<font color=\"cyan\">Two</font>", subtitle.Paragraphs[1].Text);
    }

    [Theory]
    [InlineData("WEBVTT")]
    [InlineData("WEBVTT\nKind: captions\nLanguage: en\n")]
    [InlineData("WEBVTT - part 2\nX-TIMESTAMP-MAP=MPEGTS:0,LOCAL:00:00:00.000\n")]
    [InlineData("WEBVTT\tpart 2\nLanguage: en\n")]
    public void LoadSubtitleSkipsJoinedHeaderWithoutBlankSeparator(string header)
    {
        var subtitle = LoadWebVttSubtitle(
            "WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nOne\n" + header +
            "\n00:00:03.000 --> 00:00:04.000\nTwo");

        Assert.Equal(new[] { "One", "Two" }, subtitle.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void LoadSubtitleKeepsSignatureWithinCueText()
    {
        var subtitle = LoadWebVttSubtitle(
            "WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nWEBVTT\nis a subtitle format.");

        Assert.Equal("WEBVTT" + Environment.NewLine + "is a subtitle format.", subtitle.Paragraphs.Single().Text);
    }

    [Theory]
    [InlineData(true, 21_000)]
    [InlineData(false, 11_000)]
    public void LoadSubtitleHandlesTimestampMapAfterSingleLineBreak(bool useMap, int expectedStart)
    {
        var vtt = string.Join(Environment.NewLine,
            "WEBVTT", "", "00:00:01.000 --> 00:00:02.000", "One",
            "WEBVTT", "X-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000", "",
            "00:00:11.000 --> 00:00:12.000", "Two");

        var settings = Configuration.Settings.SubtitleSettings;
        var original = settings.WebVttUseMultipleXTimestampMap;
        var originalMap = settings.WebVttUseXTimestampMap;
        try
        {
            settings.WebVttUseXTimestampMap = true;
            settings.WebVttUseMultipleXTimestampMap = useMap;
            var subtitle = LoadWebVttSubtitle(vtt);

            Assert.Equal("One", subtitle.Paragraphs[0].Text);
            Assert.Equal("Two", subtitle.Paragraphs[1].Text);
            Assert.Equal(expectedStart, subtitle.Paragraphs[1].StartTime.TotalMilliseconds);
        }
        finally
        {
            settings.WebVttUseMultipleXTimestampMap = original;
            settings.WebVttUseXTimestampMap = originalMap;
        }
    }

    [Fact]
    public void LoadSubtitleSupportsHourlessEndTimestamp()
    {
        // WebVTT allows each timestamp independently to omit the hour part
        var vtt = "WEBVTT\r\n\r\n00:00:05.000 --> 00:10.000\r\nHello there\r\n\r\n00:11.000 --> 00:00:14.000\r\nSecond cue";
        var subtitle = LoadWebVttSubtitle(vtt);
        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal("Hello there", subtitle.Paragraphs[0].Text);
        Assert.Equal(5000, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(10000, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal("Second cue", subtitle.Paragraphs[1].Text);
        Assert.Equal(11000, subtitle.Paragraphs[1].StartTime.TotalMilliseconds);
        Assert.Equal(14000, subtitle.Paragraphs[1].EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToTextKeepsInlineTimestamps(bool numbered)
    {
        const string cue = "One<00:02.000><c> two</c><00:00:03.250> three";
        var subtitle = LoadWebVttSubtitle("WEBVTT\n\n00:00:01.000 --> 00:00:05.000\n" + cue);
        SubtitleFormat format = numbered ? new WebVTTFileWithLineNumber() : new WebVTT();

        Assert.Contains(cue, format.ToText(subtitle, string.Empty));
    }

    [Fact]
    public void RemoveNativeFormattingStripsInlineTimestampsWithOrWithoutHours()
    {
        var subtitle = LoadWebVttSubtitle("WEBVTT\n\n00:00:01.000 --> 00:00:05.000\nOne<00:02.000> two<00:00:03.250> three");

        new WebVTT().RemoveNativeFormatting(subtitle, new SubRip());

        Assert.Equal("One two three", Assert.Single(subtitle.Paragraphs).Text);
    }

    [Fact]
    public void ToTextEscapesNonTimestampAngleBracketsNextToAnInlineTimestamp()
    {
        var subtitle = LoadWebVttSubtitle("WEBVTT\n\n00:00:01.000 --> 00:00:05.000\n<1:2.3> <00:60.000> <00:02.000>2 < 3");

        Assert.Contains("&lt;1:2.3&gt; &lt;00:60.000&gt; <00:02.000>2 &lt; 3", new WebVTT().ToText(subtitle, string.Empty));
    }

    [Fact]
    public void EscapedInlineTimestampRemainsVisibleOnSaveAndConversion()
    {
        const string cue = "Show &lt;00:02.000&gt; &amp; &lt;00:00:03.250&gt;";
        var subtitle = LoadWebVttSubtitle("WEBVTT\n\n00:00:01.000 --> 00:00:05.000\n" + cue);
        var format = new WebVTT();

        Assert.Contains(cue, format.ToText(subtitle, string.Empty));
        format.RemoveNativeFormatting(subtitle, new SubRip());
        Assert.Equal("Show <00:02.000> & <00:00:03.250>", Assert.Single(subtitle.Paragraphs).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NumberedAndPlainWebVttKeepLiteralAndNativeTimestampsSeparate(bool numbered)
    {
        const string cue = "Show &lt;00:02.000&gt; <00:02.500>and &#60;00:03.000&#62;";
        var header = numbered ? "WEBVTT FILE\n\n1" : "WEBVTT\n";
        var subtitle = LoadWebVttSubtitle(header + "\n00:00:01.000 --> 00:00:05.000\n" + cue, numbered);
        SubtitleFormat source = numbered ? new WebVTTFileWithLineNumber() : new WebVTT();
        SubtitleFormat other = numbered ? new WebVTT() : new WebVTTFileWithLineNumber();
        const string expected = "Show &lt;00:02.000&gt; <00:02.500>and &lt;00:03.000&gt;";
        Assert.Contains(expected, source.ToText(subtitle, string.Empty));
        source.RemoveNativeFormatting(subtitle, other);
        var converted = other.ToText(subtitle, string.Empty);
        Assert.Contains(expected, converted);
        var reopened = LoadWebVttSubtitle(converted, !numbered);
        other.RemoveNativeFormatting(reopened, new SubRip());
        Assert.Equal("Show <00:02.000> and <00:03.000>", Assert.Single(reopened.Paragraphs).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SubRipTimestampsStayVisibleWhenExportedToWebVtt(bool numbered)
    {
        const string cue = "Show <00:02.000> and <00:00:03.500>";
        var lines = new List<string> { "1", "00:00:01,000 --> 00:00:05,000", cue };
        SubtitleFormat target = numbered ? new WebVTTFileWithLineNumber() : new WebVTT();
        const string expected = "Show &lt;00:02.000&gt; and &lt;00:00:03.500&gt;";
        Assert.Contains(expected, target.ToText(Subtitle.Parse(lines, ".srt"), string.Empty));

        var source = new SubRip();
        var subtitle = new Subtitle();
        source.LoadSubtitle(subtitle, lines, "test.srt");
        source.RemoveNativeFormatting(subtitle, target);
        var output = target.ToText(subtitle, string.Empty);
        Assert.Contains(expected, output);
        var reopened = LoadWebVttSubtitle(output, numbered);
        target.RemoveNativeFormatting(reopened, source);
        Assert.Equal(cue, Assert.Single(reopened.Paragraphs).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TimingsAddedAfterSwitchingFromSubRipAreNativeWebVtt(bool numbered)
    {
        var lines = new List<string> { "1", "00:00:01,000 --> 00:00:05,000", "Show <00:02.000>" };
        var subtitle = Subtitle.Parse(lines, ".srt");
        SubtitleFormat target = numbered ? new WebVTTFileWithLineNumber() : new WebVTT();

        subtitle.OriginalFormat.RemoveNativeFormatting(subtitle, target);
        subtitle.Paragraphs[0].Text += " <00:03.000>now";

        var output = target.ToText(subtitle, string.Empty);
        Assert.Contains("Show &lt;00:02.000&gt; <00:03.000>now", output);
        var reopened = LoadWebVttSubtitle(output, numbered);
        target.RemoveNativeFormatting(reopened, new SubRip());
        Assert.Equal("Show <00:02.000> now", Assert.Single(reopened.Paragraphs).Text);
    }

    [Fact]
    public void LoadSubtitleDoesNotMergeCuesWithDifferentTimeCodes()
    {
        var vtt = "WEBVTT\r\n\r\n00:00:01.000 --> 00:00:04.000\r\nHello\r\n\r\n00:00:05.000 --> 00:00:08.000\r\nWorld";
        var subtitle = LoadWithTimeCodeMerging(vtt);
        Assert.Equal(2, subtitle.Paragraphs.Count);
    }

    [Fact]
    public void LoadSubtitleDoesNotMergeCuesWithSameTimeCodesButDifferentRegions()
    {
        var vtt = "WEBVTT\r\n\r\n00:00:01.000 --> 00:00:04.000 region:top\r\nHello\r\n\r\n00:00:01.000 --> 00:00:04.000 region:bottom\r\nWorld";
        var subtitle = LoadWithTimeCodeMerging(vtt);
        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal("Hello", subtitle.Paragraphs[0].Text);
        Assert.Equal("World", subtitle.Paragraphs[1].Text);
    }

    // A cue split horizontally into two halves of the same line (#10444) sits on one row -
    // different position%, near-identical line% - and must still be merged.
    [Fact]
    public void LoadSubtitleMergesCuesSplitHorizontallyOnTheSameRow()
    {
        var vtt = "WEBVTT\r\n\r\n" +
                  "00:00:41.166 --> 00:00:44.461 position:36.67%,start align:start size:36.67% line:79.29%\r\nSo you've come\r\n\r\n" +
                  "00:00:41.166 --> 00:00:44.461 position:23.33%,start align:start size:61.43% line:84.62%\r\nto the master for guidance?";
        var subtitle = LoadWithTimeCodeMerging(vtt);

        // The second half keeps the {\an1} its own position% earns - pre-existing, not what this covers.
        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("So you've come" + Environment.NewLine + "{\\an1}to the master for guidance?", subtitle.Paragraphs[0].Text);
    }

    // A caption pinned to the top of the screen over the dialogue below it shares the time codes but not
    // the placement - merging them leaves a single alignment for both, so one of the two lands in the
    // wrong half of the screen.
    [Fact]
    public void LoadSubtitleDoesNotMergeCuesPlacedFarApartVertically()
    {
        var vtt = "WEBVTT\r\n\r\n" +
                  "00:09:48.666 --> 00:09:50.600 position:50.00%,middle align:middle size:80.00% line:79.33%\r\nLook at Lori's Snapmatic.\r\n\r\n" +
                  "00:09:48.666 --> 00:09:50.600 position:50.00%,middle align:middle size:80.00% line:10.00%\r\n[INTERACTION PROMPT: HOLD HANDS]";
        var subtitle = LoadWithTimeCodeMerging(vtt);

        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Equal("Look at Lori's Snapmatic.", subtitle.Paragraphs[0].Text);
        Assert.Equal("{\\an8}[INTERACTION PROMPT: HOLD HANDS]", subtitle.Paragraphs[1].Text);
    }

    // A three-row caption reaches the top row of the pair one comparison at a time, so every row of it
    // still ends up in one paragraph even though the first and the last are more than a row apart.
    [Fact]
    public void LoadSubtitleMergesAllRowsOfACaptionSpanningThreeRows()
    {
        var vtt = "WEBVTT\r\n\r\n" +
                  "00:00:01.000 --> 00:00:04.000 line:74.00%\r\nRow one\r\n\r\n" +
                  "00:00:01.000 --> 00:00:04.000 line:79.33%\r\nRow two\r\n\r\n" +
                  "00:00:01.000 --> 00:00:04.000 line:84.67%\r\nRow three";
        var subtitle = LoadWithTimeCodeMerging(vtt);

        // The top row carries the {\an5} its own line% earns from GetPositionInfo's 75% band -
        // pre-existing, and unchanged by the merge check.
        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("{\\an5}Row one" + Environment.NewLine + "Row two" + Environment.NewLine + "Row three", subtitle.Paragraphs[0].Text);
    }

    [Theory]
    [InlineData("line:10.00%", "line:20.00%", 1)]   // consecutive rows near the top
    [InlineData("line:79.33%", "line:84.67%", 1)]   // consecutive rows at the bottom
    [InlineData("line:74.00%", "line:79.33%", 1)]   // consecutive rows either side of the middle of the screen
    [InlineData("", "", 1)]                         // no cue settings at all - neither says where it sits
    [InlineData("line:79.33%", "", 1)]              // only one of the two says where it sits
    [InlineData("line:auto", "line:10.00%", 1)]     // "auto" says nothing we can compare
    [InlineData("line:-2", "line:-1", 1)]           // consecutive rows counted from the bottom
    [InlineData("line:10.00%", "line:84.67%", 2)]   // top of the screen vs bottom
    [InlineData("line:10.00%", "line:50.00%", 2)]   // top vs the middle
    [InlineData("line:50.00%", "line:84.67%", 2)]   // middle vs the bottom
    [InlineData("line:0", "line:16", 2)]            // line numbers instead of percentages
    [InlineData("line:-16", "line:79.33%", 2)]      // a negative line number counts from the bottom: -16 is the top
    [InlineData("line:-2,start", "line:-1,start", 1)] // the spec's alignment suffix rides along on line numbers too
    [InlineData("line:0,start", "line:-1,end", 2)]  // top vs bottom, both spelled with an alignment suffix
    public void LoadSubtitleMergesOnlyCuesPlacedCloseTogetherVertically(string firstCueSettings, string secondCueSettings, int expectedCount)
    {
        var vtt = "WEBVTT\r\n\r\n" +
                  "00:00:01.000 --> 00:00:04.000 " + firstCueSettings + "\r\nHello\r\n\r\n" +
                  "00:00:01.000 --> 00:00:04.000 " + secondCueSettings + "\r\nWorld";
        var subtitle = LoadWithTimeCodeMerging(vtt);

        Assert.Equal(expectedCount, subtitle.Paragraphs.Count);
    }

    // Regression coverage for https://github.com/SubtitleEdit/subtitleedit/issues/10676
    // Apple TV WebVTT files carry `X-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000` (HLS segment metadata)
    // and a STYLE block using class selectors like `.styledotAB9216dotitalic` for italic/bold/color.
    // The sample file's first cue is `00:00:30.030 --> 00:00:34.243`.

    [Fact]
    public void AppleTVSample_XTimestampMap_Disabled_KeepsLocalTimeCodes()
    {
        var original = Configuration.Settings.SubtitleSettings.WebVttUseXTimestampMap;
        try
        {
            Configuration.Settings.SubtitleSettings.WebVttUseXTimestampMap = false;

            var subtitle = LoadWebVttFile("sample_WebVTT_AppleTV.webvtt");

            Assert.NotEmpty(subtitle.Paragraphs);
            Assert.Equal(30_030, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
            Assert.Equal(34_243, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        }
        finally
        {
            Configuration.Settings.SubtitleSettings.WebVttUseXTimestampMap = original;
        }
    }

    [Fact]
    public void AppleTVSample_XTimestampMap_Enabled_ShiftsCuesByTenSeconds()
    {
        var original = Configuration.Settings.SubtitleSettings.WebVttUseXTimestampMap;
        try
        {
            Configuration.Settings.SubtitleSettings.WebVttUseXTimestampMap = true;

            var subtitle = LoadWebVttFile("sample_WebVTT_AppleTV.webvtt");

            // MPEGTS 900000 / 90000 = 10s offset added to LOCAL 00:00:00.000.
            Assert.NotEmpty(subtitle.Paragraphs);
            Assert.Equal(40_030, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
            Assert.Equal(44_243, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        }
        finally
        {
            Configuration.Settings.SubtitleSettings.WebVttUseXTimestampMap = original;
        }
    }

    [Fact]
    public void AppleTVSample_RemoveNativeFormatting_ConvertsStyleClassesToHtmlTags()
    {
        var subtitle = LoadWebVttFile("sample_WebVTT_AppleTV.webvtt");
        var webVtt = new WebVTT();

        // Cue 1: <c.styledotAB9216>...</c>  → bold + color (font-weight:bold; color:#AB9216)
        // Cue 7: <c.styledotAB9216dotitalic>...</c>  → bold + italic + color
        var cueAB9216 = subtitle.Paragraphs[0].Text;
        var cueAB9216Italic = subtitle.Paragraphs[6].Text;

        Assert.Contains("<c.styledotAB9216>", cueAB9216);
        Assert.Contains("<c.styledotAB9216dotitalic>", cueAB9216Italic);

        webVtt.RemoveNativeFormatting(subtitle, new SubRip());

        var converted1 = subtitle.Paragraphs[0].Text;
        var converted7 = subtitle.Paragraphs[6].Text;

        // After conversion no class-based `<c...>` tags should remain.
        Assert.DoesNotContain("<c.", converted1);
        Assert.DoesNotContain("<c.", converted7);

        // Cue 1 should carry bold + color from the STYLE block.
        Assert.Contains("<b>", converted1);
        Assert.Contains("</b>", converted1);
        Assert.Contains("#AB9216", converted1);

        // Cue 7 should additionally carry italic.
        Assert.Contains("<i>", converted7);
        Assert.Contains("</i>", converted7);
        Assert.Contains("<b>", converted7);
        Assert.Contains("#AB9216", converted7);
    }

    // Covers the "Save as" conversion (#11954): saving a WebVTT to SubRip runs the source format's
    // RemoveNativeFormatting, which must turn bare named color classes (no STYLE block) into
    // <font color="..."> so players that don't understand <c.color> still show the color.
    [Fact]
    public void RemoveNativeFormatting_BareColorClass_ConvertsToFontColor()
    {
        var vtt = "WEBVTT\r\n\r\n00:00:01.000 --> 00:00:04.000\r\n<c.magenta>Hello</c> world";
        var subtitle = LoadWebVttSubtitle(vtt);

        Assert.Contains("<c.magenta>", subtitle.Paragraphs[0].Text);

        new WebVTT().RemoveNativeFormatting(subtitle, new SubRip());
        var converted = subtitle.Paragraphs[0].Text;

        Assert.DoesNotContain("<c.", converted);
        Assert.Contains("<font color=\"magenta\">", converted);
        Assert.Contains("</font>", converted);
        Assert.Contains("world", converted);
    }

    [Fact]
    public void RemoveNativeFormatting_HexColorClass_ConvertsToFontColor()
    {
        var vtt = "WEBVTT\r\n\r\n00:00:01.000 --> 00:00:04.000\r\n<c.color008000>Green</c>";
        var subtitle = LoadWebVttSubtitle(vtt);

        new WebVTT().RemoveNativeFormatting(subtitle, new SubRip());
        var converted = subtitle.Paragraphs[0].Text;

        Assert.DoesNotContain("<c.", converted);
        Assert.Contains("<font color=\"#008000\">", converted);
        Assert.Contains("</font>", converted);
    }

    // #15125: streaming services put one class with the player's near-white text color on every
    // cue. That is not formatting worth keeping, so the SubRip text must come out clean.
    [Fact]
    public void RemoveNativeFormatting_OnlyNearWhiteRgbaColor_AddsNoFontTags()
    {
        const string c = "<c.background-color_transparent.color_EBEBEB.font-family_default.font-style_normal.font-weight_normal.text-shadow_#101010-1px>";
        var vtt = "WEBVTT\r\n\r\nSTYLE\r\n" +
                  "::cue(.background-color_transparent) {\r\n  background-color: rgba(255,255,255,0.0);\r\n}\r\n" +
                  "::cue(.color_EBEBEB) {\r\n  color: rgba(235,235,235,1.000000);\r\n}\r\n" +
                  "::cue(.font-style_normal) {\r\n  font-style: normal;\r\n}\r\n" +
                  "::cue(.text-shadow_#101010-1px) {\r\n  text-shadow: #101010 1px;\r\n}\r\n" +
                  "::cue(.font-style_italic) {\r\n  font-style: italic;\r\n}\r\n\r\n" +
                  "00:00:06.975 --> 00:00:10.975 line:81.11% align:center\r\n" + c + "First line,\r\nsecond line.</c>\r\n\r\n" +
                  "00:00:22.558 --> 00:00:23.600 line:85.56% align:center\r\n" + c + "<c.font-style_italic>Italic line.</c></c>\r\n";
        var subtitle = LoadWebVttSubtitle(vtt);

        new WebVTT().RemoveNativeFormatting(subtitle, new SubRip());

        Assert.Equal("First line," + Environment.NewLine + "second line.", subtitle.Paragraphs[0].Text);
        Assert.Equal("<i>Italic line.</i>", subtitle.Paragraphs[1].Text);
    }

    [Fact]
    public void RemoveNativeFormatting_OnlyNearWhiteNamedColor_AddsNoFontTags()
    {
        var vtt = "WEBVTT\r\n\r\nSTYLE\r\n::cue(.gainsboro) { color:gainsboro; }\r\n\r\n" +
                  "00:00:06.590 --> 00:00:08.592 position:50%\r\n<c.gainsboro>Line one</c>\r\n<c.gainsboro>Line two</c>\r\n\r\n" +
                  "00:00:08.675 --> 00:00:10.052 position:50%\r\n<c.gainsboro>Line three</c>\r\n";
        var subtitle = LoadWebVttSubtitle(vtt);

        new WebVTT().RemoveNativeFormatting(subtitle, new SubRip());

        Assert.Equal("Line one" + Environment.NewLine + "Line two", subtitle.Paragraphs[0].Text);
        Assert.Equal("Line three", subtitle.Paragraphs[1].Text);
    }

    // A near-white color next to other colors tells speakers apart, so it stays - and a CSS rgba()
    // value becomes "#RRGGBB", which is what players understand in a font tag.
    [Fact]
    public void RemoveNativeFormatting_NearWhiteAmongOtherColors_KeepsFontTagsAsHex()
    {
        var vtt = "WEBVTT\r\n\r\nSTYLE\r\n" +
                  "::cue(.one) { color: rgba(235,235,235,1.000000); }\r\n" +
                  "::cue(.two) { color: rgb(255, 255, 0); }\r\n" +
                  "::cue(.hidden) { color: rgba(255,0,0,0.0); }\r\n\r\n" +
                  "00:00:01.000 --> 00:00:02.000\r\n<c.one>First speaker</c>\r\n\r\n" +
                  "00:00:03.000 --> 00:00:04.000\r\n<c.two>Second speaker</c>\r\n\r\n" +
                  "00:00:05.000 --> 00:00:06.000\r\n<c.hidden>Transparent</c>\r\n";
        var subtitle = LoadWebVttSubtitle(vtt);

        new WebVTT().RemoveNativeFormatting(subtitle, new SubRip());

        Assert.Equal("<font color=\"#EBEBEB\">First speaker</font>", subtitle.Paragraphs[0].Text);
        Assert.Equal("<font color=\"#FFFF00\">Second speaker</font>", subtitle.Paragraphs[1].Text);
        Assert.Equal("Transparent", subtitle.Paragraphs[2].Text);
    }

    // yt-dlp "--write-auto-subs" output for a YouTube video: roll-up captions where each spoken
    // line first appears with per-word time codes and then again as the top line of the next cue,
    // joined by 10 ms bridge cues, all tagged "align:start position:0%".
    private const string YouTubeAutoCaptionsVtt =
        "WEBVTT\r\n" +
        "Kind: captions\r\n" +
        "Language: en\r\n" +
        "\r\n" +
        "00:00:00.000 --> 00:00:01.510 align:start position:0%\r\n" +
        " \r\n" +
        "Let<00:00:00.320><c> us</c><00:00:00.440><c> look</c><00:00:00.640><c> at</c><00:00:00.720><c> some</c><00:00:00.920><c> new</c><00:00:01.080><c> features</c><00:00:01.440><c> in</c>\r\n" +
        "\r\n" +
        "00:00:01.510 --> 00:00:01.520 align:start position:0%\r\n" +
        "Let us look at some new features in\r\n" +
        " \r\n" +
        "\r\n" +
        "00:00:01.520 --> 00:00:03.750 align:start position:0%\r\n" +
        "Let us look at some new features in\r\n" +
        "Subtitle<00:00:02.120><c> Edit</c><00:00:02.560><c> that</c><00:00:02.720><c> I</c><00:00:02.800><c> feel</c><00:00:03.200><c> you</c><00:00:03.400><c> need</c><00:00:03.640><c> to</c>\r\n" +
        "\r\n" +
        "00:00:03.750 --> 00:00:03.760 align:start position:0%\r\n" +
        "Subtitle Edit that I feel you need to\r\n" +
        " \r\n" +
        "\r\n" +
        "00:00:03.760 --> 00:00:06.190 align:start position:0%\r\n" +
        "Subtitle Edit that I feel you need to\r\n" +
        "know<00:00:03.880><c> about</c><00:00:04.400><c> now.</c>\r\n";

    [Fact]
    public void LoadSubtitleCleansUpYouTubeAutoCaptions()
    {
        var subtitle = LoadWebVttSubtitle(YouTubeAutoCaptionsVtt);

        Assert.Equal(3, subtitle.Paragraphs.Count);

        Assert.Equal("Let us look at some new features in", subtitle.Paragraphs[0].Text);
        Assert.Equal(0, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(1510, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);

        Assert.Equal("Subtitle Edit that I feel you need to", subtitle.Paragraphs[1].Text);
        Assert.Equal(1520, subtitle.Paragraphs[1].StartTime.TotalMilliseconds);
        Assert.Equal(3750, subtitle.Paragraphs[1].EndTime.TotalMilliseconds);

        Assert.Equal("know about now.", subtitle.Paragraphs[2].Text);
        Assert.Equal(3760, subtitle.Paragraphs[2].StartTime.TotalMilliseconds);
        Assert.Equal(6190, subtitle.Paragraphs[2].EndTime.TotalMilliseconds);
    }

    [Fact]
    public void LoadSubtitleYouTubeAutoCaptionsHasNoTagsLeft()
    {
        var subtitle = LoadWebVttSubtitle(YouTubeAutoCaptionsVtt);

        foreach (var p in subtitle.Paragraphs)
        {
            Assert.DoesNotContain("{\\an", p.Text);
            Assert.DoesNotContain("<c", p.Text);
            Assert.DoesNotContain("<00:", p.Text);
        }
    }

    // A karaoke-style WebVTT has the same per-word time codes but no roll-up duplicates - it must
    // be left exactly as it is.
    [Fact]
    public void LoadSubtitleKeepsKaraokeStyleWordTimeCodes()
    {
        var vtt = "WEBVTT\r\n" +
                  "\r\n" +
                  "00:00:01.000 --> 00:00:04.000\r\n" +
                  "One<00:00:02.000><c> two</c>\r\n" +
                  "\r\n" +
                  "00:00:05.000 --> 00:00:08.000\r\n" +
                  "Three<00:00:06.000><c> four</c>\r\n" +
                  "\r\n" +
                  "00:00:09.000 --> 00:00:12.000\r\n" +
                  "Five<00:00:10.000><c> six</c>\r\n" +
                  "\r\n" +
                  "00:00:13.000 --> 00:00:16.000\r\n" +
                  "Seven<00:00:14.000><c> eight</c>\r\n";
        var subtitle = LoadWebVttSubtitle(vtt);

        Assert.Equal(4, subtitle.Paragraphs.Count);
        Assert.Equal("One<00:00:02.000><c> two</c>", subtitle.Paragraphs[0].Text);
    }

    // Cue settings with exact line%/position% values must survive a load/save round trip - before
    // the fix the export re-mapped them to the coarse WebVttCueAnX grid defaults (#10209).
    [Theory]
    [InlineData("line:25% position:25%")]
    [InlineData("line:72.69% align:left position:44.90% size:10.21%")]
    [InlineData("line:90% position:50%")]
    public void ToTextKeepsExactCuePositionSettings(string cueSettings)
    {
        var vtt = "WEBVTT\n\n00:00:01.000 --> 00:00:02.000 " + cueSettings + "\nHello";
        var subtitle = LoadWebVttSubtitle(vtt);

        var output = new WebVTT().ToText(subtitle, null);

        Assert.Contains(cueSettings, output);
    }

    // "region:" is written separately from the raw cue settings, so re-emitting the raw string
    // verbatim wrote it twice whenever the source listed it after the other settings.
    [Theory]
    [InlineData("region:r1 line:10%")]
    [InlineData("line:10% region:r1")]
    [InlineData("line:10% region:r1 align:left")]
    [InlineData("region:r1")]
    public void ToTextWritesRegionOnlyOnce(string cueSettings)
    {
        var vtt = "WEBVTT\n\nREGION\nid:r1\n\n00:00:01.000 --> 00:00:02.000 " + cueSettings + "\nHello";
        var subtitle = LoadWebVttSubtitle(vtt);

        var output = new WebVTT().ToText(subtitle, null);
        var cueLine = output.SplitToLines().First(l => l.Contains("-->"));

        Assert.Equal(1, cueLine.Split(new[] { "region:" }, StringSplitOptions.None).Length - 1);
        Assert.Contains("region:r1", cueLine);
    }

    // The other settings must still survive alongside the region.
    [Fact]
    public void ToTextKeepsPositionSettingsNextToRegion()
    {
        var vtt = "WEBVTT\n\nREGION\nid:r1\n\n00:00:01.000 --> 00:00:02.000 line:72.69% region:r1 position:44.90%\nHello";
        var subtitle = LoadWebVttSubtitle(vtt);

        var output = new WebVTT().ToText(subtitle, null);
        var cueLine = output.SplitToLines().First(l => l.Contains("-->"));

        Assert.Contains("line:72.69%", cueLine);
        Assert.Contains("position:44.90%", cueLine);
        Assert.Equal(1, cueLine.Split(new[] { "region:" }, StringSplitOptions.None).Length - 1);
    }

    [Theory]
    [InlineData("<v Joe>Hello", "Joe")]
    [InlineData("<v Joe Smith>Hello</v>", "Joe Smith")]
    [InlineData("<v Joe>Hello\r\n<v Ann>Hi", "Joe")] // first voice wins - it is the line's speaker
    [InlineData("Hello", "")]
    [InlineData("", "")]
    public void GetVoiceReadsTheFirstVoiceTag(string text, string expected)
    {
        Assert.Equal(expected, WebVTT.GetVoice(text));
    }

    [Fact]
    public void GetVoicesOfOneTextListsEachVoiceOnce()
    {
        var voices = WebVTT.GetVoices("<v Joe>Hello</v> <v Ann>Hi</v> <v Joe>Bye</v>");

        Assert.Equal(new List<string> { "Joe", "Ann" }, voices);
    }

    [Fact]
    public void WebVttFileWithLineNumberWritesHoursLikeWebVtt()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello", 5005, 8400));

        var output = new WebVTTFileWithLineNumber().ToText(subtitle, null);
        var cueLine = output.SplitToLines().First(l => l.Contains("-->"));

        Assert.Equal("00:00:05.005 --> 00:00:08.400", cueLine);
    }
}
