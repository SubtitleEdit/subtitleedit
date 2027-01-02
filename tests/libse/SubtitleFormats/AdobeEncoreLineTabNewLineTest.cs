using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class AdobeEncoreLineTabNewLineTest
{
    [Theory]
    [InlineData("First", "First")]
    [InlineData("First\nSecond", "First\nSecond")]
    [InlineData("First\nSecond\nThird", "First Second Third")]
    public void ExportRebalancesOnlyCuesWithMoreThanTwoLines(string text, string expected)
    {
        var settings = Configuration.Settings.General;
        var oldMaximumLength = settings.SubtitleLineMaximumLength;
        var oldMergeLength = settings.MergeLinesShorterThan;
        try
        {
            settings.SubtitleLineMaximumLength = 42;
            settings.MergeLinesShorterThan = 30;
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph(text.Replace("\n", Environment.NewLine), 1000, 3000));
            var format = new AdobeEncoreLineTabNewLine();

            var output = format.ToText(subtitle, "title");
            var reloaded = new Subtitle();
            format.LoadSubtitle(reloaded, output.SplitToLines(), "test.txt");

            var paragraph = Assert.Single(reloaded.Paragraphs);
            Assert.Equal(expected.Replace("\n", Environment.NewLine), paragraph.Text);
            Assert.Equal(1000, paragraph.StartTime.TotalMilliseconds);
            Assert.Equal(3000, paragraph.EndTime.TotalMilliseconds);
        }
        finally
        {
            settings.SubtitleLineMaximumLength = oldMaximumLength;
            settings.MergeLinesShorterThan = oldMergeLength;
        }
    }

    [Fact]
    public void MultilineItalicsRoundTripAcrossCues()
    {
        var subtitle = new Subtitle();
        var first = "<i>First" + Environment.NewLine + "Second</i>";
        var last = "Third" + Environment.NewLine + "<i>Fourth</i>";
        subtitle.Paragraphs.Add(new Paragraph(first, 1000, 3000));
        subtitle.Paragraphs.Add(new Paragraph(last, 4000, 6000));
        var format = new AdobeEncoreLineTabNewLine();

        var output = format.ToText(subtitle, "test");
        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, output.SplitToLines(), "test.txt");

        Assert.Equal(new[] { first, last }, reloaded.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void ItalicMarkersDoNotConsumeTheContinuationLimit()
    {
        var text = new string('a', 188) + "<i>word</i>" + Environment.NewLine + "Second";
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 1000, 3000));
        var format = new AdobeEncoreLineTabNewLine();

        var output = format.ToText(subtitle, "test");
        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, output.SplitToLines(), "test.txt");

        Assert.Equal(text, Assert.Single(reloaded.Paragraphs).Text);
    }

    [Fact]
    public void ContinuationLimitStillCountsMarkersOnLaterLines()
    {
        var first = new string('a', 182);
        var lines = new List<string>
        {
            "0001 00:00:01:00 00:00:03:00\t" + first,
            "\t\t\t\t@Italic@b@Italic@",
            "\t\t\t\tBeyond the limit"
        };
        var subtitle = new Subtitle();

        new AdobeEncoreLineTabNewLine().LoadSubtitle(subtitle, lines, "test.txt");

        Assert.Equal(first + Environment.NewLine + "<i>b</i>", Assert.Single(subtitle.Paragraphs).Text);
    }

    [Fact]
    public void MarkerOnlyFirstLineKeepsTheLastContinuation()
    {
        var lines = new List<string>
        {
            "0001 00:00:01:00 00:00:03:00\t@Italic@",
            "\t\t\t\t" + new string('a', 191) + "@Italic@",
            "\t\t\t\tTail"
        };
        var subtitle = new Subtitle();

        new AdobeEncoreLineTabNewLine().LoadSubtitle(subtitle, lines, "test.txt");

        var text = Assert.Single(subtitle.Paragraphs).Text;
        Assert.Equal("<i>" + Environment.NewLine + new string('a', 191) + "</i>" + Environment.NewLine + "Tail", text);
    }

    [Theory]
    [InlineData("@Italic@Third", "<i>Third</i>")]
    [InlineData("Third@Italic@", "Third")]
    public void UnmatchedContinuationMarkerPreservesEarlierSpans(string continuation, string expected)
    {
        var lines = new List<string>
        {
            "0001 00:00:01:00 00:00:03:00\t@Italic@One@Italic@ and @Italic@Two@Italic@",
            "\t\t\t\t" + continuation
        };
        var subtitle = new Subtitle();

        new AdobeEncoreLineTabNewLine().LoadSubtitle(subtitle, lines, "test.txt");

        Assert.Equal("<i>One</i> and <i>Two</i>" + Environment.NewLine + expected, Assert.Single(subtitle.Paragraphs).Text);
    }

    [Theory]
    [InlineData("@Italic@One", "Two", "<i>One</i>\nTwo")]
    [InlineData("One", "@Italic@", "One")]
    public void UnmatchedMarkerStaysOnItsOwnLine(string first, string second, string expected)
    {
        var lines = new List<string>
        {
            "0001 00:00:01:00 00:00:03:00\t" + first,
            "\t\t\t\t" + second
        };
        var subtitle = new Subtitle();

        new AdobeEncoreLineTabNewLine().LoadSubtitle(subtitle, lines, "test.txt");

        Assert.Equal(expected.Replace("\n", Environment.NewLine), Assert.Single(subtitle.Paragraphs).Text);
    }

    [Fact]
    public void BalancedSpansOnTheFirstLineStayIntact()
    {
        var lines = new List<string>
        {
            "0001 00:00:01:00 00:00:03:00\t@Italic@Note: one@Italic@ and @Italic@two@Italic@",
            "\t\t\t\tplain"
        };
        var subtitle = new Subtitle();

        new AdobeEncoreLineTabNewLine().LoadSubtitle(subtitle, lines, "test.txt");

        Assert.Equal("<i>Note: one</i> and <i>two</i>" + Environment.NewLine + "plain", Assert.Single(subtitle.Paragraphs).Text);
    }
}
