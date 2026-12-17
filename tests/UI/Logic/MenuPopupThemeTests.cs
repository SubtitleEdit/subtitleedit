using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Edit.Find;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

public class MenuPopupThemeTests
{
    [AvaloniaFact]
    public void HighlightedHistoryTextAndRemoveIconUseTheMenuForeground()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        var button = FindWindowParts.MakeHistoryButton(new() { "At the station" },
            new RelayCommand<string>(_ => { }), new RelayCommand<string>(_ => { }), new RelayCommand(() => { }));
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);
        var entry = Assert.IsType<MenuItem>(flyout.Items[0]);
        var row = Assert.IsType<Grid>(entry.Header);
        var window = new Window { Content = button };
        try
        {
            EditorChrome.AddWindowStyles(window.Styles);
            window.Show();
            foreach (var theme in UiTheme.CycleThemeNames)
            {
                appearance.Theme = theme;
                UiTheme.SetCurrentTheme();
                flyout.ShowAt(button);
                Dispatcher.UIThread.RunJobs();
                ((IPseudoClasses)entry.Classes).Set(":pointerover", true);
                var label = row.Children.OfType<TextBlock>().Single();
                var icon = row.GetVisualDescendants().OfType<Optris.Icons.Avalonia.Icon>().Single();
                Assert.Equal(EditorChrome.Palette.OnAccent, Assert.IsAssignableFrom<ISolidColorBrush>(label.Foreground).Color);
                Assert.Equal(EditorChrome.Palette.OnAccent, Assert.IsAssignableFrom<ISolidColorBrush>(icon.Foreground).Color);

                var remove = row.Children.OfType<Button>().Single();
                ((IPseudoClasses)remove.Classes).Set(":pointerover", true);
                var surface = remove.GetTemplateDescendants().OfType<ContentPresenter>().Single().Background;
                Assert.Equal(0, Assert.IsAssignableFrom<ISolidColorBrush>(surface).Color.A);

                ((IPseudoClasses)remove.Classes).Set(":pointerover", false);
                ((IPseudoClasses)entry.Classes).Set(":pointerover", false);
                flyout.Hide();
            }
        }
        finally
        {
            window.Close();
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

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

    [AvaloniaFact]
    public void HighlightedCommandAndShortcutFollowTheMenuFillAcrossThemes()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        var command = EditorChrome.MakeMenuItem("Open", "fa-solid fa-folder-open", null, KeyGesture.Parse("Ctrl+O"));
        var toggle = new MenuItem { Header = "Waveform", ToggleType = MenuItemToggleType.CheckBox, IsChecked = true };
        var context = new ContextMenu { Items = { command, toggle } };
        var view = new DockPanel { ContextMenu = context };
        var window = new Window { Content = view };
        try
        {
            EditorChrome.AddWindowStyles(window.Styles);
            window.Show();
            foreach (var theme in UiTheme.CycleThemeNames)
            {
                appearance.Theme = theme;
                UiTheme.SetCurrentTheme();
                context.Open(view);
                Dispatcher.UIThread.RunJobs();
                ((IPseudoClasses)command.Classes).Set(":pointerover", true);
                var parts = command.GetTemplateDescendants().ToArray();
                var fill = parts.OfType<Border>().Single(b => b.Name == "PART_LayoutRoot").Background;
                var header = parts.OfType<ContentPresenter>().Single(p => p.Name == "PART_HeaderPresenter");
                var shortcut = parts.OfType<TextBlock>().Single(t => t.Name == "PART_InputGestureText");
                var icon = Assert.IsType<Optris.Icons.Avalonia.Icon>(command.Icon);
                var background = Assert.IsAssignableFrom<ISolidColorBrush>(fill).Color;
                foreach (var foreground in new[] { header.Foreground, shortcut.Foreground, icon.Foreground })
                {
                    var color = Assert.IsAssignableFrom<ISolidColorBrush>(foreground).Color;
                    Assert.Equal(EditorChrome.Palette.OnAccent, color);
                    Assert.True(UiTheme.GetContrastRatio(color, background) >= 4.5, theme);
                }

                ((IPseudoClasses)command.Classes).Set(":pointerover", false);
                ((IPseudoClasses)toggle.Classes).Set(":selected", true);
                var check = toggle.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.IsEffectivelyVisible);
                Assert.Equal(EditorChrome.Palette.OnAccent, Assert.IsAssignableFrom<ISolidColorBrush>(check.Fill).Color);
                ((IPseudoClasses)toggle.Classes).Set(":selected", false);
                context.Close();
            }
        }
        finally
        {
            window.Close();
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    [AvaloniaFact]
    public void DisabledDropdownOptionUsesMutedTextAcrossThemes()
    {
        var savedTheme = Se.Settings.Appearance.Theme;
        var option = new ComboBoxItem { Content = "Unavailable", IsEnabled = false };
        var combo = new ComboBox { Items = { "Available", option }, SelectedIndex = 0 };
        var window = new Window { Content = combo };
        try
        {
            window.Show();
            foreach (var theme in UiTheme.CycleThemeNames)
            {
                Se.Settings.Appearance.Theme = theme;
                UiTheme.SetCurrentTheme();
                combo.IsDropDownOpen = true;
                Dispatcher.UIThread.RunJobs();
                var label = option.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Unavailable");
                Assert.Same(EditorChrome.FaintTextBrush, label.Foreground);
                combo.IsDropDownOpen = false;
            }
        }
        finally
        {
            window.Close();
            Se.Settings.Appearance.Theme = savedTheme;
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
