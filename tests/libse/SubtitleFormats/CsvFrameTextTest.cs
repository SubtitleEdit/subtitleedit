using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class CsvFrameTextTest
{
    [Theory]
    [InlineData(typeof(Csv4))]
    [InlineData(typeof(Csv5))]
    public void QuotesSurviveExportAndImport(Type type)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("\"Stop!\"", 1000, 2000));
        source.Paragraphs.Add(new Paragraph("She said \"go, now\"." + Environment.NewLine + "Then left.", 3000, 5000));
        source.Paragraphs.Add(new Paragraph("Next", 7000, 9000));

        var lines = format.ToText(source, "test").SplitToLines();
        Assert.EndsWith(",\"\"\"Stop!\"\"\"", lines[0]);
        Assert.EndsWith(",Next", lines[2]);
        Assert.True(format.IsMine(lines, "test.csv"));
        var result = new Subtitle();
        format.LoadSubtitle(result, lines, "test.csv");

        Assert.Equal(source.Paragraphs.Select(p => p.Text), result.Paragraphs.Select(p => p.Text));
        Assert.Equal(5000, result.Paragraphs[1].EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData(typeof(Csv4), "00:00:01:00,00:00:02:00,")]
    [InlineData(typeof(Csv5), "00:00:01.00,00:00:02.00,")]
    public void ReadEscapedQuotesAndLegacyUnquotedDialogue(Type type, string prefix)
    {
        var result = new Subtitle();
        var lines = new List<string> { prefix + "\"He said \"\"wait\"\", please.\"", prefix + "One, two, three" };
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        format.LoadSubtitle(result, lines, "test.csv");

        Assert.Equal(new[] { "He said \"wait\", please.", "One, two, three" }, result.Paragraphs.Select(p => p.Text));
    }

    [Theory]
    [InlineData(typeof(Csv4), "00:00:01:00, 00:00:02:00,")]
    [InlineData(typeof(Csv5), "00:00:01.00, 00:00:02.00,")]
    public void IgnorePaddingOutsideQuotedFieldsOnly(Type type, string prefix)
    {
        var result = new Subtitle();
        var lines = new List<string> { prefix + " \"He said \"\"go\"\".\" ", prefix + "  Plain" };
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        format.LoadSubtitle(result, lines, "test.csv");

        Assert.Equal(new[] { "He said \"go\".", "  Plain" }, result.Paragraphs.Select(p => p.Text));
    }

    [Theory]
    [InlineData(typeof(Csv4))]
    [InlineData(typeof(Csv5))]
    public void AutoDetectionPreservesDialogueQuotes(Type type)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("He said \"yes, please\".", 1000, 3000));

        var result = Subtitle.Parse(format.ToText(subtitle, "test").SplitToLines(), ".csv");

        Assert.Equal("He said \"yes, please\".", Assert.Single(result.Paragraphs).Text);
    }

    [Theory]
    [InlineData(typeof(Csv3))]
    [InlineData(typeof(Csv4))]
    [InlineData(typeof(Csv5))]
    public void AutoDetectionKeepsQuotedMultilineDialogue(Type type)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        var source = new Subtitle();
        var text = "He said \"Stop!\"" + Environment.NewLine + "Then left.";
        source.Paragraphs.Add(new Paragraph(text, 1000, 2000));
        source.Paragraphs.Add(new Paragraph("Next", 3000, 4000));
        var result = Subtitle.Parse(format.ToText(source, "test").SplitToLines(), ".csv");
        Assert.Equal(text, result.Paragraphs[0].Text);
        Assert.Equal("Next", result.Paragraphs[1].Text);
    }

    [Fact]
    public void Csv4DetectsPaddedQuotedDialogueWithCommas()
    {
        var lines = new List<string> { "00:00:01:00, 00:00:02:00, \"Wait, \"\"what\"\"?\" " };
        var format = new Csv4();
        Assert.True(format.IsMine(lines, "test.csv"));
        var result = new Subtitle();
        format.LoadSubtitle(result, lines, "test.csv");
        Assert.Equal("Wait, \"what\"?", Assert.Single(result.Paragraphs).Text);
    }

    [Theory]
    [InlineData(typeof(Csv4))]
    [InlineData(typeof(Csv5))]
    public void TrailingSpacesSurviveEvenInTheLastField(Type type)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Plain  ", 1000, 2000));
        source.Paragraphs.Add(new Paragraph("  Last  ", 3000, 4000));
        var result = new Subtitle();
        format.LoadSubtitle(result, format.ToText(source, "test").SplitToLines(), "test.csv");
        Assert.Equal(source.Paragraphs.Select(p => p.Text), result.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void Csv4StillRejectsExtraColumns()
    {
        Assert.False(new Csv4().IsMine(new List<string> { "00:00:01:00,00:00:02:00,Speaker,Text" }, "test.csv"));
    }
}
