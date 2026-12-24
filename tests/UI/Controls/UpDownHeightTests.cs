using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Controls;

namespace UITests.Controls;

public class UpDownHeightTests
{
    [AvaloniaFact]
    public void CompactPositionIsShorterAndEditorTimeAndDurationStayAligned()
    {
        var position = new TimeCodeUpDown { IsCompact = true, Height = 26 };
        var time = new TimeCodeUpDown { IsCompact = true, Height = 28 };
        var duration = new SecondsUpDown { IsCompact = true, Height = 28 };
        var window = new Window
        {
            Width = 300,
            Height = 200,
            Content = new StackPanel { Children = { position, time, duration } },
        };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(time.Bounds.Height, duration.Bounds.Height);
            Assert.True(position.Bounds.Height < time.Bounds.Height,
                $"Position {position.Bounds.Height}, time {time.Bounds.Height}, duration {duration.Bounds.Height}");

            foreach (var control in new Control[] { position, time, duration })
            {
                var spinner = control.GetVisualDescendants().OfType<ButtonSpinner>().Single();
                var arrows = spinner.GetVisualDescendants().OfType<RepeatButton>()
                    .Where(b => b.Name is "PART_IncreaseButton" or "PART_DecreaseButton").ToArray();
                Assert.Equal(2, arrows.Length);
                Assert.All(arrows, arrow =>
                {
                    Assert.True(arrow.Bounds.Height > 0);
                    var top = arrow.TranslatePoint(default, spinner)!.Value.Y;
                    var bottom = arrow.TranslatePoint(new Point(0, arrow.Bounds.Height), spinner)!.Value.Y;
                    Assert.InRange(top, 0, spinner.Bounds.Height);
                    Assert.InRange(bottom, top, spinner.Bounds.Height);
                });
                Assert.True(arrows.Sum(a => a.Bounds.Height) <= spinner.Bounds.Height);
            }
        }
        finally
        {
            window.Close();
        }
    }
}
