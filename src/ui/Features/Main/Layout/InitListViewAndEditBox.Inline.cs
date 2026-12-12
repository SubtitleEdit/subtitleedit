using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

public static partial class InitListViewAndEditBox
{
    /// <summary>
    /// "Inline editing" text box position (prototype): the subtitle text box is not docked
    /// below/above the grid but floated over the Text cell of the selected row, so the text is
    /// edited right where it is shown - and in translator mode the original text box likewise
    /// over the Original text cell (#17329). They are still the one and only
    /// <see cref="MainViewModel.EditTextBox"/> and <see cref="MainViewModel.EditTextBoxOriginal"/>,
    /// so every command, shortcut and binding that works on the docked text boxes keeps working.
    /// The overlay follows the row on selection change, scrolling, column resize and row growth
    /// (all of which end in a layout pass), and hides when the row is not realized, scrolled out
    /// of view, or when several rows are selected.
    /// </summary>
    internal static void AttachInlineTextEditor(MainViewModel vm, Grid mainGrid, TableView subtitleGrid, Control textEditor, Control originalTextEditor)
    {
        // Canvas without a background: only the editors themselves take pointer input, the
        // rest of the grid underneath stays clickable.
        var overlay = new Canvas { ClipToBounds = true };
        Grid.SetRow(overlay, 0);
        mainGrid.Children.Add(overlay);

        // The working text over the Text cell, and - in translator mode - the original over the
        // Original text cell (#17329). The original only floats while it may be edited: an
        // original opened as a read-only reference keeps showing the plain cell text.
        var editors = new[]
        {
            // Only the Text cell has an error background (too long/wide, too many lines, custom
            // rules), so only that editor shows it as a border (#17394).
            AttachInlineEditorHost(subtitleGrid, overlay, textEditor, SubtitleGridColumnKeys.Text, () => true,
                new Binding($"{nameof(MainViewModel.SelectedSubtitle)}.{nameof(SubtitleLineViewModel.TextBackgroundBrush)}")
                {
                    Source = vm,
                    Mode = BindingMode.OneWay,
                    Converter = InlineEditorErrorBorderBrushConverter.Instance,
                    FallbackValue = Brushes.Transparent,
                    TargetNullValue = Brushes.Transparent,
                }),
            AttachInlineEditorHost(subtitleGrid, overlay, originalTextEditor, SubtitleGridColumnKeys.OriginalText,
                () => vm.ShowColumnOriginalText && !vm.IsOriginalReadOnly, errorBorderBrush: null),
        };

        void UpdateAll()
        {
            foreach (var editor in editors)
            {
                editor.Update();
            }
        }

        // A single click on the Text or Original text cell of any row selects it and starts
        // editing there, caret where the user clicked. The click waits out the double-click
        // time so a double-click still runs the grid double-click action. Which cell the click
        // hit is decided when the timer fires - by then the editors have moved onto the newly
        // selected row, so their bounds are that row's cells. Shift/Ctrl clicks (multi-select)
        // never edit. The keyboard way in is the existing Enter key action / "Focus text box"
        // shortcuts.
        var pressedForEdit = false;
        Point pressPoint = default;
        IDisposable? beginEditTimer = null;
        var dropHost = vm.SubtitleGridDropHost!;
        dropHost.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            beginEditTimer?.Dispose();
            pressPoint = e.GetPosition(overlay);

            // A press inside an editor that already has focus is the editor's own (caret,
            // selection), not a click to start editing.
            pressedForEdit = !editors.Any(editor => editor.Host.IsHitTestVisible && editor.Host.Bounds.Contains(pressPoint)) &&
                             e.GetCurrentPoint(overlay).Properties.IsLeftButtonPressed &&
                             e.KeyModifiers == KeyModifiers.None;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        dropHost.AddHandler(InputElement.TappedEvent, (_, _) =>
        {
            if (!pressedForEdit)
            {
                return;
            }

            pressedForEdit = false;
            var point = pressPoint;
            beginEditTimer?.Dispose();
            beginEditTimer = DispatcherTimer.RunOnce(() =>
            {
                var editor = editors.FirstOrDefault(editor => editor.Host.IsVisible && editor.Host.Bounds.Contains(point));
                if (editor != null)
                {
                    BeginInlineEdit(editor.Editor, overlay, point);
                }
            }, TimeSpan.FromMilliseconds(300));
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        dropHost.AddHandler(InputElement.DoubleTappedEvent, (_, _) =>
        {
            pressedForEdit = false;
            beginEditTimer?.Dispose();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        // LayoutUpdated covers scrolling, column resize and the row growing while typing; it
        // is cheap here because nothing is written unless the rectangle changed.
        subtitleGrid.LayoutUpdated += (_, _) => UpdateAll();
        subtitleGrid.SelectionChanged += (_, _) => Dispatcher.UIThread.Post(UpdateAll, DispatcherPriority.Render);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.IsOriginalReadOnly) or nameof(MainViewModel.ShowColumnOriginalText))
            {
                Dispatcher.UIThread.Post(UpdateAll, DispatcherPriority.Render);
            }
        };
    }

    private sealed class InlineEditorHost
    {
        public required Control Editor { get; init; }
        public required Border Host { get; init; }
        public required Action Update { get; init; }
    }

    /// <summary>
    /// Floats <paramref name="editor"/> over the <paramref name="columnKey"/> cell of the selected
    /// row while <paramref name="isEnabled"/> says so. <paramref name="errorBorderBrush"/> (if any)
    /// colors the border around the editor, so a cell error stays visible while it is covered.
    /// </summary>
    private static InlineEditorHost AttachInlineEditorHost(TableView subtitleGrid, Canvas overlay, Control editor, string columnKey, Func<bool> isEnabled, BindingBase? errorBorderBrush)
    {
        // The host border is always there (transparent without an error), so the text never
        // jumps or re-wraps when an error appears or disappears while typing. It replaces part
        // of the text box padding, keeping the text inset (4 px horizontal, 1 px vertical) and
        // the editor height the same as without the border.
        var errorBorderThickness = new Thickness(2, 1);
        if (editor is TextBox textBox)
        {
            // Same font size as the grid so the text does not jump when the editor appears.
            textBox.FontSize = Se.Settings.Appearance.SubtitleGridFontSize;
            textBox.MinHeight = 0;
            textBox.Padding = new Thickness(2, 0);
        }

        editor.Margin = new Thickness(0);

        var host = new Border
        {
            Child = editor,
            IsVisible = false,
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 6, OffsetY = 2, Color = Color.FromArgb(80, 0, 0, 0) }),
            BorderThickness = errorBorderThickness,
            BorderBrush = Brushes.Transparent,
            CornerRadius = new CornerRadius(4),
        };
        if (errorBorderBrush != null)
        {
            host.Bind(Border.BorderBrushProperty, errorBorderBrush);
        }

        overlay.Children.Add(host);

        // The editor only takes the mouse while it has keyboard focus. Until then clicks fall
        // through to the grid row underneath, so the subtitle grid single/double-click actions
        // (go to video position, play, focus text box, ...) work on the cell too - and the
        // second click of a double-click is not swallowed by the editor that just moved onto
        // the newly selected row. The "focus text box" actions are what put it into edit mode.
        host.IsHitTestVisible = false;
        editor.PropertyChanged += (_, e) =>
        {
            if (e.Property == InputElement.IsKeyboardFocusWithinProperty)
            {
                host.IsHitTestVisible = editor.IsKeyboardFocusWithin;
            }
        };

        // The Fluent text box background is translucent, so the cell text under the editor is
        // hidden (not removed - the row keeps its height) while the editor covers it.
        TextBlock? hiddenCellText = null;
        void HideCellText(TextBlock? textBlock)
        {
            if (ReferenceEquals(hiddenCellText, textBlock))
            {
                return;
            }

            if (hiddenCellText != null)
            {
                hiddenCellText.Opacity = 1;
            }

            hiddenCellText = textBlock;
            if (hiddenCellText != null)
            {
                hiddenCellText.Opacity = 0;
            }
        }

        // Escape goes back to the grid, so arrow keys move between lines again.
        editor.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                TableViewExtras.FocusRow(subtitleGrid);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        Rect? lastRect = null;
        void Update()
        {
            TextBlock? cellText = null;
            var rect = isEnabled() ? GetInlineEditorRect(subtitleGrid, overlay, columnKey, out cellText) : null;
            HideCellText(cellText);
            if (rect == lastRect)
            {
                return;
            }

            lastRect = rect;
            if (rect is not { } r)
            {
                host.IsVisible = false;
                return;
            }

            Canvas.SetLeft(host, r.X);
            Canvas.SetTop(host, r.Y);
            host.Width = r.Width;
            host.MinHeight = r.Height;
            host.IsVisible = true;
        }

        return new InlineEditorHost { Editor = editor, Host = host, Update = Update };
    }

    /// <summary>
    /// Focuses the inline editor with the caret at <paramref name="overlayPoint"/> (the click
    /// position), or at the end of the text when there is no point.
    /// </summary>
    private static void BeginInlineEdit(Control textEditor, Visual overlay, Point? overlayPoint)
    {
        if (!textEditor.IsEffectivelyVisible || textEditor is not TextBox textBox)
        {
            return;
        }

        textBox.Focus();
        var length = textBox.Text?.Length ?? 0;
        var caret = length;
        if (overlayPoint is { } p &&
            textBox.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } presenter &&
            overlay.TranslatePoint(p, presenter) is { } local)
        {
            var hit = presenter.TextLayout.HitTestPoint(local);
            caret = Math.Clamp(hit.TextPosition + (hit.IsTrailing ? 1 : 0), 0, length);
        }

        textBox.SelectionStart = caret;
        textBox.SelectionEnd = caret;
        textBox.CaretIndex = caret;
    }

    private static Rect? GetInlineEditorRect(TableView subtitleGrid, Visual overlay, string columnKey, out TextBlock? cellText)
    {
        cellText = null;
        var item = subtitleGrid.SelectedItem;
        if (item == null || subtitleGrid.SelectedItems is { Count: > 1 })
        {
            return null;
        }

        if (subtitleGrid.ContainerFromItem(item) is not Control row || !row.IsEffectivelyVisible || row.Bounds.Height <= 0)
        {
            return null;
        }

        // The column's cell - its TextBlock is tagged with the column key.
        var textBlock = row.GetVisualDescendants()
            .OfType<TextBlock>()
            .FirstOrDefault(t => Equals(t.Tag, columnKey));
        var cell = textBlock?.Parent as Control ?? textBlock;
        if (cell == null || !cell.IsEffectivelyVisible || cell.Bounds.Width <= 0)
        {
            return null;
        }

        var transform = cell.TransformToVisual(overlay);
        if (transform == null)
        {
            return null;
        }

        // In a mirrored grid the cell's local origin maps to its right edge on the overlay.
        var rect = new Rect(cell.Bounds.Size).TransformToAABB(transform.Value);

        // Hide while the row is (partly) scrolled out of the rows viewport - otherwise the
        // editor would float over the column header or past the last visible row.
        var scrollViewer = subtitleGrid.GetRowsScrollViewer();
        if (scrollViewer != null)
        {
            var viewportTopLeft = scrollViewer.TranslatePoint(new Point(0, 0), overlay);
            if (viewportTopLeft is { } v)
            {
                var viewportBottom = v.Y + scrollViewer.Viewport.Height;
                if (rect.Top < v.Y - 0.5 || rect.Bottom > viewportBottom + 0.5)
                {
                    return null;
                }
            }
        }

        cellText = textBlock;
        return rect;
    }
}
