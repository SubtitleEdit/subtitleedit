using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Nikse.SubtitleEdit.Controls;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

internal sealed class SubtitleGridTextBlock : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    private SubtitleParagraph? _paragraph;

    protected override TextLayout CreateTextLayout(string? text)
    {
        if (FlowDirection != FlowDirection.RightToLeft || _textRuns == null ||
            !_textRuns.Any(run => run is TextEndOfLine || run.Text.Span.ContainsAny('\r', '\n')))
        {
            _paragraph = null;
            return base.CreateTextLayout(text);
        }

        var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch, FontVariations);
        var defaults = new GenericTextRunProperties(typeface, FontSize, TextDecorations, Foreground, fontFeatures: FontFeatures);
        _paragraph = new SubtitleParagraph(new InlinesTextSource(_textRuns), defaults,
            IsMeasureValid ? TextAlignment : TextAlignment.Left, TextWrapping, LineHeight, LetterSpacing);
        var size = GetMaxSizeFromConstraint();
        return new TextLayout(_paragraph, _paragraph, TextTrimming, size.Width, size.Height, MaxLines);
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        if (FlowDirection != FlowDirection.RightToLeft || TextAlignment != TextAlignment.Start ||
            TextTrimming != TextTrimming.None)
        {
            base.RenderTextLayout(context, origin);
            return;
        }

        var y = origin.Y;
        foreach (var line in TextLayout.TextLines)
        {
            line.Draw(context, new Point(origin.X + GetLineOffset(line), y));
            y += line.Height;
        }
    }

    // Avalonia clamps the line start to zero, even when right alignment requires
    // a negative offset. Wrapped lines can also overflow due to trailing spaces.
    internal double GetLineOffset(TextLine line) =>
        line.WidthIncludingTrailingWhitespace <= TextLayout.MaxWidth || _paragraph?.IsLeftToRight(line.FirstTextSourceIndex) == true
            ? 0
            : TextLayout.MaxWidth - line.WidthIncludingTrailingWhitespace;
}
