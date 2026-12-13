using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using System;
using System.Collections.Generic;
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
