using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

internal sealed class SubtitleGridTextBlock : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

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
        Math.Min(0, TextLayout.MaxWidth - line.WidthIncludingTrailingWhitespace);
}
