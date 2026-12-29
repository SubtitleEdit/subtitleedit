using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class TsvTextTest
{
    [Theory]
    [InlineData(typeof(Tsv1))]
    [InlineData(typeof(Tsv2))]
    public void ExportPreservesDialogueQuotes(Type type)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(type)!;
        var source = new Subtitle();
        var texts = new[] { "\"Hello,\" she said.", "He said \"Hi\"", "\"Goodbye\"", "Two \"\" quotes", "\"" };
        foreach (var text in texts)
        {
            source.Paragraphs.Add(new Paragraph(text, 1000, 3000));
        }
        source.Renumber();

        var loaded = Subtitle.Parse(format.ToText(source, "").SplitToLines(), ".tsv");
        Assert.Equal(texts, loaded.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void NumberedInputKeepsTabsAndEmptyTextInTheLastColumn()
    {
        var lines = new List<string>
        {
            "1\t1000\t2000\tFirst\tsecond",
            "2\t3000\t4000\t",
            "3\t5000\t6000\t\"Last\tline\""
        };
        var loaded = Subtitle.Parse(lines, ".tsv");
        Assert.IsType<Tsv1>(loaded.OriginalFormat);
        Assert.Equal(new[] { "First\tsecond", "", "Last\tline" }, loaded.Paragraphs.Select(p => p.Text));
        Assert.Equal(6000, loaded.Paragraphs[2].EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\u2028")]
    public void ExportKeepsEachCueOnOneRowAndPreservesTheLastField(string lineBreak)
    {
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Left\tRight" + lineBreak + "Bottom", 1000, 2000));
        source.Paragraphs.Add(new Paragraph("Next", 3000, 4000));
        source.Paragraphs.Add(new Paragraph("", 5000, 6000));
        source.Renumber();

        foreach (SubtitleFormat format in new SubtitleFormat[] { new Tsv1(), new Tsv2() })
        {
            var lines = format.ToText(source, "Test").SplitToLines();
            Assert.Equal(4, lines.Count);
            Assert.All(lines, line => Assert.Equal(format is Tsv1 ? 4 : 3, line.Split('\t').Length));
            Assert.EndsWith("\t", lines.Last());

            var loaded = Subtitle.Parse(lines, ".tsv");
            Assert.Equal(format.GetType(), loaded.OriginalFormat.GetType());
            Assert.Equal(new[] { "Left Right Bottom", "Next", "" }, loaded.Paragraphs.Select(p => p.Text));
            Assert.Equal(3000, loaded.Paragraphs[1].StartTime.TotalMilliseconds);
            Assert.Equal(6000, loaded.Paragraphs[2].EndTime.TotalMilliseconds);
        }
    }
}
