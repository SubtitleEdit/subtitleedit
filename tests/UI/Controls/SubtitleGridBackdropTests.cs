using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Controls;

public class SubtitleGridBackdropTests
{
    [AvaloniaFact]
    public void EmptyGridFollowsTheThemeAndClearsArtWhileEditing()
    {
        var appearance = Se.Settings.Appearance;
        var saved = appearance.Theme;
        try
        {
            var grid = TableViewExtras.MakeTableView();
            SubtitleGridBackdrop.Attach(grid);
            var images = new HashSet<IImageBrushSource>();
            foreach (var theme in UiTheme.CycleThemeNames)
            {
                appearance.Theme = theme;
                SubtitleGridBackdrop.Refresh(grid);
                var art = Assert.IsType<ImageBrush>(grid.Background);
                Assert.NotNull(art.Source);
                Assert.True(images.Add(art.Source));
                Assert.InRange(art.Opacity, 0.01, 0.3);
                grid.Items.Add("Subtitle");
                Assert.Same(Brushes.Transparent, grid.Background);
                grid.Items.Clear();
                Assert.Same(art, grid.Background);
            }

            appearance.Theme = UiTheme.ThemeNameSystem;
            SubtitleGridBackdrop.Refresh(grid);
            Assert.Contains(Assert.IsType<ImageBrush>(grid.Background).Source!, images);
        }
        finally
        {
            appearance.Theme = saved;
        }
    }
}
