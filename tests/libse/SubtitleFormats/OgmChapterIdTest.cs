using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class OgmChapterIdTest
{
    [Fact]
    public void GroupedNamesFollowTheirNumbersInTimestampOrder()
    {
        var result = new Subtitle();
        var format = new OgmChapters();
        var lines = new List<string>
        {
            "CHAPTER02=00:00:01.125",
            "CHAPTER17=00:00:03,750",
            "CHAPTER17NAME=A=B",
            "CHAPTER02NAME=Start",
        };

        format.LoadSubtitle(result, lines, "test.txt");

        Assert.Equal(new[] { "Start", "A=B" }, result.Paragraphs.Select(p => p.Text));
        Assert.Equal(1125, result.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(3750, result.Paragraphs[1].StartTime.TotalMilliseconds);
        Assert.True(format.IsMine(lines, "test.txt"));
    }

    [Fact]
    public void NamesBeforeTimesWorkAndOrphansDoNotOverwriteTheLastChapter()
    {
        var lines = new List<string>
        {
            "CHAPTER06NAME=Credits",
            "CHAPTER06=00:01:00.000",
            "CHAPTER07=00:01:20.000",
            "CHAPTER07NAME=Trailer",
            "CHAPTER08NAME=Other",
        };
        var result = new Subtitle();
        new OgmChapters().LoadSubtitle(result, lines, "test.txt");

        Assert.Equal(new[] { "Credits", "Trailer" }, result.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void NumbersCanHaveDifferentZeroPadding()
    {
        var result = new Subtitle();
        new OgmChapters().LoadSubtitle(result, new List<string>
        {
            "CHAPTER01=00:00:00.000", "CHAPTER1NAME=Intro",
            "CHAPTER2=00:00:30.000", "CHAPTER0002NAME=Scene",
        }, "test.txt");

        Assert.Equal(new[] { "Intro", "Scene" }, result.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void RepeatedChapterNumbersKeepTheirOwnTitles()
    {
        var result = new Subtitle();
        new OgmChapters().LoadSubtitle(result, new List<string>
        {
            "CHAPTER01=00:00:00.000", "CHAPTER01NAME=Intro",
            "CHAPTER01=00:00:30.000", "CHAPTER01NAME=Credits",
        }, "test.txt");

        Assert.Equal(new[] { "Intro", "Credits" }, result.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void UnmatchedNameDoesNotHideTheOnlyChapter()
    {
        var lines = new List<string>
        {
            "CHAPTER01=00:00:00.000", "CHAPTER01NAME=Intro", "CHAPTER02NAME=Orphan",
        };
        var format = new OgmChapters();
        Assert.True(format.IsMine(lines, "test.txt"));
        var result = new Subtitle();
        format.LoadSubtitle(result, lines, "test.txt");

        Assert.Equal("Intro", Assert.Single(result.Paragraphs).Text);
    }

    [Fact]
    public void EmptyNameFromExportKeepsTheTimestamp()
    {
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph(string.Empty, 3000, 6000));
        var format = new OgmChapters();
        var lines = format.ToText(source, "test").SplitToLines();

        Assert.True(format.IsMine(lines, "test.txt"));
        var result = new Subtitle();
        format.LoadSubtitle(result, lines, "test.txt");
        Assert.Equal(3000, Assert.Single(result.Paragraphs).StartTime.TotalMilliseconds);
    }
}
