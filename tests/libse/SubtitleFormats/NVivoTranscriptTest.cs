using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class NVivoTranscriptTest
{
    [Theory]
    [InlineData(1249, 1550, "00:00:01.2-00:00:01.6", 1200, 1600)]
    [InlineData(1250, 1251, "00:00:01.3-00:00:01.4", 1300, 1400)]
    [InlineData(59_949, 59_950, "00:00:59.9-00:01:00.0", 59_900, 60_000)]
    [InlineData(3_599_999, 3_600_001, "01:00:00.0-01:00:00.1", 3_600_000, 3_600_100)]
    [InlineData(359_999_950, 360_000_123, "100:00:00.0-100:00:00.1", 360_000_000, 360_000_100)]
    [InlineData(35_999_999_950d, 35_999_999_999d, "9999:59:59.8-9999:59:59.9", 35_999_999_800d, 35_999_999_900d)]
    public void RoundTripsTenthsWithoutChangingSource(double start, double end, string span, double roundedStart, double roundedEnd)
    {
        var settings = Configuration.Settings.SubtitleSettings;
        var previous = settings.NVivoExportTenths;
        try
        {
            settings.NVivoExportTenths = true;
            var cue = new Paragraph("Hello", start, end) { Actor = "HOST:", NVivoHasExplicitEndTime = true };
            var source = new Subtitle { Paragraphs = { cue } };
            var format = new NVivoTranscript();
            var text = format.ToText(source, "");
            Assert.Equal($"{span}\tHOST:\tHello", text);
            Assert.Equal(start, cue.StartTime.TotalMilliseconds);
            Assert.Equal(end, cue.EndTime.TotalMilliseconds);

            var reopened = Subtitle.Parse(text.SplitToLines(), ".txt");
            Assert.NotNull(reopened);
            Assert.IsType<NVivoTranscript>(reopened.OriginalFormat);
            var parsed = Assert.Single(reopened.Paragraphs);
            Assert.Equal(roundedStart, parsed.StartTime.TotalMilliseconds);
            Assert.Equal(roundedEnd, parsed.EndTime.TotalMilliseconds);
            Assert.True(parsed.NVivoHasExplicitEndTime);
            Assert.Equal(text, format.ToText(reopened, ""));
        }
        finally
        {
            settings.NVivoExportTenths = previous;
        }
    }

    [Fact]
    public void TenthsOnlyAffectExportAndKeepInferredEndsImplicit()
    {
        var settings = Configuration.Settings.SubtitleSettings;
        var previous = settings.NVivoExportTenths;
        try
        {
            settings.NVivoExportTenths = true;
            var source = Subtitle.Parse(new List<string> { "00:01.021\tHOST:\tFirst", "00:01.049\tGUEST:\tSecond" }, ".txt");
            Assert.NotNull(source);
            var format = new NVivoTranscript();
            var lines = format.ToText(source, "").SplitToLines();
            Assert.Equal(new[] { "00:00:01.0\tHOST:\tFirst", "00:00:01.0\tGUEST:\tSecond" }, lines);
            var reopened = Subtitle.Parse(lines, ".txt");
            Assert.NotNull(reopened);
            Assert.IsType<NVivoTranscript>(reopened.OriginalFormat);
            Assert.Equal(2, reopened.Paragraphs.Count);
            Assert.All(reopened.Paragraphs, p =>
            {
                Assert.False(p.NVivoHasExplicitEndTime);
                Assert.True(p.DurationTotalMilliseconds > 0);
            });

            settings.NVivoExportTenths = false;
            Assert.Equal(new[] { "00:01.021\tHOST:\tFirst", "00:01.049\tGUEST:\tSecond" }, format.ToText(source, "").SplitToLines());
        }
        finally
        {
            settings.NVivoExportTenths = previous;
        }
    }

    [Fact]
    public void HeaderlessTimespanCanHaveAnEmptySpeaker()
    {
        var lines = new List<string> { "00:00:01-00:00:02\t\tMusic" };
        var source = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(source);
        Assert.IsType<NVivoTranscript>(source.OriginalFormat);
        Assert.Equal(lines, new NVivoTranscript().ToText(source, "").SplitToLines());
    }

    [Fact]
    public void AddsHeaderForNamedSpeakersWhenConverting()
    {
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Hello", 1000, 2000) { Actor = "Alex Smith" });
        var lines = new NVivoTranscript().ToText(source, "").SplitToLines();
        Assert.Equal("Timespan\tSpeaker\tContent", lines[0]);
        var reopened = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(reopened);
        Assert.Equal("Alex Smith", Assert.Single(reopened.Paragraphs).Actor);
    }

    [Fact]
    public void RoundTripsHeaderNamedSpeakersAndBlankSpeakerCells()
    {
        var lines = new List<string>
        {
            "Timespan\tSpeaker\tContent",
            "00:00:08\tRiver, Alex (Student)\tFirst",
            "00:00:08.5\tZoë Martin\tSecond",
            "00:00:12\t\tThird",
        };
        var source = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(source);
        Assert.IsType<NVivoTranscript>(source.OriginalFormat);
        var exported = new NVivoTranscript().ToText(source, "").SplitToLines();
        Assert.Equal(lines[0], exported[0]);
        var reopened = Subtitle.Parse(exported, ".txt");
        Assert.NotNull(reopened);
        Assert.IsType<NVivoTranscript>(reopened.OriginalFormat);
        Assert.Equal(new double[] { 8000, 8500, 12000 }, reopened.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
        Assert.Equal(new[] { "River, Alex (Student)", "Zoë Martin", "" }, reopened.Paragraphs.Select(p => p.Actor));
        Assert.Equal(new[] { "First", "Second", "Third" }, reopened.Paragraphs.Select(p => p.Text));
    }

    [Theory]
    [InlineData("-")]
    [InlineData(" / ")]
    public void RoundTripsTimespansAndTimestampsInThreeColumns(string separator)
    {
        var lines = new List<string>
        {
            $"00:59:59.9{separator}01:00:00.1\tSPEAKER1:\tBefore , after .",
            "01:00:01\tSPEAKER2:\tNext",
        };
        var source = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(source);
        Assert.IsType<NVivoTranscript>(source.OriginalFormat);
        source.Paragraphs[1].Text = "Two\twords" + Environment.NewLine + "here";
        var exported = new NVivoTranscript().ToText(source, "").SplitToLines();
        Assert.Equal("00:59:59.900-01:00:00.100\tSPEAKER1:\tBefore , after .", exported[0]);
        Assert.All(exported, line => Assert.Equal(3, line.Split('\t').Length));
        var reopened = Subtitle.Parse(exported, ".txt");
        Assert.NotNull(reopened);
        Assert.IsType<NVivoTranscript>(reopened.OriginalFormat);
        Assert.Equal(3_599_900, reopened.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(3_600_100, reopened.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal("Two words here", reopened.Paragraphs[1].Text);
        Assert.False(reopened.Paragraphs[1].NVivoHasExplicitEndTime);
    }

    [Fact]
    public void RepeatedStartsKeepBothSpeakersAndPositiveDurations()
    {
        var lines = new List<string> { "59:59\tSPEAKER1:\tOne", "59:59\tSPEAKER2:\tTwo", "01:00:00\tSPEAKER3:\tThree" };
        var source = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(source);
        var reopened = Subtitle.Parse(new NVivoTranscript().ToText(source, "").SplitToLines(), ".txt");
        Assert.NotNull(reopened);
        Assert.Equal(new[] { "SPEAKER1:", "SPEAKER2:", "SPEAKER3:" }, reopened.Paragraphs.Select(p => p.Actor));
        Assert.Equal(new double[] { 3_599_000, 3_599_000, 3_600_000 }, reopened.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
        Assert.Equal(3_599_999, reopened.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.All(reopened.Paragraphs, p => Assert.True(p.DurationTotalMilliseconds > 0));
    }

    [Theory]
    [InlineData("00:00.001", "00:00:00.002", 1, 2)]
    [InlineData("00:01,2", "00:01,23", 1200, 1230)]
    [InlineData("59:59.999", "1:00:00.001", 3_599_999, 3_600_001)]
    [InlineData("01:00:00,005", "01:00:02.07", 3_600_005, 3_602_070)]
    [InlineData("10:00:00.123", "10:00:01.999", 36_000_123, 36_001_999)]
    [InlineData("10:00:00.000", "10:00:01.000", 36_000_000, 36_001_000)]
    public void RoundTripsFractionalTimestamps(string start, string end, double startMs, double endMs)
    {
        var source = Subtitle.Parse(new List<string> { $"{start}\tHOST:\tFirst\tcontinued\t{end}" }, ".txt");
        Assert.NotNull(source);
        Assert.IsType<NVivoTranscript>(source.OriginalFormat);
        var exported = new NVivoTranscript().ToText(source, "").SplitToLines();
        var reopened = Subtitle.Parse(exported, ".txt");
        Assert.NotNull(reopened);
        Assert.IsType<NVivoTranscript>(reopened.OriginalFormat);
        foreach (var subtitle in new[] { source, reopened })
        {
            var cue = Assert.Single(subtitle.Paragraphs);
            Assert.Equal(startMs, cue.StartTime.TotalMilliseconds);
            Assert.Equal(endMs, cue.EndTime.TotalMilliseconds);
            Assert.Equal("HOST:", cue.Actor);
            Assert.Equal("First continued", cue.Text);
        }
    }

    [Fact]
    public void FractionalStartsDoNotMakeMixedInputMatch()
    {
        var lines = new List<string> { "00:01.123\tHOST:\tFirst", "00:02.500\tGuest:\tSecond", "00:03.456\tHOST:\tThird" };
        Assert.False(new NVivoTranscript().IsMine(lines, ""));
    }

    [Fact]
    public void RoundTripsFractionalStartsWithoutAddingInferredEnds()
    {
        var lines = new List<string> { "59:59.999\tHOST:\tFirst", "1:00:00.002\tGUEST:\tSecond", "1:00:02.500" };
        var source = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(source);
        var exported = new NVivoTranscript().ToText(source, "").SplitToLines();
        Assert.Equal(lines.Take(2), exported);
        var reopened = Subtitle.Parse(exported, ".txt");
        Assert.NotNull(reopened);
        Assert.IsType<NVivoTranscript>(reopened.OriginalFormat);
        Assert.Equal(3_600_001, reopened.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(3_600_002, reopened.Paragraphs[1].StartTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData("00:01", "00:00:03", "00:05")]
    [InlineData("59:59", "01:00:01", "1:00:05")]
    [InlineData("1:00:00", "01:00:20", "1:00:25")]
    [InlineData("10:00:00", "10:00:20", "10:00:25")]
    public void ConvertsLegacyEndColumnToTimespan(string start, string end, string next)
    {
        var lines = new List<string> { $"{start}\tHOST:\tFirst\t{end}", $"{next}\tGUEST:\tSecond" };
        var source = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(source);
        Assert.IsType<NVivoTranscript>(source.OriginalFormat);

        var exported = new NVivoTranscript().ToText(new Subtitle(source), "").SplitToLines();
        var fullStart = start.Length == 5 ? "00:" + start : start.PadLeft(8, '0');
        Assert.Equal(new[] { $"{fullStart}-{end}\tHOST:\tFirst", lines[1] }, exported);
        var reopened = Subtitle.Parse(exported, ".txt");

        Assert.NotNull(reopened);
        Assert.IsType<NVivoTranscript>(reopened.OriginalFormat);
        Assert.Equal(source.Paragraphs.Select(p => p.EndTime.TotalMilliseconds), reopened.Paragraphs.Select(p => p.EndTime.TotalMilliseconds));
        Assert.Equal(new[] { "First", "Second" }, reopened.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { "HOST:", "GUEST:" }, reopened.Paragraphs.Select(p => p.Actor));
    }

    [Fact]
    public void RoundTripsEditedExplicitEndOnLastCue()
    {
        var source = Subtitle.Parse(new List<string> { "59:59\tHOST:\tFirst", "1:00:00\tGUEST:\tSecond\t1:00:03" }, ".txt");
        Assert.NotNull(source);
        source.Paragraphs[1].EndTime.TotalMilliseconds = 3_607_000;

        var exported = new NVivoTranscript().ToText(source, "").SplitToLines();
        Assert.Equal("59:59\tHOST:\tFirst", exported[0]);
        Assert.Equal("01:00:00-01:00:07\tGUEST:\tSecond", exported[1]);
        var reopened = Subtitle.Parse(exported, ".txt");
        Assert.NotNull(reopened);
        Assert.Equal(3_607_000, reopened.Paragraphs[1].EndTime.TotalMilliseconds);
    }

    [Fact]
    public void ShortenedExplicitCueKeepsItsSubsecondEnd()
    {
        var source = Subtitle.Parse(new List<string> { "00:59\tHOST:\tFirst\t00:01:02", "01:03\tGUEST:\tSecond" }, ".txt");
        Assert.NotNull(source);
        source.Paragraphs[0].EndTime.TotalMilliseconds = 59_500;

        var lines = new NVivoTranscript().ToText(source, "").SplitToLines();
        Assert.Equal("00:00:59-00:00:59.500\tHOST:\tFirst", lines[0]);
        var reopened = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(reopened);
        Assert.Equal("First", reopened.Paragraphs[0].Text);
        Assert.Equal(59_500, reopened.Paragraphs[0].EndTime.TotalMilliseconds);
    }

    [Fact]
    public void RoundTripsAcrossTheFirstHour()
    {
        var format = new NVivoTranscript();
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Before the hour", 3_599_000, 3_599_999) { Actor = "HOST:" });
        source.Paragraphs.Add(new Paragraph("At the hour", 3_600_000, 3_602_000) { Actor = "GUEST:" });
        source.Paragraphs.Add(new Paragraph("After the hour", 3_723_000, 3_725_000));

        var exported = format.ToText(source, "").SplitToLines();
        Assert.All(exported, line => Assert.Equal(3, line.Split('\t').Length));
        var parsed = Subtitle.Parse(exported, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(source.Paragraphs.Select(p => p.StartTime.TotalMilliseconds), parsed.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
        Assert.Equal(source.Paragraphs.Select(p => p.Text), parsed.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { "HOST:", "GUEST:", "UNKNOWN1:" }, parsed.Paragraphs.Select(p => p.Actor));
    }

    [Fact]
    public void KeepsDialogueAfterAnExtraTab()
    {
        var lines = new List<string> { "59:59\tHOST:\tFirst", "1:00:00\tHOST:\tSecond\tcontinued" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(new[] { "First", "Second continued" }, parsed.Paragraphs.Select(p => p.Text));
    }

    [Theory]
    [InlineData("1:00:02\tGuest:\tSecond")]
    [InlineData("1:00:02 Second")]
    [InlineData("1:00:02.000\tSecond")]
    public void DoesNotClaimPartOfAMixedTranscript(string middle)
    {
        var lines = new List<string> { "1:00:00\tHOST:\tFirst", middle, "1:00:04\tHOST:\tThird" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.Equal(3, parsed.Paragraphs.Count);
        Assert.EndsWith("Second", parsed.Paragraphs[1].Text);
    }

    [Fact]
    public void DoesNotClaimMixedInputAfterTooManyUnrecognizedLines()
    {
        var lines = new List<string> { "9:59:49\tGuest:\tKeep me" };
        lines.AddRange(Enumerable.Range(50, 10).Select(i => $"9:59:{i}\tHOST:\tText"));
        lines.AddRange(Enumerable.Range(0, 12).Select(i => $"10:00:{i:00}\tHOST:\tText"));

        var parsed = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(parsed);
        Assert.Equal(lines.Count, parsed.Paragraphs.Count);
        Assert.EndsWith("Keep me", parsed.Paragraphs[0].Text);
    }

    [Fact]
    public void EmptyDialogueDoesNotMakeAMixedTranscriptMatch()
    {
        var lines = new List<string>
        {
            "01:00:00\tHOST:\tFirst", "01:00:02\tHOST:\t\u200B",
            "01:00:04\tHOST:\tThird\tcontinued", "01:00:06\tGuest:\tKeep me",
        };

        var parsed = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(parsed);
        Assert.EndsWith("Keep me", parsed.Paragraphs.Last().Text);
    }

    [Fact]
    public void ReadsExplicitEndAfterACueWithInferredEnd()
    {
        var lines = new List<string> { "01:00:00\tHOST:\tFirst", "01:00:02\tGUEST:\tSecond\t01:00:03" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(new[] { "First", "Second" }, parsed.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { "HOST:", "GUEST:" }, parsed.Paragraphs.Select(p => p.Actor));
        Assert.Equal(new double[] { 3_601_999, 3_603_000 }, parsed.Paragraphs.Select(p => p.EndTime.TotalMilliseconds));
    }

    [Theory]
    [InlineData("01:00:00", "01:00:20")]
    [InlineData("1:00:00", "1:00:20")]
    public void KeepsLongExplicitEndBeforeAnotherCue(string start, string end)
    {
        var lines = new List<string> { $"{start}\tHOST:\tFirst\tcontinued\t{end}", "1:00:25\tGUEST:\tSecond", "1:00:28" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(new[] { "First continued", "Second" }, parsed.Paragraphs.Select(p => p.Text));
        Assert.Equal(3_620_000, parsed.Paragraphs[0].EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData("59:59", "1:00:00", "01:00:01")]
    [InlineData("00:59:59", "01:00:00", "01:00:01")]
    public void InfersEndTimesOnBothSidesOfAnExplicitCue(string first, string second, string end)
    {
        var lines = new List<string>
        {
            $"{first}\tHOST:\tFirst", $"{second}\tGUEST:\tSecond\t{end}",
            "01:00:03\tHOST:\tThird", "01:00:05\tGUEST:\tFourth",
        };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(4, parsed.Paragraphs.Count);
        Assert.Equal(new double[] { 3_599_999, 3_601_000, 3_604_999 }, parsed.Paragraphs.Take(3).Select(p => p.EndTime.TotalMilliseconds));
    }

    [Theory]
    [InlineData("01:00:03", "01:00:03")]
    [InlineData("At\t12:30", "At 12:30")]
    [InlineData("At\t00:59:59", "At 00:59:59")]
    [InlineData("At\t01:60:00", "At 01:60:00")]
    public void KeepsDialogueThatResemblesAnEndTime(string dialogue, string expected)
    {
        var lines = new List<string> { "01:00:00\tHOST:\tFirst", $"01:00:02\tGUEST:\t{dialogue}" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(expected, parsed.Paragraphs[1].Text);
    }

    [Fact]
    public void LeavesExplicitEndTimesToUnknown59()
    {
        var lines = new List<string> { "00:00:01\t1:\tHello\t00:00:02", "00:00:05\t2:\tGoodbye\t00:00:06" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<UnknownSubtitle59>(parsed.OriginalFormat);
        Assert.Equal(new double[] { 2000, 6000 }, parsed.Paragraphs.Select(p => p.EndTime.TotalMilliseconds));
    }

    [Theory]
    [InlineData("01:00:00", "01:00:02", "01:00:04", 3_600_000, 3_602_000)]
    [InlineData("59:59", "1:00:00", "1:00:04", 3_599_000, 3_600_000)]
    public void KeepsCompleteCuesBeforeATrailingTimestamp(string first, string second, string last, double start, double nextStart)
    {
        var lines = new List<string> { $"{first}\tHOST:\tFirst", $"{second}\tGUEST:\tSecond", last, "" };
        var parsed = Subtitle.Parse(lines, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(new[] { "First", "Second" }, parsed.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { "HOST:", "GUEST:" }, parsed.Paragraphs.Select(p => p.Actor));
        Assert.Equal(new[] { start, nextStart }, parsed.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
    }

    [Fact]
    public void KeepsSingleCueBeforeATrailingTimestamp()
    {
        var parsed = Subtitle.Parse(new List<string> { "1:00:00\tHOST:\tOnly\tline", "1:00:04" }, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal("Only line", Assert.Single(parsed.Paragraphs).Text);
    }

    [Theory]
    [InlineData("01:00:02")]
    [InlineData("01:00:02\tGuest:\tKeep me")]
    public void TrailingTimestampDoesNotRelaxDetectionForMixedInput(string middle)
    {
        var lines = new List<string> { "01:00:00\tHOST:\tFirst", middle, "01:00:03\tHOST:\tThird", "01:00:04" };

        Assert.False(new NVivoTranscript().IsMine(lines, ""));
    }

    [Theory]
    [InlineData("1:02:03", 3_723_000)]
    [InlineData("01:02:03", 3_723_000)]
    [InlineData("10:02:03", 36_123_000)]
    public void ReadsHourTimestamps(string timestamp, double expectedStart)
    {
        var parsed = Subtitle.Parse(new List<string> { $"{timestamp}\tHOST:\tWelcome" }, ".txt");

        Assert.NotNull(parsed);
        Assert.IsType<NVivoTranscript>(parsed.OriginalFormat);
        Assert.Equal(expectedStart, Assert.Single(parsed.Paragraphs).StartTime.TotalMilliseconds);
    }
}
