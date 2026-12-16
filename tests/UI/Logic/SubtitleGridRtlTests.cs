using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Options.Settings;

namespace UITests.Logic;

public class SubtitleGridRtlTests
{
    [AvaloniaTheory]
    [InlineData(SubtitleGridTextDisplayMode.Clip)]
    [InlineData(SubtitleGridTextDisplayMode.Wrap)]
    public void ArabicLineStartsRemainVisibleAfterResize(SubtitleGridTextDisplayMode mode)
    {
        var block = new SubtitleGridTextBlock
        {
            FontSize = 21,
            FlowDirection = FlowDirection.RightToLeft,
            TextAlignment = TextAlignment.Start,
        };
        block.Inlines!.Add(new Run("كان عليّ أن أطلب رسم صورتي كل 10 سنوات حتى أبلغ السبعين،\nكان المطلوب أن تُرسم لي لوحة كل عشر سنين حتى سن السبعين،"));
        SubtitleGridTextDisplayModeDisplay.ApplyTo(block, mode);

        foreach (var width in new[] { 140, 210, 307, 900 })
        {
            block.Measure(new Size(width, 1000));
            block.Arrange(new Rect(0, 0, width, 1000));
            var layout = block.TextLayout;
            foreach (var line in layout.TextLines)
            {
                var right = line.Start + line.WidthIncludingTrailingWhitespace + block.GetLineOffset(line);
                Assert.Equal(layout.MaxWidth, right, 3);
            }
        }
    }
}
