using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Logic;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices.JavaScript;

public sealed partial class App
{
    private static readonly ObservableCollection<Cue> Rows = [];
    private static TableView? _table;

    [JSImport("pickRow", "media")]
    private static partial void PickRow(int index);

    private static IBrush _warning = Brushes.Orange;
    private static IBrush _foreground = Brushes.White;

    [JSExport]
    public static void SetTheme(bool light, string surface, string foreground, string warning,
        string selection, string waveBackground, string waveColor, string block, string handle)
    {
        if (_table == null || Current == null) return;
        Current.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        _table.Background = Brush.Parse(surface);
        _foreground = Brush.Parse(foreground);
        _warning = Brush.Parse(warning);
        foreach (var intensity in new[] { "Low", "Medium", "High" })
            _table.Resources["SystemControlHighlightListAccent" + intensity + "Brush"] = Brush.Parse(selection);
        Timeline.SetColors(waveBackground, waveColor, block, handle);
    }

    private static TableView CreateList()
    {
        var table = new TableView
        {
            ItemsSource = Rows,
            SelectionMode = SelectionMode.Single,
            CanUserResizeColumns = true,
            Background = Brush.Parse("#222222"),
            FontSize = 13,
        };
        UiUtil.ApplyTableViewRowStyle(table);
        var columns = new TableViewColumnManager(table);
        var number = Column("#", 46, row => row.Number.ToString());
        var start = Column("Show", 108, row => Format(row.Start));
        var end = Column("Hide", 108, row => Format(row.End));
        var duration = Column("Duration", 88, row => ((row.End - row.Start) / 1000d).ToString("0.000"));
        var cps = Column("CPS", 60, row => Cps(row).ToString("0.0"));
        var text = Column("Text", 0, row => row.Marked ? "★ " + row.Text : row.Text);
        foreach (var column in new[] { number, start, end, duration, cps, text }) columns.Add(column);

        table.SizeChanged += (_, e) =>
        {
            duration.IsVisible = e.NewSize.Width >= 620;
            cps.IsVisible = e.NewSize.Width >= 500;
            number.IsVisible = e.NewSize.Width >= 415;
        };
        table.Tapped += (_, e) =>
        {
            if (e.Source is Visual v && v.FindAncestorOfType<TableViewRow>(includeSelf: true)?.DataContext is Cue cue)
                PickRow(cue.Number - 1);
        };
        table.KeyUp += (_, e) =>
        {
            if (table.SelectedIndex >= 0 && e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Enter or Key.Home or Key.End)
                PickRow(table.SelectedIndex);
        };
        return table;
    }

    private static string Format(int ms) => (ms / 3600000).ToString("00") + TimeSpan.FromMilliseconds(ms).ToString(@"\:mm\:ss\.fff");

    private static SeTableViewColumn Column(string header, int width, Func<Cue, string> getter) => new()
    {
        Header = header,
        Width = width == 0 ? GridLength.Star : new GridLength(width),
        CellTemplate = new FuncDataTemplate<Cue>((row, _) => new TextBlock
        {
            Text = getter(row),
            Foreground = header == "Text" && Problems(row).Length > 0 ? _warning : _foreground,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
            MinHeight = 34,
            Padding = new Thickness(0, 4)
        })
    };

    [JSExport]
    public static void SelectRow(int index)
    {
        if (index < -1 || index >= Rows.Count) return;
        Timeline.Select(index);
        if (_table == null || _table.SelectedIndex == index) return;
        _table.SelectedIndex = index;
        if (index >= 0) _table.ScrollIntoView(index);
    }
}
