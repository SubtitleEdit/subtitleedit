using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared.Bookmarks;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Features.Bookmarks;

/// <summary>
/// A bookmark uses one of six colors, picked with the swatches above the note (rainbow order).
/// </summary>
public class BookmarkEditColorTests
{
    [AvaloniaFact]
    public void Swatches_StartAtTheLinesColor_AndClickPicksAColor()
    {
        var vm = new BookmarkEditViewModel();
        vm.Initialize([new SubtitleLineViewModel { Bookmark = "note", BookmarkColor = 1 }], []);
        var window = new BookmarkEditWindow(vm);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.Equal(1, vm.ColorIndex);
            var swatches = window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Content is Optris.Icons.Avalonia.Icon)
                .ToList();
            Assert.Equal(6, swatches.Count);

            foreach (var swatch in swatches)
            {
                var icon = Assert.IsType<Optris.Icons.Avalonia.Icon>(swatch.Content);
                var presenter = swatch.GetVisualDescendants().OfType<ContentPresenter>().First();
                var color = Assert.IsAssignableFrom<ISolidColorBrush>(icon.Foreground).Color;
                ((IPseudoClasses)swatch.Classes).Set(":pointerover", true);
                var background = Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background).Color;
                Assert.True(UiTheme.GetContrastRatio(color, background) >= 3);
                ((IPseudoClasses)swatch.Classes).Set(":pointerover", false);
            }

            // Rainbow order: red, orange, yellow, green, blue, purple.
            swatches[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(3, vm.ColorIndex);
            swatches[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(2, vm.ColorIndex);
            swatches[5].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(5, vm.ColorIndex);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [Fact]
    public void RemovingTheBookmark_ResetsItsColor()
    {
        var line = new SubtitleLineViewModel { Bookmark = "note", BookmarkColor = 2 };
        line.Bookmark = null;
        Assert.Equal(0, line.BookmarkColor);
    }
}
