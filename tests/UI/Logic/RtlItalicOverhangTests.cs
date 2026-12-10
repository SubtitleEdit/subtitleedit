using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

/// <summary>
/// Italic right to left text in the subtitle grid lost the top of its first glyph (a leading
/// alef in Persian) to the text block's clip: the synthetic slant sticks out past the right
/// edge, where right to left lines start (#17531).
/// </summary>
public class RtlItalicOverhangTests
{
    private static TextBlock MakeTextBlock(FlowDirection flowDirection, params Inline[] inlines)
    {
        var textBlock = new TextBlock { FontSize = 20, FlowDirection = flowDirection };
        textBlock.Inlines = new InlineCollection();
        textBlock.Inlines.AddRange(inlines);
        RtlItalicOverhang.Attach(textBlock);
        return textBlock;
    }

    [AvaloniaFact]
    public void RightToLeftItalic_GetsPaddingOnTheRight()
    {
        var textBlock = MakeTextBlock(FlowDirection.RightToLeft, new Run("از خیلی لحاظ،") { FontStyle = FontStyle.Italic });

        Assert.Equal(new Thickness(0, 0, 5, 0), textBlock.Padding);
    }

    [AvaloniaFact]
    public void RightToLeftItalicInsideSpan_GetsPadding()
    {
        var span = new Span();
        span.Inlines.Add(new Run("از") { FontStyle = FontStyle.Italic });
        var textBlock = MakeTextBlock(FlowDirection.RightToLeft, new Run("خیلی "), span);

        Assert.True(textBlock.Padding.Right > 0);
    }

    [AvaloniaFact]
    public void RightToLeftUpright_KeepsNoPadding()
    {
        var textBlock = MakeTextBlock(FlowDirection.RightToLeft, new Run("از خیلی لحاظ،"));

        Assert.Equal(default, textBlock.Padding);
    }

    [AvaloniaFact]
    public void LeftToRightItalic_KeepsNoPadding()
    {
        var textBlock = MakeTextBlock(FlowDirection.LeftToRight, new Run("Italic") { FontStyle = FontStyle.Italic });

        Assert.Equal(default, textBlock.Padding);
    }

    // Grid cells are recycled: the same text block shows one line after another.
    [AvaloniaFact]
    public void FollowsNewInlinesAndDirection()
    {
        var textBlock = MakeTextBlock(FlowDirection.RightToLeft, new Run("از"));
        Assert.Equal(default, textBlock.Padding);

        var italic = new InlineCollection { new Run("از") { FontStyle = FontStyle.Italic } };
        textBlock.Inlines = italic;
        Assert.True(textBlock.Padding.Right > 0);

        textBlock.FlowDirection = FlowDirection.LeftToRight;
        Assert.Equal(default, textBlock.Padding);
    }

    // Centered grid text: padding on one side only moved the whole line off center.
    [AvaloniaFact]
    public void CenteredRightToLeftItalic_GetsPaddingOnBothSides()
    {
        var textBlock = MakeTextBlock(FlowDirection.RightToLeft, new Run("از خیلی لحاظ،") { FontStyle = FontStyle.Italic });
        textBlock.TextAlignment = TextAlignment.Center;

        Assert.Equal(new Thickness(5, 0, 5, 0), textBlock.Padding);

        textBlock.TextAlignment = TextAlignment.Right;
        Assert.Equal(new Thickness(0, 0, 5, 0), textBlock.Padding);
    }
}
