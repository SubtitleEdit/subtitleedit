using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.VisualTree;
using System;
using System.Linq;

namespace Nikse.SubtitleEdit.Logic;

public static partial class UiUtil
{
    private static bool _fluent2HeaderHandlerRegistered;

    /// <summary>
    /// Makes Fluent 2's TableView cheaper and fits it to SE's own grid lines. Call once at startup
    /// (safe to call again; a test app or a grid created first also triggers it).
    /// <list type="bullet">
    /// <item>Installs <see cref="LeanTableViewRowTheme"/> as the app-wide TableViewRow theme. Fluent
    /// 2's own row template is eight visuals deep with ~20 state styles per row, which made grid
    /// scrolling ~20% slower than under Fluent 1; the lean theme keeps its colours and states in
    /// two visuals and seven styles.</item>
    /// <item>Removes the line Fluent 2 draws under the header row (PART_HeaderRow): SE's header
    /// theme (<see cref="TableViewColumnHeaderTheme"/>) draws that line itself, so it would be
    /// doubled and push the first row down 1px. The template sets it as a template value, which
    /// outranks styles, so it is cleared as each TableView template is applied.</item>
    /// </list>
    /// </summary>
    public static void ApplyFluent2TableViewTheme(Application? application)
    {
        if (application != null && !application.Resources.ContainsKey(typeof(TableViewRow)))
        {
            application.Resources[typeof(TableViewRow)] = LeanTableViewRowTheme;
        }

        if (_fluent2HeaderHandlerRegistered)
        {
            return;
        }

        _fluent2HeaderHandlerRegistered = true;
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<TableView>((_, e) =>
        {
            if (e.NameScope.Find<Border>("PART_HeaderRow") is { } headerRow)
            {
                headerRow.BorderThickness = new Thickness(0);
            }

            // Fluent 2 reserves at least 40 DIPs even for a single short line (#17809).
            // Let the tallest header set the height, including its font and padding.
            if (e.NameScope.Find<ScrollViewer>("PART_HeaderScroller")?.Content is TableViewColumnHeadersPresenter headers)
            {
                headers.MinHeight = 0;
            }
        });
    }

    private static Setter DynamicSetter(AvaloniaProperty property, string resourceKey) =>
        new(property, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(resourceKey));

    private static Style RowBorderState(Func<Selector?, Selector> selector, string backgroundKey) =>
        new(x => selector(x.Nesting()).Template().OfType<Border>().Name("RootBorder"))
        {
            Setters = { DynamicSetter(Border.BackgroundProperty, backgroundKey) },
        };

    /// <summary>
    /// TableViewRow theme in a lean template: RootBorder > cells, with the text colour set on the
    /// border instead of through an extra ContentPresenter, and no GridLineBorder (SE draws grid
    /// lines on the cells). Uses Fluent 2's row colours, but selection fills the whole row with the
    /// accent list brushes like Fluent 1 did, instead of Fluent 2's faint tint plus a small pill.
    /// Fluent 2 uses the same foreground for every state except disabled, so one foreground setter
    /// plus a disabled style covers it. Part names match Fluent 2's.
    /// </summary>
    private static readonly ControlTheme LeanTableViewRowTheme = new(typeof(TableViewRow))
    {
        Setters =
        {
            DynamicSetter(TemplatedControl.BackgroundProperty, "TabularSurfaceRowBackground"),
            DynamicSetter(TemplatedControl.ForegroundProperty, "TabularSurfaceRowForeground"),
            DynamicSetter(Layoutable.MinHeightProperty, "TableViewRowMinHeight"),
            new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
            new Setter(TemplatedControl.TemplateProperty, LeanTableViewRowTemplate),
        },
        Children =
        {
            RowBorderState(x => x.Class(":pointerover"), "TabularSurfaceRowBackgroundPointerOver"),
            RowBorderState(x => x.Class(":pressed"), "TabularSurfaceRowBackgroundPressed"),
            RowBorderState(x => x.Class(":selected"), "SystemControlHighlightListAccentLowBrush"),
            RowBorderState(x => x.Class(":selected").Class(":pointerover"), "SystemControlHighlightListAccentMediumBrush"),
            RowBorderState(x => x.Class(":selected").Class(":pressed"), "SystemControlHighlightListAccentHighBrush"),
            RowBorderState(x => x.Class(":disabled"), "TabularSurfaceRowBackgroundDisabled"),
            new Style(x => x.Nesting().Class(":disabled"))
            {
                Setters = { DynamicSetter(TemplatedControl.ForegroundProperty, "TabularSurfaceRowForegroundDisabled") },
            },
        },
    };

    private static FuncControlTemplate<TableViewRow> LeanTableViewRowTemplate => new((_, scope) =>
    {
        var cells = new TableViewCellsPresenter
        {
            Name = "PART_CellsPresenter",
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        scope.Register(cells.Name, cells);

        var root = new Border
        {
            Name = "RootBorder",
            Child = cells,
            [!Border.BackgroundProperty] = new TemplateBinding(TemplatedControl.BackgroundProperty),
            [!Decorator.PaddingProperty] = new TemplateBinding(TemplatedControl.PaddingProperty),
            [!Avalonia.Controls.Documents.TextElement.ForegroundProperty] = new TemplateBinding(TemplatedControl.ForegroundProperty),
        };
        scope.Register(root.Name, root);
        return root;
    });

    /// <summary>
    /// Makes <see cref="TableView"/> rows tight to their cells. TableViewRow is a ListBoxItem
    /// and its default padding sits *outside* the cells, so cell borders would be drawn inside
    /// the row - horizontal lines floating above the row edge and vertical lines broken into
    /// one segment per row instead of continuous columns. The cells carry the inset instead
    /// (see the cell themes above). Call this on any TableView using those cell themes.
    /// </summary>
    public static void ApplyTableViewRowStyle(TableView tableView)
    {
        tableView.Styles.Add(new Style(x => x.OfType<TableViewRow>())
        {
            Setters =
            {
                new Setter(TableViewRow.PaddingProperty, new Thickness(0)),
                new Setter(TableViewRow.MinHeightProperty, 0.0),
            }
        });

        ApplyFluent2TableViewTheme(Application.Current);

        // TableView's template wraps the header in a Border with hard-coded 6,9,6,12 padding
        // while rows sit flush against the control edge. Left alone the header's column border
        // lands 6px right of the cell borders below it, and its bottom line floats 12px above
        // the first row. The Border is an unnamed template part, so it can't be reached by a
        // selector - zero its padding once the template is applied.
        tableView.Loaded += (_, _) =>
        {
            var headersPresenter = tableView.GetVisualDescendants()
                .OfType<TableViewColumnHeadersPresenter>()
                .FirstOrDefault();
            if (headersPresenter?.GetVisualParent() is Border headerBorder)
            {
                headerBorder.Padding = new Thickness(0);
            }
        };
    }
}
