using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class AssaSourceSyntaxHighlightingTests
{
    [Theory]
    [InlineData("Dialogue:  12  ,0:00:01.00,0:00:02.00,Default,,0,0,0,,Hi, there")]
    [InlineData("comment :\t12")]
    public void HighlightsOnlyTheTrimmedLayerAndKeywordApartFromTimecodes(string line)
    {
        var spans = SourceSyntaxTokenizer.Tokenize(line, new AssaSourceSyntaxHighlighting());
        Assert.Equal(line.IndexOf(':') + 1, spans[0].Length);
        Assert.Equal(line.IndexOf("12", StringComparison.Ordinal), spans[1].Start);
        Assert.Equal(2, spans[1].Length);
        Assert.Equal(line.Contains(',') ? 4 : 2, spans.Count);
        Assert.All(spans.Skip(2), span => Assert.True(span.Bold && span.DefaultFont));
    }

    [Theory]
    [InlineData("Dialogue: ,12,Text")]
    [InlineData("Comment: invalid,12,Text")]
    public void DoesNotUseLaterFieldsAsLayer(string line)
    {
        var spans = SourceSyntaxTokenizer.Tokenize(line, new AssaSourceSyntaxHighlighting());
        Assert.Equal(0, Assert.Single(spans).Start);
    }
}
