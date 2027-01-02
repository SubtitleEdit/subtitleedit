using Nikse.SubtitleEdit.Core.Common;

namespace LibSETests.Common;

public class ParagraphMarginTest
{
    [Fact]
    public void NewParagraphHasUnsetMargins()
    {
        var p = new Paragraph();

        Assert.Null(p.Margin.Left);
        Assert.Null(p.Margin.Right);
        Assert.Null(p.Margin.Vertical);
    }

    [Fact]
    public void CopyHasItsOwnMargins()
    {
        var original = new Paragraph("Hi", 0, 1000) { Margin = { Left = "1", Right = "2", Vertical = "3" } };

        var copy = new Paragraph(original);
        Assert.Equal("1", copy.Margin.Left);
        Assert.Equal("2", copy.Margin.Right);
        Assert.Equal("3", copy.Margin.Vertical);

        copy.Margin.Left = "10";
        copy.Margin.Right = "20";
        copy.Margin.Vertical = "30";
        Assert.Equal("1", original.Margin.Left);
        Assert.Equal("2", original.Margin.Right);
        Assert.Equal("3", original.Margin.Vertical);
    }
}
