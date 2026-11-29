using Nikse.SubtitleEdit.Core.Common;
using SeConv.Core;
using Xunit;

namespace SeConvTests.Core;

public class RemoveUnicodeControlCharsTest
{
    private static Subtitle MakeSubtitle(string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 0, 1500));
        return subtitle;
    }

    [Fact]
    public void RemovesRightToLeftMark()
    {
        var subtitle = MakeSubtitle("‏שלום עולם.‏");

        LibSEIntegration.ApplyOperations(subtitle, new List<string> { "RemoveUnicodeControlChars" });

        Assert.Equal("שלום עולם.", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void RemovesEmbeddingAndOverrideMarks()
    {
        var subtitle = MakeSubtitle("‫מה?‬ ‎‭abc‬‮");

        LibSEIntegration.ApplyOperations(subtitle, new List<string> { "RemoveUnicodeControlChars" });

        Assert.Equal("מה? abc", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void NoBreakSpaceBecomesSpace()
    {
        var subtitle = MakeSubtitle("Hello world");

        LibSEIntegration.ApplyOperations(subtitle, new List<string> { "RemoveUnicodeControlChars" });

        Assert.Equal("Hello world", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void KeepsLineBreaks()
    {
        var subtitle = MakeSubtitle("‏שורה אחת" + Environment.NewLine + "‏שורה שתיים");

        LibSEIntegration.ApplyOperations(subtitle, new List<string> { "RemoveUnicodeControlChars" });

        Assert.Equal("שורה אחת" + Environment.NewLine + "שורה שתיים", subtitle.Paragraphs[0].Text);
    }
}
