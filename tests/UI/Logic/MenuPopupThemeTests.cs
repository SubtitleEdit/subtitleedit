using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

public class MenuPopupThemeTests
{
    [AvaloniaFact]
    public void MenuPopupTracksContextMenuAcrossThemeChanges()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        var savedBackground = appearance.DarkModeBackgroundColor;
        var item = new MenuItem { Header = "File", Items = { new MenuItem { Header = "Open" } } };
        var menu = new Menu { Items = { item } };
        var nested = new MenuItem { Header = "Column", Items = { new MenuItem { Header = "Show" } } };
        var context = new ContextMenu { Items = { nested } };
        var view = new DockPanel { Children = { menu }, ContextMenu = context };
        var window = new Window { Content = view };
        try
        {
            appearance.DarkModeBackgroundColor = "#203040";
            var styles = new Styles();
            EditorChrome.AddWindowStyles(styles);
            view.Styles.Add(styles);
            window.Show();
            foreach (var theme in new[] { UiTheme.ThemeNameDark, UiTheme.ThemeNameMidnightCinema, UiTheme.ThemeNameNord, UiTheme.ThemeNameLight })
            {
                appearance.Theme = theme;
                UiTheme.SetCurrentTheme();
                context.Open(view);
                Dispatcher.UIThread.RunJobs();
                var expected = EditorChrome.Palette.Menu;
                Assert.Equal(expected, Assert.IsAssignableFrom<ISolidColorBrush>(context.Background).Color);
                AssertPopupColor(nested, expected);
                context.Close();
                AssertPopupColor(item, expected);
            }
        }
        finally
        {
            window.Close();
            appearance.DarkModeBackgroundColor = savedBackground;
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    private static void AssertPopupColor(MenuItem item, Color expected)
    {
        item.IsSubMenuOpen = true;
        Dispatcher.UIThread.RunJobs();
        var popup = item.GetTemplateDescendants().OfType<Popup>().Single(p => p.Name == "PART_Popup");
        var border = Assert.IsType<Border>(popup.Child);
        Assert.Equal(expected, Assert.IsAssignableFrom<ISolidColorBrush>(border.Background).Color);
        item.IsSubMenuOpen = false;
    }
}
