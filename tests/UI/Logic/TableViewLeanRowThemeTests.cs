using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

/// <summary>
/// The app-wide TableViewRow theme (<see cref="UiUtil.ApplyFluent2TableViewTheme"/>) replaces
/// Fluent 2's eight-visual row template with a lean one for grid performance. Selected rows are
/// filled with the accent list brush (full-row selection, as under Fluent 1), there are no template
/// row lines (SE draws grid lines on the cells), and the row's own Background (alternating-row
/// tint) reaches the row border.
/// </summary>
public class TableViewLeanRowThemeTests : IDisposable
{
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }
    }

    private sealed record Item(string Text)
    {
        public bool Apply { get; set; }
    }

    private (Window Window, TableView Grid) ShowGrid()
    {
        var grid = TableViewExtras.MakeTableView();
        grid.Columns.Add(new TableViewColumn
        {
            Header = "Text",
            Binding = new Avalonia.Data.Binding(nameof(Item.Text)),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        });
        grid.ItemsSource = Enumerable.Range(1, 5).Select(i => new Item("Line " + i)).ToList();

        var window = new Window { Width = 400, Height = 300, Content = grid };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, grid);
    }

    private static List<TableViewRow> Rows(TableView grid) =>
        grid.GetVisualDescendants().OfType<TableViewRow>().OrderBy(r => r.Bounds.Y).ToList();

    private static Border RootBorder(TableViewRow row) =>
        row.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "RootBorder");

    [AvaloniaTheory]
    [InlineData(true, 22)]
    [InlineData(false, 40)]
    public void CheckBoxColumn_RespectsGridDensityAndAllowsMultilineRows(bool compact, double expectedHeight)
    {
        using var settings = new SettingsScope("Appearance.GridCompactMode", "Appearance.GridLinesAppearance");
        Se.Settings.Appearance.GridCompactMode = compact;
        Se.Settings.Appearance.GridLinesAppearance = nameof(SeGridLinesVisibility.None);
        var (window, grid) = ShowGrid();
        grid.FontSize = 12;
        grid.Columns.Add(new TableViewColumn
        {
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            CellTemplate = TableViewExtras.MakeCheckBoxCellTemplate<Item>(nameof(Item.Apply)),
        });
        grid.ItemsSource = new[] { new Item("One"), new Item("One\nTwo\nThree") };
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var rows = Rows(grid);
        Assert.Equal(expectedHeight, rows[0].Bounds.Height);
        Assert.True(rows[1].Bounds.Height > rows[0].Bounds.Height);
    }

    [AvaloniaFact]
    public void ColumnHeader_FitsItsContentAndGrowsWithTheFont()
    {
        var (window, grid) = ShowGrid();
        var header = Assert.Single(grid.GetVisualDescendants().OfType<TableViewColumnHeader>());
        var normalHeight = header.Bounds.Height;
        Assert.Equal(header.DesiredSize.Height, normalHeight);

        grid.FontSize = 32;
        window.UpdateLayout();

        Assert.True(header.Bounds.Height > normalHeight);
        Assert.Equal(header.DesiredSize.Height, header.Bounds.Height);
    }

    [AvaloniaFact]
    public void RowsUseTheLeanTemplate_WithoutTemplateGridLines()
    {
        var (_, grid) = ShowGrid();
        var row = Rows(grid).First();

        Assert.Null(row.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "GridLineBorder"));
        var root = row.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "RootBorder");
        Assert.Equal(default, root.BorderThickness);
        Assert.Single(row.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TableViewCellsPresenter>());
    }

    [AvaloniaFact]
    public void SelectedRow_IsFilledWithTheAccentBrush()
    {
        var (window, grid) = ShowGrid();
        Assert.True(window.TryFindResource("SystemControlHighlightListAccentLowBrush", window.ActualThemeVariant, out var accent));

        grid.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var rows = Rows(grid);
        for (var i = 0; i < rows.Count; i++)
        {
            if (i == 2)
            {
                Assert.Same(accent, RootBorder(rows[i]).Background);
            }
            else
            {
                Assert.NotSame(accent, RootBorder(rows[i]).Background);
            }
        }

        Assert.DoesNotContain(grid.GetVisualDescendants().OfType<Rectangle>(), r => r.Name == "PART_SelectionIndicator");
    }

    [AvaloniaFact]
    public void SubtitleGrid_DimsSelectionOutsideGridExceptOnHover()
    {
        var (window, grid) = ShowGrid();
        window.Styles.Add((Styles)AvaloniaXamlLoader.Load(new Uri("avares://SubtitleEdit/Styles.axaml")));
        grid.Classes.Add("subtitle-grid");
        var editor = new TextBox();
        DockPanel.SetDock(editor, Dock.Bottom);
        window.Content = null;
        window.Content = new DockPanel { Children = { editor, grid } };
        window.UpdateLayout();

        grid.SelectedIndex = 2;
        var row = Rows(grid)[2];
        var border = RootBorder(row);
        Assert.True(row.Focus());
        Assert.True(window.TryFindResource("SystemControlHighlightListAccentLowBrush", window.ActualThemeVariant, out var focused));
        Assert.Same(focused, border.Background);

        Assert.True(editor.Focus());
        var dimmed = Assert.IsAssignableFrom<IBrush>(border.Background);
        Assert.Equal(0.3, dimmed.Opacity, 3);

        window.MouseMove(row.TranslatePoint(new Point(5, 5), window)!.Value);
        Assert.True(window.TryFindResource("SystemControlHighlightListAccentMediumBrush", window.ActualThemeVariant, out var hovered));
        Assert.Same(hovered, border.Background);

        window.MouseMove(new Point(1, 1));
        Assert.Same(dimmed, border.Background);
        Assert.True(row.Focus());
        Assert.Same(focused, border.Background);
    }

    [AvaloniaFact]
    public void RowBackground_ReachesTheRowBorder()
    {
        // ApplyAlternatingRows tints rows through the row's own Background.
        var (window, grid) = ShowGrid();
        grid.SelectedIndex = 0;
        var row = Rows(grid)[3];
        row.Background = Brushes.OrangeRed;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.Same(Brushes.OrangeRed, RootBorder(row).Background);
    }
}
