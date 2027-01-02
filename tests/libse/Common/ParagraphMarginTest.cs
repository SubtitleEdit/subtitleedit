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
        var original = new Paragraph("Hi", 0, 1000) { Margin = new Margin("1", "2", "3") };

        var copy = new Paragraph(original);
        Assert.Equal(original.Margin, copy.Margin);

        copy.Margin = copy.Margin.WithVertical("30");
        Assert.Equal(new Margin("1", "2", "30"), copy.Margin);
        Assert.Equal(new Margin("1", "2", "3"), original.Margin);
    }

    [Fact]
    public void WithMethodsChangeOnlyTheirOwnMargin()
    {
        var margin = new Margin("1", "2", "3");

        Assert.Equal(new Margin("10", "2", "3"), margin.WithLeft("10"));
        Assert.Equal(new Margin("1", "20", "3"), margin.WithRight("20"));
        Assert.Equal(new Margin("1", "2", "30"), margin.WithVertical("30"));
        Assert.Equal(new Margin("1", "2"), margin.WithVertical(null));
    }

    [Fact]
    public void EqualityComparesAllMargins()
    {
        var margin = new Margin("1", "2", "3");

        Assert.True(margin == new Margin("1", "2", "3"));
        Assert.Equal(margin.GetHashCode(), new Margin("1", "2", "3").GetHashCode());
        Assert.True(margin != margin.WithLeft("0"));
        Assert.True(margin != margin.WithRight("0"));
        Assert.True(margin != margin.WithVertical("0"));
    }
}
