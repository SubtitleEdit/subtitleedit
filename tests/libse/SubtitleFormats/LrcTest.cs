using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class LrcTest
{
    [Theory]
    [InlineData(typeof(Lrc))]
    [InlineData(typeof(LrcNoEndTime))]
    [InlineData(typeof(Lrc3DigitsMs))]
    public void DetectsSingleCueWithExportedEditorTag(Type type)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Doors open", 1250, 2500));

        var text = format.ToText(source, "Demo");
        var parsed = Subtitle.Parse(text.SplitToLines(), ".lrc");

        Assert.NotNull(parsed);
        Assert.Equal(type, parsed.OriginalFormat.GetType());
        Assert.Contains("[re:", parsed.Header);
        var cue = Assert.Single(parsed.Paragraphs);
        Assert.Equal("Doors open", cue.Text);
        Assert.Equal(1250, cue.StartTime.TotalMilliseconds);
        Assert.Equal(text, format.ToText(parsed, "Demo"));
    }

    [Theory]
    [InlineData(typeof(Lrc))]
    [InlineData(typeof(Lrc3DigitsMs))]
    [InlineData(typeof(LrcNoEndTime))]
    public void DetectsSingleCharacterLyrics(Type type)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("你", 6001000, 6002000));
        source.Paragraphs.Add(new Paragraph("好", 6002300, 6004000));
        var parsed = Subtitle.Parse(format.ToText(source, "").SplitToLines(), ".lrc");
        Assert.NotNull(parsed);
        Assert.Equal(type, parsed.OriginalFormat.GetType());
        Assert.Equal(new[] { "你", "好" }, parsed.Paragraphs.Select(p => p.Text));
        Assert.Equal(6002300, parsed.Paragraphs[1].StartTime.TotalMilliseconds);
    }

    [Fact]
    public void SingleDigitLyricsAreNotTwoDigitPrefixes()
    {
        var parsed = Subtitle.Parse("[00:01.00]1\n[00:02.00]2\n[00:03.00]3".SplitToLines(), ".lrc");
        Assert.NotNull(parsed);
        Assert.IsType<Lrc>(parsed.OriginalFormat);
        Assert.Equal(new[] { "1", "2", "3" }, parsed.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void TimeCodeRoundingLrc()
    {
        const string input = @"1
00:00:59,999 --> 00:01:02,080
I wasn't in love with him.

2
00:01:02,600 --> 00:01:03,850
I know everyone thought IRT was.";
        var srt = new SubRip();
        var lrc = new Lrc();
        var subtitle = new Subtitle();
        srt.LoadSubtitle(subtitle, new List<string>(input.SplitToLines()), null);
        var text = subtitle.ToText(lrc);

        Assert.Contains("[01:00.00]I wasn't in love with him.", text);
    }

    [Fact]
    public void LoadText()
    {
        const string input = @"﻿[00:23.02]Lyric 01
[00:25.61]Lyric 02
[00:30.24]
[00:34.07]Lyric 03
[00:40.02]
[00:43.75]Lyric 04
[00:49.45]";
        var lrc = new Lrc();
        var subtitle = new Subtitle();
        lrc.LoadSubtitle(subtitle, new List<string>(input.SplitToLines()), null);
        Assert.Equal(4, subtitle.Paragraphs.Count);
        Assert.Equal("Lyric 01", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void HeaderFromFileIsWrittenUnchanged()
    {
        const string input = @"[ti:Title1]
[ar:Artist1]
[al:]
[re:Other Editor]

[00:14.95]Lyric 01
[00:19.73]Lyric 02
[00:24.58]";
        foreach (var format in new SubtitleFormat[] { new Lrc(), new LrcNoEndTime(), new Lrc3DigitsMs() })
        {
            var lines = format is Lrc3DigitsMs ? input.Replace(".95]", ".950]").Replace(".73]", ".730]").Replace(".58]", ".580]") : input;
            var subtitle = new Subtitle();
            format.LoadSubtitle(subtitle, new List<string>(lines.SplitToLines()), null);
            Assert.Equal(2, subtitle.Paragraphs.Count);
            var text = subtitle.ToText(format);

            Assert.StartsWith("[ti:Title1]" + Environment.NewLine +
                              "[ar:Artist1]" + Environment.NewLine +
                              "[al:]" + Environment.NewLine +
                              "[re:Other Editor]" + Environment.NewLine +
                              Environment.NewLine + "[00:14.", text);
            Assert.DoesNotContain("[ve:", text);
        }
    }

    [Fact]
    public void DefaultHeaderWhenNoLrcTags()
    {
        const string input = @"1
00:00:01,000 --> 00:00:02,000
Hello";
        var subtitle = new Subtitle();
        new SubRip().LoadSubtitle(subtitle, new List<string>(input.SplitToLines()), null);
        subtitle.Header = "[Script Info]" + Environment.NewLine + "Title: x";
        var text = new Lrc().ToText(subtitle, "My song");

        Assert.StartsWith("[ti:My song]" + Environment.NewLine + "[re: Subtitle Edit]" + Environment.NewLine + "[ve: ", text);
        Assert.DoesNotContain("Script Info", text);
    }

    [Theory]
    [InlineData(typeof(Lrc))]
    [InlineData(typeof(Lrc3DigitsMs))]
    [InlineData(typeof(LrcNoEndTime))]
    public void TimesPast99MinutesSurviveSaveAndReload(Type formatType)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Any questions so far?", 5_998_200, 6_000_900));
        subtitle.Paragraphs.Add(new Paragraph("Let us start the second part.", 6_003_460, 6_007_000));
        subtitle.Paragraphs.Add(new Paragraph("Thank you for coming.", 7_323_460, 7_326_000));

        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, new List<string>(subtitle.ToText(format).SplitToLines()), null);

        Assert.Equal(subtitle.Paragraphs.Select(p => p.Text), reloaded.Paragraphs.Select(p => p.Text));
        Assert.Equal(subtitle.Paragraphs.Select(p => p.StartTime.TotalMilliseconds), reloaded.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
    }

    [Theory]
    [InlineData(typeof(Lrc), "[99:00.00][101:00.00]Chorus", 5_940_000, 6_060_000)]
    [InlineData(typeof(LrcNoEndTime), "[99:00.00][101:00.00]Chorus", 5_940_000, 6_060_000)]
    [InlineData(typeof(Lrc3DigitsMs), "[99:00.000][101:00.000]Chorus", 5_940_000, 6_060_000)]
    [InlineData(typeof(Lrc), "[1:00.00][2:00.00]Chorus", 60_000, 120_000)]
    [InlineData(typeof(LrcNoEndTime), "[1:00.00][2:00.00]Chorus", 60_000, 120_000)]
    [InlineData(typeof(Lrc3DigitsMs), "[1:00.000][2:00.000]Chorus", 60_000, 120_000)]
    public void SeveralTimeCodesOnOneLine(Type formatType, string line, double first, double second)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, new List<string> { line }, null);

        Assert.Equal(new[] { "Chorus", "Chorus" }, subtitle.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { first, second }, subtitle.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
    }

    [Theory]
    [InlineData(typeof(Lrc), "[1:07.89]]Lyrics")]
    [InlineData(typeof(LrcNoEndTime), "[1:07.89]]Lyrics")]
    [InlineData(typeof(Lrc3DigitsMs), "[1:07.890]]Lyrics")]
    public void PreservesClosingBracketAtStartOfLyrics(Type formatType, string line)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, new List<string> { line }, null);

        Assert.Equal("]Lyrics", Assert.Single(subtitle.Paragraphs).Text);
    }

    [Theory]
    [InlineData(typeof(Lrc), "[1:00.00][99:00.00][101:00.00]Chorus")]
    [InlineData(typeof(LrcNoEndTime), "[1:00.00][99:00.00][101:00.00]Chorus")]
    [InlineData(typeof(Lrc3DigitsMs), "[1:00.000][99:00.000][101:00.000]Chorus")]
    public void ThreeMixedWidthTimeCodesShareLyrics(Type formatType, string line)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, new List<string> { line }, null);

        Assert.Equal(new[] { 60_000d, 5_940_000d, 6_060_000d }, subtitle.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
        Assert.All(subtitle.Paragraphs, p => Assert.Equal("Chorus", p.Text));
    }

    [Fact]
    public void OneDigitMinutesAreDetectedAndLoaded()
    {
        var lines = new List<string> { "[1:07.89]Slow heart, dark weight", "[1:10.77]Down love, black canvas" };

        Assert.IsType<Lrc>(SubtitleFormat.AllSubtitleFormats.First(f => f.IsMine(lines, "song.lrc")));

        foreach (var format in new SubtitleFormat[] { new Lrc(), new LrcNoEndTime() })
        {
            var subtitle = new Subtitle();
            format.LoadSubtitle(subtitle, lines, null);

            Assert.Equal(new[] { "Slow heart, dark weight", "Down love, black canvas" }, subtitle.Paragraphs.Select(p => p.Text));
            Assert.Equal(new[] { 67_890d, 70_770d }, subtitle.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
        }
    }
}
