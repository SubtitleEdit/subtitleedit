using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// A <see cref="TableViewColumn"/> with the extras SE's grids need beyond what the
/// control offers: a <see cref="Tag"/> for stable column keys (width persistence),
/// a <see cref="MinWidth"/> hint, and a bindable <see cref="IsVisible"/> property.
/// TableViewColumn has no visibility concept, so a <see cref="TableViewColumnManager"/>
/// watches <see cref="IsVisible"/> and adds/removes the column from the TableView,
/// keeping the original column order.
/// </summary>
public class SeTableViewColumn : TableViewColumn
{
    public SeTableViewColumn()
    {
        // TableViewColumn defaults to Left, which makes cell content shrink-wrap
        // horizontally - a cell template's colored background Border would then only
        // cover the text instead of the whole cell (the DataGrid stretched cell
        // content). Stretch restores full-cell backgrounds; templates that want
        // centering (e.g. the number column) set it on their own root.
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
    }

    public static new readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<SeTableViewColumn, bool>(nameof(IsVisible), defaultValue: true);

    public new bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    public object? Tag { get; set; }

    // Hides TableViewColumn.MinWidth on purpose: SE's own width hint, read when sizing columns,
    // not a layout constraint on the control.
    public new double MinWidth { get; set; }

    /// <summary>
    /// What a screen reader should say for this column's cell when reading the row. Defaults
    /// to <see cref="TableViewColumn.Binding"/>; set it for columns that render through a
    /// <see cref="TableViewColumn.CellTemplate"/> (which UI Automation cannot read back) -
    /// see <see cref="TableViewExtras.ApplyDefaultRowNames"/>.
    /// </summary>
    public BindingBase? NameBinding { get; set; }
}

/// <summary>
/// Click-to-sort for TableView column headers (TableView itself has no sorting).
/// Register the sortable columns with a key selector; clicking a registered header
/// sorts the grid's ItemsSource in place (stable, toggling ascending/descending on
/// repeated clicks) and shows an arrow in the header. Selection is preserved.
/// Note this reorders the backing collection - unlike the DataGrid, which sorted a
/// view - so only use it on grids where the collection order is presentation-only.
/// </summary>
public sealed class TableViewHeaderSorter
{
    private readonly TableView _tableView;
    private readonly Dictionary<TableViewColumn, Comparison<object>> _comparisons = new();
    private readonly Dictionary<TableViewColumn, object?> _originalHeaders = new();
    private TableViewColumn? _sortColumn;
    private bool _descending;

    public TableViewHeaderSorter(TableView tableView)
    {
        _tableView = tableView;
        tableView.AddHandler(InputElement.TappedEvent, OnTapped, Avalonia.Interactivity.RoutingStrategies.Bubble);
    }

    /// <summary>Makes <paramref name="column"/> sortable by <paramref name="key"/>.</summary>
    public TableViewHeaderSorter AddSortable<TItem, TKey>(TableViewColumn column, Func<TItem, TKey> key)
    {
        return AddSortable(column, (a, b) => Comparer<TKey>.Default.Compare(key((TItem)a), key((TItem)b)));
    }

    /// <summary>Makes <paramref name="column"/> sortable by a custom comparison of the row items.</summary>
    public TableViewHeaderSorter AddSortable(TableViewColumn column, Comparison<object> comparison)
    {
        _comparisons[column] = comparison;
        _originalHeaders[column] = column.Header;
        return this;
    }

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is not Visual source ||
            source.FindAncestorOfType<Thumb>(includeSelf: true) != null) // resize grip
        {
            return;
        }

        var header = source.FindAncestorOfType<TableViewColumnHeader>(includeSelf: true);
        if (header?.Column is not { } column || !_comparisons.TryGetValue(column, out var comparison))
        {
            return;
        }

        _descending = ReferenceEquals(_sortColumn, column) && !_descending;
        _sortColumn = column;
        Apply(comparison);
        UpdateHeaders();
        e.Handled = true;
    }

    private void Apply(Comparison<object> comparison)
    {
        if (_tableView.ItemsSource is not System.Collections.IList list || list.Count < 2)
        {
            return;
        }

        var comparer = Comparer<object>.Create(comparison);
        var items = list.Cast<object>();
        var sorted = (_descending
            ? items.OrderByDescending(x => x, comparer)
            : items.OrderBy(x => x, comparer)).ToList(); // OrderBy is stable in both directions

        var selectedSet = new HashSet<object>(_tableView.SelectedItems?.Cast<object>() ?? Enumerable.Empty<object>());
        var selectedItem = _tableView.SelectedItem;

        // Detach while refilling: per-item CollectionChanged handling on an attached
        // 10k-row grid is far slower than one full reset (measured headless).
        var itemsSource = _tableView.ItemsSource;
        _tableView.ItemsSource = null;
        list.Clear();
        foreach (var item in sorted)
        {
            list.Add(item);
        }

        _tableView.ItemsSource = itemsSource;

        // Restore selection by index through the selection model - SelectedItems.Add
        // does an O(n) IndexOf per item, which is quadratic on large selections.
        if (selectedSet.Count > 0)
        {
            _tableView.Selection.BeginBatchUpdate();

            // Select the anchor FIRST - the first Select in the batch sets SelectedIndex, so the
            // current row is restored without a later "SelectedItem =" assignment. That
            // assignment routes to Selection.SelectedIndex, which REPLACES the selection, so
            // clicking a column header collapsed a restored multi-row selection down to one row
            // (contradicting this class's own "selection is preserved" contract).
            // MoveSelectedRows below uses the same ordering and explains it.
            if (selectedItem != null)
            {
                var anchorIndex = sorted.IndexOf(selectedItem);
                if (anchorIndex >= 0)
                {
                    _tableView.Selection.Select(anchorIndex);
                    selectedSet.Remove(selectedItem);
                }
            }

            for (var i = 0; i < sorted.Count && selectedSet.Count > 0; i++)
            {
                if (selectedSet.Remove(sorted[i]))
                {
                    _tableView.Selection.Select(i);
                }
            }

            _tableView.Selection.EndBatchUpdate();
        }
        else
        {
            _tableView.SelectedItem = selectedItem;
        }

        if (selectedItem != null)
        {
            _tableView.ScrollIntoView(selectedItem);
        }
    }

    private void UpdateHeaders()
    {
        foreach (var (column, originalHeader) in _originalHeaders)
        {
            column.Header = ReferenceEquals(column, _sortColumn)
                ? $"{originalHeader} {(_descending ? "▼" : "▲")}"
                : originalHeader;
        }
    }
}

/// <summary>
/// Owns the full, ordered column list of a <see cref="TableView"/> and keeps the
/// control's live <see cref="TableView.Columns"/> in sync with each
/// <see cref="SeTableViewColumn.IsVisible"/>: hidden columns are removed from the
/// control (TableView renders every column it holds), visible ones are re-inserted
/// at their original position.
/// </summary>
public sealed class TableViewColumnManager
{
    private readonly TableView _tableView;
    private readonly List<TableViewColumn> _columns = new();

    public TableViewColumnManager(TableView tableView)
    {
        _tableView = tableView;
    }

    /// <summary>All managed columns in display order, including hidden ones.</summary>
    public IReadOnlyList<TableViewColumn> Columns => _columns;

    internal event Action? OrderChanged;

    public void Add(TableViewColumn column)
    {
        _columns.Add(column);
        if (column is SeTableViewColumn seColumn)
        {
            seColumn.PropertyChanged += (_, e) =>
            {
                if (e.Property == SeTableViewColumn.IsVisibleProperty)
                {
                    Sync();
                }
            };
        }

        Sync();
    }

    /// <summary>
    /// Reorders the managed columns to match <paramref name="keys"/> (matched against
    /// <see cref="SeTableViewColumn.Tag"/>). Columns whose key is not in the list keep
    /// their current position - a saved order from an older version must not hide or
    /// displace columns added since. A null/empty list leaves the order untouched.
    /// </summary>
    public void ApplyOrder(IReadOnlyList<string>? keys)
    {
        if (keys == null || keys.Count == 0)
        {
            return;
        }

        var ordered = new List<TableViewColumn>();
        foreach (var key in keys)
        {
            var column = _columns.FirstOrDefault(c => c is SeTableViewColumn se && se.Tag as string == key);
            if (column != null && !ordered.Contains(column))
            {
                ordered.Add(column);
            }
        }

        if (ordered.Count == 0)
        {
            return;
        }

        for (var i = 0; i < _columns.Count; i++)
        {
            var column = _columns[i];
            if (!ordered.Contains(column))
            {
                ordered.Insert(Math.Min(i, ordered.Count), column);
            }
        }

        _columns.Clear();
        _columns.AddRange(ordered);

        // Sync() can only insert missing columns, not permute existing ones, so clear the
        // live list first and let it rebuild in the new order.
        _tableView.Columns.Clear();
        Sync();
        OrderChanged?.Invoke();
    }

    private void Sync()
    {
        var target = _columns.Where(c => c is not SeTableViewColumn se || se.IsVisible).ToList();
        var live = _tableView.Columns;

        // Remove columns that should no longer be shown. After this, the live list is a
        // subsequence of the target list (both preserve the master order), so the missing
        // ones can simply be inserted at their target positions.
        for (var i = live.Count - 1; i >= 0; i--)
        {
            if (!target.Contains(live[i]))
            {
                live.RemoveAt(i);
            }
        }

        for (var i = 0; i < target.Count; i++)
        {
            if (i >= live.Count || !ReferenceEquals(live[i], target[i]))
            {
                live.Insert(i, target[i]);
            }
        }
    }
}

/// <summary>
/// Reusable behaviors for <see cref="TableView"/>-based grids: reliable scrolling
/// (center / fully-visible), row hit-testing, page size, batched selection updates and
/// per-row style bindings. These are the TableView counterparts of the hand-rolled
/// DataGrid machinery the main subtitle grid accumulated over time; use them for any
/// new TableView so the behavior stays consistent.
/// </summary>
public static class TableViewExtras
{
    /// <summary>
    /// The ScrollViewer that scrolls the rows (template part PART_ScrollViewer). Not simply the
    /// first ScrollViewer: the Fluent 2 template puts the header row in a ScrollViewer of its
    /// own (PART_HeaderScroller) ahead of it in the visual tree.
    /// </summary>
    public static ScrollViewer? GetRowsScrollViewer(this TableView tableView)
    {
        ScrollViewer? first = null;
        foreach (var scrollViewer in tableView.GetVisualDescendants().OfType<ScrollViewer>())
        {
            if (scrollViewer.Name == "PART_ScrollViewer")
            {
                return scrollViewer;
            }

            if (first == null && scrollViewer.Name != "PART_HeaderScroller")
            {
                first = scrollViewer;
            }
        }

        return first;
    }

    // Avalonia restores the previously focused row just after Window.Activated. If the
    // user scrolled while inactive, bringing that row back moves the click target (#17627).
    internal static void SuppressFocusScrollDuringActivation(this TableView tableView)
    {
        if (tableView.GetRowsScrollViewer() is not { BringIntoViewOnFocusChange: true } viewer)
        {
            return;
        }

        viewer.SetCurrentValue(ScrollViewer.BringIntoViewOnFocusChangeProperty, false);
        Dispatcher.UIThread.Post(() =>
            viewer.SetCurrentValue(ScrollViewer.BringIntoViewOnFocusChangeProperty, true));
    }

    /// <summary>
    /// Fits the given columns to their header and cell text each time <paramref name="items"/>
    /// changes (batched into one pass after the fill), so fixed-width columns such as number
    /// and time take only the room they need and the star column gets the rest. TableView
    /// has no content-based (Auto) sizing of its own.
    /// </summary>
    public static void AutoFitColumnsOnItemsChanged<T>(
        TableView tableView,
        ObservableCollection<T> items,
        params (TableViewColumn Column, Func<T, string?> GetText)[] columns)
    {
        var pending = false;
        void ScheduleFit()
        {
            if (pending)
            {
                return;
            }

            pending = true;
            Dispatcher.UIThread.Post(() =>
            {
                pending = false;
                AutoFitColumns(tableView, items, columns);
            }, DispatcherPriority.Background);
        }

        items.CollectionChanged += (_, _) => ScheduleFit();

        // Items filled before the grid was built (e.g. the track list) never raise a change.
        if (items.Count > 0)
        {
            ScheduleFit();
        }
    }

    /// <summary>
    /// Sets each column's width to fit its header and the widest of its cell texts.
    /// </summary>
    public static void AutoFitColumns<T>(
        TableView tableView,
        IReadOnlyCollection<T> items,
        params (TableViewColumn Column, Func<T, string?> GetText)[] columns)
    {
        var fontSize = tableView.FontSize > 0 ? tableView.FontSize : Se.Settings.Appearance.SubtitleGridFontSize;
        var typeface = new Typeface(tableView.FontFamily ?? FontFamily.Default);
        var headerTypeface = new Typeface(tableView.FontFamily ?? FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        const double cellPadding = 8; // cell and header themes: 4 left + 4 right
        // Grid line, sort-arrow room and sub-pixel rounding grow with the font size.
        var safetyBuffer = Math.Max(10.0, fontSize);

        foreach (var (column, getText) in columns)
        {
            var width = column.Header is string header ? MeasureTextWidth(header, headerTypeface, fontSize) : 0;

            // Only the longest strings can be the widest (digits are about equally wide),
            // which keeps the pass cheap on tracks with thousands of cues.
            var longest = items
                .Select(item => getText(item) ?? string.Empty)
                .GroupBy(text => text.Length)
                .OrderByDescending(group => group.Key)
                .Take(2)
                .SelectMany(group => group.Distinct().Take(20));
            foreach (var text in longest)
            {
                width = Math.Max(width, MeasureTextWidth(text, typeface, fontSize));
            }

            if (width > 0)
            {
                column.Width = new GridLength(Math.Ceiling(width + cellPadding + safetyBuffer));
            }
        }
    }

    private static double MeasureTextWidth(string text, Typeface typeface, double fontSize)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        try
        {
            var formattedText = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, Brushes.Black);
            return formattedText.WidthIncludingTrailingWhitespace;
        }
        catch
        {
            return text.Length * fontSize * 0.6;
        }
    }

    /// <summary>
    /// The visual whose origin is the viewport's top-left corner. The TableView template keeps the
    /// column header INSIDE the ScrollViewer (pinned above the rows), so the ScrollViewer's own
    /// origin sits a header height above the viewport - measuring against it inflated every row
    /// top while Viewport.Height excludes the header, so a row clipped under the header counted as
    /// fully visible and page/centre targets were off by one row. Same helper as
    /// TableViewScrollAnchor.ViewportOrigin and TableViewIndexScrollBar.
    /// </summary>
    private static Visual ViewportOrigin(ScrollViewer scrollViewer) => (Visual?)scrollViewer.Presenter ?? scrollViewer;

    private static readonly TextToFlowDirectionConverter TextToFlowDirection = new();

    /// <summary>
    /// Creates a TableView with SE's standard look and behavior (multi-select by
    /// default, resizable columns, tight row style).
    /// </summary>
    public static TableView MakeTableView(bool alwaysSelected = true, bool multiSelect = true)
    {
        var selectionMode = multiSelect ? SelectionMode.Multiple : SelectionMode.Single;
        if (alwaysSelected)
        {
            selectionMode |= SelectionMode.AlwaysSelected;
        }

        var tableView = new TableView
        {
            SelectionMode = selectionMode,
            CanUserResizeColumns = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,

            // The DataGrid had no background of its own, so SE's panel background showed
            // through; TableView's theme paints SystemControlBackgroundChromeMediumLowBrush,
            // which in dark mode is within a shade or two of the alternating-row tint
            // (#2D2D2D) and swallowed it completely. Transparent restores the DataGrid
            // backdrop so row tints contrast against the app background again.
            Background = Brushes.Transparent,
        };

        UiUtil.ApplyTableViewRowStyle(tableView);

        tableView.Columns.CollectionChanged += (_, _) => ApplyDefaultRowNames(tableView);

        // SelectionMode.AlwaysSelected picks row 0 the moment ItemsSource is assigned, but that
        // pick only reaches the internal selection model (and SelectedItem/SelectedIndex) - the
        // SelectedItems collection stays empty and no SelectionChanged is raised. Repair it
        // (#13230), see SyncSelectedItemsWithSelection.
        tableView.PropertyChanged += (_, e) =>
        {
            if (e.Property == ItemsControl.ItemsSourceProperty)
            {
                SyncSelectedItemsWithSelection(tableView);
            }
        };

        // Home/End/PageUp/PageDown (and Ctrl+Home/End) list navigation in every grid (#13194).
        // Handlers attached earlier in the routing path (window-level tunnel handlers, shortcut
        // dispatch) still win; this is the fallback when nothing else handled the key.
        AttachListNavigation(tableView);

        return tableView;
    }

    /// <summary>
    /// Puts the rows the control considers selected into its <see cref="SelectingItemsControl.SelectedItems"/>
    /// collection when that collection is empty but the selection model is not.
    /// <para>
    /// <see cref="SelectionMode.AlwaysSelected"/> selects row 0 as soon as ItemsSource is assigned
    /// to a populated collection. That selection reaches the selection model - the row is drawn
    /// highlighted and SelectedItem/SelectedIndex point at it - but SelectedItems is left empty and
    /// no SelectionChanged is raised, and neither a layout pass nor a Selection.Clear()/Select(0)
    /// repairs it; only moving the selection to a different row does. Everything in Subtitle Edit
    /// reads the selection through SelectedItems, so the grid showed row 1 highlighted while the
    /// app saw nothing selected: the edit box, Show and Duration went blank the moment anything
    /// re-read the selection, and a shift-selection starting at row 1 silently left row 1 out of
    /// every operation (issue #13230).
    /// </para>
    /// </summary>
    public static void SyncSelectedItemsWithSelection(TableView tableView)
    {
        var selectedItems = tableView.SelectedItems;
        if (selectedItems == null || selectedItems.Count > 0)
        {
            return;
        }

        var selection = tableView.Selection;
        if (selection.Count == 0)
        {
            return;
        }

        foreach (var item in selection.SelectedItems)
        {
            if (item != null)
            {
                selectedItems.Add(item);
            }
        }
    }

    /// <summary>
    /// A read-only text cell whose flow direction follows its own content, the way the
    /// main subtitle grid's text cells do. Use it for every column showing subtitle text
    /// instead of the column's plain <c>Binding</c>.
    /// <para>
    /// A plain binding leaves the cell with the window's left-to-right direction, and
    /// Avalonia then lays a right-to-left line out under a left-to-right base direction:
    /// the line is cut at every zero width non-joiner (U+200C, bidi class BN, which
    /// Avalonia leaves at the paragraph level instead of giving it the surrounding
    /// right-to-left level) and the resulting runs are placed left to right. Persian and
    /// Arabic words written with a ZWNJ are torn in half and the word order is reversed
    /// (issue #13160).
    /// </para>
    /// </summary>
    public static IDataTemplate MakeTextCellTemplate(string propertyPath)
    {
        return new FuncDataTemplate<object>((_, _) => new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            [!TextBlock.TextProperty] = new Binding(propertyPath) { Mode = BindingMode.OneWay },
            [!TextBlock.FlowDirectionProperty] = new Binding(propertyPath) { Converter = TextToFlowDirection, Mode = BindingMode.OneWay },
        });
    }

    /// <summary>
    /// Cell template for a TableView check-box column: a transparent, padded border (so the
    /// cell itself does not highlight) holding a centred <see cref="CheckBox"/> bound two-way
    /// to <paramref name="isCheckedProperty"/> on the row. Pair with <see cref="UiUtil.TableViewNoPaddingCellTheme"/>.
    /// </summary>
    /// <param name="isCheckedProperty">Row property the check box toggles.</param>
    /// <param name="accessibleNameProperty">
    /// Row property announced as the check box's name. A content-less check box is read by a
    /// screen reader as a bare "check box", so pass the row's name/text where there is one (#11745, #12087).
    /// </param>
    /// <param name="focusable">
    /// False (default) keeps keyboard focus on the row, so Space toggles through the table's
    /// <see cref="AddSpaceToggle{TItem}(TableView, Func{TItem, bool}, Action{TItem, bool})"/> handler;
    /// true lets the check box itself take focus and handle Space.
    /// </param>
    /// <param name="configure">Extra setup for the check box, e.g. an IsEnabled or IsVisible binding.</param>
    public static FuncDataTemplate<T> MakeCheckBoxCellTemplate<T>(
        string isCheckedProperty,
        string? accessibleNameProperty = null,
        bool focusable = false,
        Action<CheckBox>? configure = null)
    {
        return new FuncDataTemplate<T>((_, _) =>
        {
            var checkBox = new CheckBox
            {
                Focusable = focusable,
                HorizontalAlignment = HorizontalAlignment.Center,
                [!ToggleButton.IsCheckedProperty] = new Binding(isCheckedProperty) { Mode = BindingMode.TwoWay },
            };
            if (accessibleNameProperty != null)
            {
                checkBox[!AutomationProperties.NameProperty] = new Binding(accessibleNameProperty);
            }

            configure?.Invoke(checkBox);

            return new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(4),
                Child = checkBox,
            };
        });
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TableView, Style> DefaultRowNameStyles = new();

    /// <summary>
    /// Names every row for screen readers from its cells. Without a name UI Automation
    /// falls back to the item's ToString(), so NVDA read
    /// "Nikse.SubtitleEdit.Features.Video.VideoOcr.VideoOcrLineItem" for each row (#12087).
    /// The name is the column values joined with ", " in column order, taken from each
    /// column's <see cref="SeTableViewColumn.NameBinding"/> or <see cref="TableViewColumn.Binding"/>;
    /// template-only columns without a NameBinding are skipped. Rebuilt whenever the columns
    /// change. The style is kept first in the table's Styles so a window's own
    /// <see cref="BindRowProperty"/> name (added later) wins.
    /// </summary>
    public static void ApplyDefaultRowNames(TableView tableView)
    {
        if (DefaultRowNameStyles.TryGetValue(tableView, out var existing))
        {
            tableView.Styles.Remove(existing);
            DefaultRowNameStyles.Remove(tableView);
        }

        var multiBinding = new MultiBinding { Converter = JoinCellTextConverter.Instance, Mode = BindingMode.OneWay };
        foreach (var column in tableView.Columns)
        {
            var binding = (column as SeTableViewColumn)?.NameBinding ?? column.Binding;
            if (binding != null)
            {
                multiBinding.Bindings.Add(binding);
            }
        }

        if (multiBinding.Bindings.Count == 0)
        {
            return;
        }

        var style = new Style(x => x.OfType<TableViewRow>())
        {
            Setters = { new Setter(Avalonia.Automation.AutomationProperties.NameProperty, multiBinding) },
        };
        tableView.Styles.Insert(0, style);
        DefaultRowNameStyles.Add(tableView, style);
    }

    private sealed class JoinCellTextConverter : Avalonia.Data.Converters.IMultiValueConverter
    {
        public static readonly JoinCellTextConverter Instance = new();

        public object? Convert(IList<object?> values, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        {
            var parts = new List<string>();
            foreach (var value in values)
            {
                if (value is null or Avalonia.Data.BindingNotification or Avalonia.UnsetValueType)
                {
                    continue;
                }

                var text = value is bool b ? (b ? "\u2713" : string.Empty) : value.ToString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    parts.Add(text);
                }
            }

            return string.Join(", ", parts);
        }
    }

    /// <summary>
    /// Adds a style that binds <paramref name="property"/> on every row to
    /// <paramref name="binding"/> (evaluated against the row's DataContext, i.e. the
    /// item). Used e.g. to collapse hidden rows or to expose an accessible name.
    /// </summary>
    public static void BindRowProperty(TableView tableView, AvaloniaProperty property, BindingBase binding)
    {
        tableView.Styles.Add(new Style(x => x.OfType<TableViewRow>())
        {
            Setters = { new Setter(property, binding) },
        });
    }

    /// <summary>
    /// Tints every other row with <paramref name="brush"/>. Applied per container from
    /// the ContainerPrepared/ContainerIndexChanged events, so the tint stays correct
    /// when rows are inserted, removed or recycled. Selection and hover still win:
    /// the row theme's :selected/:pointerover styles set the template Border's
    /// background directly, overriding the row's own Background.
    /// </summary>
    public static void ApplyAlternatingRows(TableView tableView, IBrush brush)
    {
        static void Apply(Control container, int index, IBrush alternatingBrush)
        {
            if (container is not TableViewRow row)
            {
                return;
            }

            if (index % 2 == 1)
            {
                row.Background = alternatingBrush;
            }
            else
            {
                row.ClearValue(TemplatedControl.BackgroundProperty);
            }
        }

        tableView.ContainerPrepared += (_, e) => Apply(e.Container, e.Index, brush);
        tableView.ContainerIndexChanged += (_, e) => Apply(e.Container, e.NewIndex, brush);
    }

    /// <summary>
    /// Home/End jump to the first/last row and PageUp/PageDown move the selection a page,
    /// even when the TableView itself (not a row) has keyboard focus - ListBox's native
    /// handling only runs with focus on an item, and its virtualizing panel ignores the
    /// page keys entirely, so they only scrolled and left the selection behind (#13060).
    /// Skipped when the key originates in a TextBox (e.g. an in-cell editor).
    /// </summary>
    public static void AttachListNavigation(TableView tableView)
    {
        tableView.AddHandler(InputElement.KeyDownEvent, (object? _, KeyEventArgs e) =>
        {
            if (e.Key is not (Key.Home or Key.End or Key.PageUp or Key.PageDown) ||
                e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Control) ||
                e.Source is TextBox)
            {
                return;
            }

            if (tableView.ItemsSource is not System.Collections.IList items || items.Count == 0)
            {
                return;
            }

            var targetIndex = e.Key switch
            {
                Key.Home => 0,
                Key.End => items.Count - 1,
                _ => GetPageTarget(tableView, tableView.SelectedIndex, e.Key == Key.PageDown),
            };

            if (targetIndex < 0 || targetIndex >= items.Count)
            {
                return;
            }

            var target = items[targetIndex];
            if (target == null)
            {
                return;
            }

            PrePositionScroll(tableView, targetIndex);
            tableView.SelectedItem = target;
            tableView.ScrollIntoView(target);
            EnsureRowFullyVisible(tableView, target);

            // The jump can scroll the currently focused row container out of the realized
            // range, dropping keyboard focus out of the TableView entirely (the next
            // Home/End would then never reach this handler). The key came through the
            // TableView, so focus belongs inside it - move it to the target row once
            // layout has realized the container.
            Dispatcher.UIThread.Post(() => FocusRow(tableView));

            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Space toggles the checkbox value of every selected row - all rows checked means
    /// uncheck all, otherwise check all. This is the piece of the DataGrid-era
    /// CheckboxMultiSelect helper that TableView does not provide natively (extended
    /// selection itself is native ListBox behavior).
    /// </summary>
    public static void AddSpaceToggle<TItem>(TableView tableView, Func<TItem, bool> getChecked, Action<TItem, bool> setChecked)
        where TItem : class
    {
        AddSpaceToggle<TItem>(tableView, getChecked, (items, value) =>
        {
            foreach (var item in items)
            {
                setChecked(item, value);
            }
        });
    }

    /// <summary>
    /// <see cref="AddSpaceToggle{TItem}(TableView, Func{TItem, bool}, Action{TItem, bool})"/> with
    /// one call for all selected rows - for a view model that recounts after every single change.
    /// </summary>
    public static void AddSpaceToggle<TItem>(TableView tableView, Func<TItem, bool> getChecked, Action<List<TItem>, bool> setAllChecked)
        where TItem : class
    {
        tableView.AddHandler(InputElement.KeyDownEvent, (object? _, KeyEventArgs e) =>
        {
            // A cell being edited in place (AI review's After column) must keep its spaces.
            if (e.Key != Key.Space || e.Source is TextBox)
            {
                return;
            }

            var selected = tableView.SelectedItems?.OfType<TItem>().ToList();
            if (selected == null || selected.Count == 0)
            {
                return;
            }

            setAllChecked(selected, !selected.All(getChecked));
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Two-way binds the TableView's selection to <paramref name="propertyName"/> on
    /// <paramref name="viewModel"/>, and pushes the row the control has already selected into
    /// that property when it is still null.
    ///
    /// <see cref="MakeTableView"/> keeps <see cref="SelectionMode.AlwaysSelected"/>, so the
    /// control selects row 0 the moment ItemsSource is assigned - before this binding exists -
    /// and a binding's first push goes source to target. For a list that was already populated
    /// (the dialog pattern, where the view model is initialized before the window is built) the
    /// grid therefore shows row 0 highlighted while the view model still sees null: previews
    /// stay empty, OK picks nothing and "is anything selected" flags stay false, until the user
    /// clicks another row and back again. Prefer this over binding SelectedItem by hand.
    /// </summary>
    public static void BindSelectedItem(TableView tableView, object viewModel, string propertyName)
    {
        tableView.Bind(TableView.SelectedItemProperty, new Binding(propertyName)
        {
            Source = viewModel,
            Mode = BindingMode.TwoWay,
        });

        if (tableView.SelectedItem is not { } selected)
        {
            return;
        }

        var property = viewModel.GetType().GetProperty(propertyName);
        if (property is { CanWrite: true } &&
            property.GetValue(viewModel) == null &&
            property.PropertyType.IsInstanceOfType(selected))
        {
            property.SetValue(viewModel, selected);
        }
    }

    /// <summary>
    /// Moves keyboard focus to the selected row's container when it is realized, falling
    /// back to the TableView itself. Focusing the row (not the list control) is what makes
    /// the current line visible to screen readers via UI Automation (issue #13015).
    /// </summary>
    public static void FocusRow(TableView tableView)
    {
        if (tableView.SelectedItem is { } item &&
            tableView.ContainerFromItem(item) is { } container)
        {
            container.Focus();
            return;
        }

        tableView.Focus();
    }

    /// <summary>
    /// Returns the item index of the row under <paramref name="position"/> (relative to
    /// the TableView), or -1 when the point is not over a row.
    /// </summary>
    public static int GetRowIndexFromPoint(TableView tableView, Point position)
    {
        var current = tableView.InputHitTest(position) as Control;
        while (current != null)
        {
            if (current is TableViewRow row)
            {
                return tableView.IndexFromContainer(row);
            }

            current = current.Parent as Control;
        }

        return -1;
    }

    /// <summary>True when the visual (from a hit test) is inside a column header.</summary>
    public static bool IsInColumnHeader(Visual? visual)
    {
        return visual.FindAncestorOfType<TableViewColumnHeader>(includeSelf: true) != null;
    }

    /// <summary>True when the visual (from a hit test) is inside a scrollbar.</summary>
    public static bool IsInScrollBar(Visual? visual)
    {
        return visual.FindAncestorOfType<ScrollBar>(includeSelf: true) != null;
    }

    /// <summary>
    /// Rough number of rows in a page, from the realized row count. Only a fallback for
    /// <see cref="GetPageTarget"/> - realization overshoots the viewport, so with variable
    /// row heights this over-counts; prefer the geometry-based target.
    /// </summary>
    public static int GetPageSize(TableView tableView)
    {
        var visibleRowCount = tableView.GetVisualDescendants()
            .OfType<TableViewRow>()
            .Count(r => r.IsVisible && r.Bounds.Height > 0);
        return Math.Max(1, visibleRowCount - 1);
    }

    /// <summary>
    /// The row a PageDown (<paramref name="down"/>) or PageUp from <paramref name="currentIndex"/>
    /// should move the selection to: the last (first) fully visible row, or - when the current row
    /// already is that row - the edge row one viewport further on. This is what Explorer and the
    /// WinForms/WPF list controls do, and unlike stepping a fixed row count it stays correct with
    /// the variable row heights of the subtitle grid (#13060): the step is read from the rows
    /// actually on screen, and the target row is on screen by construction.
    /// Note this may scroll the grid by one viewport - that is how the next edge row is located
    /// exactly rather than estimated; callers select and scroll to the returned index as usual.
    /// Returns -1 for an empty grid.
    /// </summary>
    public static int GetPageTarget(TableView tableView, int currentIndex, bool down)
    {
        var count = tableView.ItemCount;
        if (count == 0)
        {
            return -1;
        }

        currentIndex = Math.Clamp(currentIndex, 0, count - 1);
        var fallback = Math.Clamp(currentIndex + (down ? GetPageSize(tableView) : -GetPageSize(tableView)), 0, count - 1);

        var scrollViewer = tableView.GetRowsScrollViewer();
        if (scrollViewer == null || scrollViewer.Viewport.Height <= 0)
        {
            return fallback;
        }

        // Without the current row on screen there is no edge to move from (the user scrolled
        // away with the wheel, or the row is taller than the viewport) - estimate instead.
        var visible = GetFullyVisibleRows(tableView, scrollViewer);
        if (visible.All(x => x.Index != currentIndex))
        {
            return fallback;
        }

        var edge = down ? visible[^1] : visible[0];
        if (edge.Index != currentIndex)
        {
            return edge.Index;
        }

        // Already at the edge: move on a viewport by putting the current row at the opposite
        // edge, then take whatever row now sits at this edge.
        var delta = down ? edge.Top : edge.Top + edge.Height - scrollViewer.Viewport.Height;
        var newY = Math.Max(0, Math.Min(scrollViewer.Offset.Y + delta, scrollViewer.Extent.Height - scrollViewer.Viewport.Height));
        if (Math.Abs(newY - scrollViewer.Offset.Y) < 1)
        {
            // Nowhere left to scroll - the list end is already on screen.
            return down ? visible[^1].Index : visible[0].Index;
        }

        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, newY);
        tableView.UpdateLayout();

        visible = GetFullyVisibleRows(tableView, scrollViewer);
        if (visible.Count == 0)
        {
            return fallback;
        }

        var target = down ? visible[^1].Index : visible[0].Index;

        // A single row taller than half the viewport can leave the current row at the edge
        // again; always advance at least one row so the key is never a no-op.
        return target != currentIndex ? target : Math.Clamp(currentIndex + (down ? 1 : -1), 0, count - 1);
    }

    /// <summary>
    /// The realized rows that are completely inside the viewport, ordered by item index,
    /// with each row's top in viewport coordinates.
    /// </summary>
    private static List<(int Index, double Top, double Height)> GetFullyVisibleRows(TableView tableView, ScrollViewer scrollViewer)
    {
        var rows = new List<(int Index, double Top, double Height)>();
        foreach (var row in tableView.GetRealizedContainers().OfType<TableViewRow>())
        {
            var height = row.Bounds.Height;
            if (height <= 0)
            {
                continue;
            }

            var index = tableView.IndexFromContainer(row);
            if (index < 0)
            {
                continue;
            }

            var top = ((Visual)row).TranslatePoint(new Point(0, 0), ViewportOrigin(scrollViewer))?.Y;
            if (top == null || top.Value < -0.5 || top.Value + height > scrollViewer.Viewport.Height + 0.5)
            {
                continue;
            }

            rows.Add((index, top.Value, height));
        }

        rows.Sort((a, b) => a.Index.CompareTo(b.Index));
        return rows;
    }

    /// <summary>Refinement steps <see cref="PrePositionScroll"/> is allowed to take.</summary>
    private const int PrePositionScrollPasses = 3;

    /// <summary>
    /// Moves the scroll offset next to <paramref name="index"/> before a
    /// <see cref="ItemsControl.ScrollIntoView(int)"/>, so the panel never has to travel there
    /// row by row.
    /// TableView's VirtualizingStackPanel locates an unrealized row by estimating its offset
    /// from the average row height, and with variable-height rows that estimate drifts. When it
    /// drifts far enough the panel falls back to walking - realizing every single row between
    /// where it is and where it is going. Measured on a 5000-line file: Home realized 78, 139,
    /// 184, ... 513 containers on successive Home/End round trips (~1 s per keypress, getting
    /// worse), and a jump to line 100 realized 4935 containers - the entire file - in every
    /// second attempt, taking >10 seconds. Lines 400 and 700 hit the same walk less often. End
    /// never did: the drift only bites when travelling towards the top.
    /// Setting the offset skips rows instead of realizing them, so this walks the estimate in
    /// instead: measure where the realized rows actually sit, jump, remeasure, at most three
    /// times. Each pass realizes one viewport, and ScrollIntoView then has less than half a
    /// viewport left to cover. Measured after: 16-77 containers for any target, no walks.
    /// </summary>
    public static void PrePositionScroll(TableView tableView, int index)
    {
        var scrollViewer = tableView.GetRowsScrollViewer();
        if (scrollViewer == null || scrollViewer.Viewport.Height <= 0)
        {
            return;
        }

        // The top is the one position that needs no estimate at all.
        if (index == 0)
        {
            if (scrollViewer.Offset.Y > 0.5)
            {
                scrollViewer.Offset = new Vector(scrollViewer.Offset.X, 0);

                // Realize the top rows before the caller's ScrollIntoView runs. Without this
                // the panel is still laid out for the old position, and ScrollIntoView has to
                // place row 0 at an offset estimated from the average row height - with
                // variable-height rows that estimate can land below the extent origin, which
                // shows as blank space above the first row after End followed by Home (#13428).
                // From a realized offset of 0 there is nothing to estimate: index 0 sits at 0.
                tableView.UpdateLayout();
            }

            return;
        }

        for (var pass = 0; pass < PrePositionScrollPasses; pass++)
        {
            var rows = tableView.GetRealizedContainers()
                .OfType<TableViewRow>()
                .Where(r => r.Bounds.Height > 0)
                .Select(r => (Index: tableView.IndexFromContainer(r), Row: r))
                .Where(x => x.Index >= 0)
                .OrderBy(x => x.Index)
                .ToList();

            // Nothing to measure from, or the target is realized already - ScrollIntoView is
            // cheap from here.
            if (rows.Count == 0 || rows.Any(x => x.Index == index))
            {
                return;
            }

            var first = rows[0];
            var firstTop = ((Visual)first.Row).TranslatePoint(new Point(0, 0), ViewportOrigin(scrollViewer))?.Y;
            if (firstTop == null)
            {
                return;
            }

            // Where the target should be, from the heights actually on screen rather than from
            // the panel's own (drifting) average.
            var averageRowHeight = rows.Average(x => x.Row.Bounds.Height);
            var delta = ((index - first.Index) * averageRowHeight) - firstTop.Value;
            if (Math.Abs(delta) < scrollViewer.Viewport.Height / 2)
            {
                return;
            }

            var newY = Math.Max(0, Math.Min(scrollViewer.Offset.Y + delta, scrollViewer.Extent.Height - scrollViewer.Viewport.Height));
            if (Math.Abs(newY - scrollViewer.Offset.Y) < 1)
            {
                return;
            }

            scrollViewer.Offset = new Vector(scrollViewer.Offset.X, newY);

            // Realize the rows at the new offset so the next pass has something to measure
            // (and so the caller's ScrollIntoView starts from the corrected position).
            tableView.UpdateLayout();
        }
    }

    /// <summary>
    /// Scrolls so <paramref name="item"/>'s row is vertically centered in the viewport - or, with
    /// <paramref name="positionFraction"/>, placed that far down it (0 = top edge, 0.5 = middle,
    /// 1 = bottom edge). Posted at Loaded priority so the built-in ScrollIntoView (which realizes
    /// the row) has taken effect first.
    /// </summary>
    public static void CenterRow(TableView tableView, object item, double positionFraction = 0.5)
    {
        var fraction = Math.Clamp(positionFraction, 0, 1);
        AdjustScrollForRow(tableView, item, (rowTop, rowHeight, viewportHeight) =>
            rowTop - (viewportHeight - rowHeight) * fraction);
    }

    /// <summary>
    /// Nudges the scroll offset so <paramref name="item"/>'s row is fully on screen -
    /// the non-centering counterpart of <see cref="CenterRow"/> for variable-height rows
    /// that ScrollIntoView leaves clipped at an edge.
    /// </summary>
    public static void EnsureRowFullyVisible(TableView tableView, object item)
    {
        AdjustScrollForRow(tableView, item, (rowTop, rowHeight, viewportHeight) =>
        {
            var rowBottom = rowTop + rowHeight;
            if (rowBottom > viewportHeight)
            {
                return rowBottom - viewportHeight; // pokes out the bottom -> scroll down
            }

            if (rowTop < 0)
            {
                return rowTop; // pokes out the top -> scroll up (negative)
            }

            return 0;
        });
    }

    /// <summary>
    /// Where <paramref name="item"/>'s row sits right now: its top edge in viewport coordinates
    /// (negative while scrolled into), or null when the row is not realized. Pair with
    /// <see cref="PlaceRowAtViewportTop"/> to put a row back where the user saw it after the
    /// grid has been rebuilt from scratch.
    /// </summary>
    public static double? GetRowViewportTop(TableView tableView, object item)
    {
        var scrollViewer = tableView.GetRowsScrollViewer();
        if (scrollViewer == null || scrollViewer.Viewport.Height <= 0)
        {
            return null;
        }

        if (tableView.ContainerFromItem(item) is not { } row || row.Bounds.Height <= 0)
        {
            return null;
        }

        return row.TranslatePoint(new Point(0, 0), ViewportOrigin(scrollViewer))?.Y;
    }

    /// <summary>
    /// Scrolls so <paramref name="item"/>'s row has its top edge at <paramref name="top"/>
    /// viewport pixels - the position <see cref="GetRowViewportTop"/> reported for the row that
    /// stood there before. Undo/redo replace every row object (and detach the ItemsSource on the
    /// way, which drops the offset to 0), so nothing else can keep the view still across them;
    /// this puts the restored row back at the same height instead of letting ScrollIntoView
    /// park it at the viewport edge (#14517).
    /// </summary>
    public static void PlaceRowAtViewportTop(TableView tableView, object item, double top)
    {
        AdjustScrollForRow(tableView, item, (rowTop, _, _) => rowTop - top);
    }

    /// <summary>
    /// Whether <paramref name="item"/>'s row is realized and entirely inside the viewport right
    /// now. Callers use it to leave the scroll offset alone when the row they are about to select
    /// is already on screen - deleting a line, for example, makes the next line current, and that
    /// line was visible right below the deleted one; jumping or re-centering the view for it only
    /// moves the rows out from under the user's eyes.
    /// </summary>
    public static bool IsRowFullyVisible(TableView tableView, object item)
    {
        var scrollViewer = tableView.GetRowsScrollViewer();
        if (scrollViewer == null || scrollViewer.Viewport.Height <= 0)
        {
            return false;
        }

        if (tableView.ContainerFromItem(item) is not { } row || row.Bounds.Height <= 0)
        {
            return false;
        }

        var rowTop = row.TranslatePoint(new Point(0, 0), ViewportOrigin(scrollViewer))?.Y;
        if (rowTop == null)
        {
            return false;
        }

        return rowTop.Value >= -0.5 && rowTop.Value + row.Bounds.Height <= scrollViewer.Viewport.Height + 0.5;
    }

    private static void AdjustScrollForRow(TableView tableView, object item, Func<double, double, double, double> computeDelta)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var scrollViewer = tableView.GetRowsScrollViewer();
            if (scrollViewer == null || scrollViewer.Viewport.Height <= 0)
            {
                return;
            }

            // The repair can recycle and re-realize containers, so it runs before the
            // target row's container is looked up.
            RepairTopAnchor(tableView, scrollViewer);

            if (tableView.ContainerFromItem(item) is not { } row || row.Bounds.Height <= 0)
            {
                return;
            }

            // Row top in viewport coordinates.
            var rowTop = row.TranslatePoint(new Point(0, 0), ViewportOrigin(scrollViewer))?.Y;
            if (rowTop == null)
            {
                return;
            }

            var delta = computeDelta(rowTop.Value, row.Bounds.Height, scrollViewer.Viewport.Height);
            if (Math.Abs(delta) < 1)
            {
                return;
            }

            var offset = scrollViewer.Offset;
            var newY = Math.Max(0, Math.Min(offset.Y + delta, scrollViewer.Extent.Height - scrollViewer.Viewport.Height));
            if (Math.Abs(newY - offset.Y) < 0.5)
            {
                return;
            }

            scrollViewer.Offset = new Vector(offset.X, newY);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Repairs a mis-anchored virtualizing panel: after a long jump towards the top the panel
    /// can end up with row 0 realized at a position estimated from the average row height
    /// instead of at the extent origin, leaving blank space above the first row while the
    /// scrollbar sits at the top (#13428). The blank space is part of the panel's own position
    /// estimate, so no offset change can remove it; what removes it is what users found by
    /// hand - scrolling away and back. Do exactly that, synchronously and invisibly: move the
    /// viewport far enough down that row 0 is recycled, then return to the top, and the panel
    /// re-anchors index 0 at position 0.
    /// </summary>
    private static void RepairTopAnchor(TableView tableView, ScrollViewer scrollViewer)
    {
        if (tableView.ContainerFromIndex(0) is not { } first || first.Bounds.Height <= 0)
        {
            return;
        }

        // Row 0's arranged position inside the virtualizing panel - anything above ~0 is
        // phantom space. Bounds is relative to the panel (the scrolled content), so the
        // column header sitting above the rows inside the ScrollViewer does not count.
        var gap = first.Bounds.Y;
        if (gap < 0.5)
        {
            return;
        }

        var away = Math.Min(scrollViewer.Extent.Height - scrollViewer.Viewport.Height,
            gap + first.Bounds.Height + 2 * scrollViewer.Viewport.Height);
        if (away <= 0.5)
        {
            return;
        }

        var offsetX = scrollViewer.Offset.X;
        scrollViewer.Offset = new Vector(offsetX, away);
        tableView.UpdateLayout();
        scrollViewer.Offset = new Vector(offsetX, 0);
        tableView.UpdateLayout();
    }

    /// <summary>
    /// Moves the selected rows within <paramref name="items"/> (see <see cref="ListReorder"/>)
    /// and leaves the same rows selected at their new positions, with the moved block
    /// scrolled into view.
    /// </summary>
    public static void MoveSelectedRows<TItem>(TableView tableView, ObservableCollection<TItem> items, ListMoveDirection direction)
        where TItem : class
    {
        var selected = tableView.SelectedItems?.OfType<TItem>().ToList();
        if (selected == null || selected.Count == 0)
        {
            return;
        }

        // The row the control treats as the selection anchor - restored first below so it
        // stays SelectedItem (view models bind their "current row" to that, not to SelectedItems).
        var anchor = tableView.SelectedItem as TItem;

        ListReorder.Move(items, selected.Select(items.IndexOf), direction);

        var remaining = new HashSet<TItem>(selected);
        var newIndices = new List<int>(selected.Count);
        for (var i = 0; i < items.Count && remaining.Count > 0; i++)
        {
            if (remaining.Remove(items[i]))
            {
                newIndices.Add(i);
            }
        }

        if (newIndices.Count == 0)
        {
            return;
        }

        // ObservableCollection.Move raises one CollectionChanged per row, and the selection
        // model's index bookkeeping does not survive a run of them intact - restore the
        // whole selection explicitly. The batch defers SelectionChanged to the end, so
        // SelectionMode.AlwaysSelected never sees the momentarily empty selection and
        // cannot force row 0 back in.
        tableView.Selection.BeginBatchUpdate();
        tableView.Selection.Clear();
        var anchorIndex = anchor != null ? items.IndexOf(anchor) : -1;
        if (anchorIndex >= 0)
        {
            tableView.Selection.Select(anchorIndex); // first Select after Clear sets SelectedIndex
        }

        foreach (var index in newIndices)
        {
            tableView.Selection.Select(index);
        }

        tableView.Selection.EndBatchUpdate();

        var edgeIndex = direction is ListMoveDirection.Up or ListMoveDirection.Top ? newIndices[0] : newIndices[^1];
        tableView.ScrollIntoView(items[edgeIndex]);
    }
}

/// <summary>
/// Drag-to-select for a TableView: press on a row and drag to select the range, with
/// accelerating auto-scroll when the pointer nears the top/bottom edge. The host owns
/// how a range becomes a selection (it may batch, keep its own anchor bookkeeping and
/// raise its own changed notifications) via <paramref name="applyRange"/>; this class
/// owns the pointer/timer state machine.
/// </summary>
/// <summary>
/// Turns a grid cell into a text editor in place: a click on the cell of the row that is
/// already selected swaps the display control for a TextBox holding the current text. Enter or
/// focus loss commits, Shift+Enter inserts a line break, Escape drops the edit. The first click
/// on a row only selects it (that click belongs to the grid), so editing never gets in the way
/// of plain row selection, and a double-click on the editor stays in the editor (word selection)
/// instead of reaching the grid's DoubleTapped. Used by AI review's After column and the
/// translation column of Auto-translate.
/// </summary>
public sealed class TableViewInlineTextEditor
{
    private readonly Border _cell;
    private readonly TableView _grid;
    private readonly Func<string> _getText;
    private readonly Action<string> _setText;
    private readonly Func<Control> _makeDisplay;
    private readonly Func<bool>? _canEdit;

    public bool IsEditing { get; private set; }

    /// <param name="cell">The cell's root; its Child is replaced while editing. Gets an I-beam cursor.</param>
    /// <param name="grid">The owning grid - only the selected row's cell opens the editor, and focus returns to the row afterwards.</param>
    /// <param name="getText">The current text the editor starts from.</param>
    /// <param name="setText">Called with the edited text on commit (only when it changed).</param>
    /// <param name="makeDisplay">Builds the read-only cell content; called initially, after every edit and from <see cref="Refresh"/>.</param>
    /// <param name="canEdit">Optional gate, e.g. "not while a translation is running".</param>
    /// <param name="hint">Optional tooltip, shown only when hints are enabled in the settings.</param>
    public TableViewInlineTextEditor(Border cell, TableView grid, Func<string> getText, Action<string> setText,
        Func<Control> makeDisplay, Func<bool>? canEdit = null, string? hint = null)
    {
        _cell = cell;
        _grid = grid;
        _getText = getText;
        _setText = setText;
        _makeDisplay = makeDisplay;
        _canEdit = canEdit;

        // A transparent background is what makes the empty part of the cell hit-testable.
        cell.Background ??= Brushes.Transparent;
        cell.Cursor = new Cursor(StandardCursorType.Ibeam);
        if (hint != null && Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(cell, hint);
        }

        cell.Child = makeDisplay();
        cell.PointerReleased += OnCellPointerReleased;
    }

    /// <summary>
    /// Rebuilds the read-only content from <paramref name="makeDisplay"/> - a no-op while the
    /// editor is open, so a model-side change never replaces the text being typed.
    /// </summary>
    public void Refresh()
    {
        if (!IsEditing)
        {
            _cell.Child = _makeDisplay();
        }
    }

    private void OnCellPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (IsEditing ||
            e.InitialPressMouseButton != MouseButton.Left ||
            _cell.DataContext == null ||
            !ReferenceEquals(_grid.SelectedItem, _cell.DataContext) ||
            _canEdit?.Invoke() == false)
        {
            return;
        }

        IsEditing = true;
        var textBox = new TextBox
        {
            Text = _getText(),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 0,
            Padding = new Thickness(4, 2),
        };

        void Finish(bool commit)
        {
            if (!IsEditing)
            {
                return;
            }

            IsEditing = false;
            if (commit && textBox.Text != null && textBox.Text != _getText())
            {
                _setText(textBox.Text);
            }

            _cell.Child = _makeDisplay();
            TableViewExtras.FocusRow(_grid);
        }

        textBox.LostFocus += (_, _) => Finish(commit: true);
        textBox.DoubleTapped += (_, e2) => e2.Handled = true;
        textBox.AddHandler(InputElement.KeyDownEvent, (object? _, KeyEventArgs e2) =>
        {
            if (e2.Key == Key.Escape)
            {
                e2.Handled = true;
                Finish(commit: false);
            }
            else if (e2.Key == Key.Enter && e2.KeyModifiers == KeyModifiers.None)
            {
                e2.Handled = true;
                Finish(commit: true);
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        _cell.Child = textBox;
        textBox.Focus();
        textBox.SelectAll();
        e.Handled = true;
    }
}

public sealed class TableViewDragSelect
{
    private const double AutoScrollEdgeSize = 28;
    private const double AutoScrollAccelerationPixels = 18;
    private const int AutoScrollMaxStep = 16;

    private readonly TableView _tableView;

    /// <summary>(anchorIndex, currentIndex) - replace the selection with that range.</summary>
    private readonly Action<int, int> _applyRange;

    private int _startIndex = -1;
    private int _lastIndex = -1;
    private int _autoScrollDirection;
    private int _autoScrollStep = 1;
    private DispatcherTimer? _autoScrollTimer;

    public TableViewDragSelect(TableView tableView, Action<int, int> applyRange)
    {
        _tableView = tableView;
        _applyRange = applyRange;
    }

    /// <summary>True once the pointer has moved to another row during the current press.</summary>
    public bool HasMoved { get; private set; }

    /// <summary>Arms a potential drag-select from a plain left press on the given row.</summary>
    public void Arm(int rowIndex)
    {
        _startIndex = rowIndex;
        _lastIndex = rowIndex;
    }

    /// <summary>Resets all state (e.g. on pointer press, before re-arming).</summary>
    public void Reset()
    {
        StopAutoScroll();
        _startIndex = -1;
        _lastIndex = -1;
        HasMoved = false;
    }

    public void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_startIndex < 0)
        {
            return;
        }

        if (!e.GetCurrentPoint(_tableView).Properties.IsLeftButtonPressed)
        {
            End(e);
            return;
        }

        var position = e.GetPosition(_tableView);
        UpdateAutoScroll(position);

        var currentIndex = TableViewExtras.GetRowIndexFromPoint(_tableView, position);
        if (currentIndex < 0)
        {
            return;
        }

        var wasDragging = HasMoved;
        DragTo(currentIndex);
        if (HasMoved)
        {
            if (!wasDragging && sender is Control control)
            {
                e.Pointer.Capture(control);
            }

            e.Handled = true;
        }
    }

    public void End(PointerEventArgs e)
    {
        StopAutoScroll();
        if (_startIndex >= 0)
        {
            e.Pointer.Capture(null);
        }

        _startIndex = -1;
        _lastIndex = -1;
    }

    private void DragTo(int currentIndex)
    {
        var itemCount = _tableView.ItemCount;
        if (_startIndex < 0 || currentIndex < 0 || currentIndex >= itemCount)
        {
            return;
        }

        _lastIndex = currentIndex;

        if (currentIndex == _startIndex && !HasMoved)
        {
            return;
        }

        HasMoved = true;
        _applyRange(_startIndex, currentIndex);
    }

    private void UpdateAutoScroll(Point position)
    {
        if (_tableView.Bounds.Height <= 0)
        {
            StopAutoScroll();
            return;
        }

        if (position.Y < AutoScrollEdgeSize)
        {
            StartAutoScroll(-1, AutoScrollEdgeSize - position.Y);
        }
        else if (position.Y > _tableView.Bounds.Height - AutoScrollEdgeSize)
        {
            StartAutoScroll(1, position.Y - (_tableView.Bounds.Height - AutoScrollEdgeSize));
        }
        else
        {
            StopAutoScroll();
        }
    }

    private void StartAutoScroll(int direction, double distanceFromEdge)
    {
        if (_lastIndex < 0 || _tableView.ItemCount == 0)
        {
            return;
        }

        _autoScrollDirection = direction;
        var step = 1 + (int)Math.Floor(Math.Max(0, distanceFromEdge) / AutoScrollAccelerationPixels);
        _autoScrollStep = Math.Clamp(step, 1, AutoScrollMaxStep);

        if (_autoScrollTimer != null)
        {
            if (!_autoScrollTimer.IsEnabled)
            {
                _autoScrollTimer.Start();
            }

            return;
        }

        _autoScrollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(80),
        };
        _autoScrollTimer.Tick += (_, _) => AutoScrollTick();
        _autoScrollTimer.Start();
    }

    private void StopAutoScroll()
    {
        _autoScrollDirection = 0;
        _autoScrollStep = 1;
        _autoScrollTimer?.Stop();
    }

    private void AutoScrollTick()
    {
        if (_startIndex < 0 || _autoScrollDirection == 0)
        {
            StopAutoScroll();
            return;
        }

        var itemCount = _tableView.ItemCount;
        if (itemCount == 0)
        {
            StopAutoScroll();
            return;
        }

        var nextIndex = Math.Clamp(_lastIndex + _autoScrollDirection * _autoScrollStep, 0, itemCount - 1);
        if (nextIndex == _lastIndex)
        {
            StopAutoScroll();
            return;
        }

        DragTo(nextIndex);
        _tableView.ScrollIntoView(nextIndex);
    }
}
