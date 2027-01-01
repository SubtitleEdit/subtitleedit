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
    [InlineData(true)]
    [InlineData(false)]
    public void BilingualGridKeepsEnglishAtTheLeftEdge(bool englishFirst)
    {
        var block = new SubtitleGridTextBlock { FontSize = 21, FlowDirection = FlowDirection.RightToLeft };
        block.Inlines!.Add(new Run(englishFirst ? "Hello, world!" : "سلام"));
        block.Inlines.Add(new LineBreak());
        block.Inlines.Add(new Run(englishFirst ? "سلام" : "Hello, world!"));
        foreach (var width in new[] { 400, 60 })
        {
            block.Measure(new Size(width, 300));
            block.Arrange(new Rect(0, 0, width, 300));
            var lines = block.TextLayout.TextLines;
            Assert.Equal(2, lines.Count);
            var english = lines[englishFirst ? 0 : 1];
            var persian = lines[englishFirst ? 1 : 0];
            Assert.Equal(0, english.Start + block.GetLineOffset(english));
            Assert.Equal(width, persian.Start + persian.WidthIncludingTrailingWhitespace + block.GetLineOffset(persian), 3);
        }
    }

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
