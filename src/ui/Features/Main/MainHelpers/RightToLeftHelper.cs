using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Controls.SyntaxTextEditorControl;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Main.MainHelpers;

internal static class RightToLeftHelper
{
    internal static void SetRightToLeftForDataGridAndText(Window window)
    {
        var flowDirection = Se.Settings.Appearance.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        SetFlowDirectionRecursive(window, flowDirection);
    }

    /// <summary>
    /// A text control follows its content in either mode: text with right to left
    /// letters (Arabic, Hebrew, and so on) flows right to left, text in a left to
    /// right script (for example a Turkish or English original subtitle) flows
    /// left to right. The layout itself still follows only the mode toggle; this
    /// governs text direction inside a control. Empty controls keep the requested
    /// direction so typing starts on the side matching the active mode.
    /// </summary>
    internal static FlowDirection GetContentDirection(string? text, FlowDirection requested)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return requested;
        }

        return LanguageAutoDetect.ContainsRightToLeftLetter(text)
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;
    }

    private static readonly AttachedProperty<FlowDirection?> TextDirectionOverrideProperty =
        AvaloniaProperty.RegisterAttached<TextBox, FlowDirection?>("TextDirectionOverride", typeof(RightToLeftHelper));

    private static FlowDirection GetTextBoxDirection(TextBox box, FlowDirection requested)
    {
        if (!Se.Settings.General.AllowCtrlShiftToChangeTextDirection)
        {
            box.ClearValue(TextDirectionOverrideProperty);
        }

        return box.GetValue(TextDirectionOverrideProperty) ?? GetContentDirection(box.Text, requested);
    }

    // Follow the subtitle until the user chooses a direction for this editor (#16424).
    internal static void FollowContentDirection(TextBox textBox)
    {
        textBox.Classes.Add("subtitle-editor");
        textBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                var requested = Se.Settings.Appearance.RightToLeft
                    ? FlowDirection.RightToLeft
                    : FlowDirection.LeftToRight;
                textBox.FlowDirection = GetTextBoxDirection(textBox, requested);
            }
        };

        // Remember the Shift side even when Ctrl is pressed second. Wait for release so
        // Ctrl+Shift+S and other shortcuts (including ones handled by the window) cancel it.
        FlowDirection? shiftDirection = null;
        var pending = false;
        textBox.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            shiftDirection = e.Key switch
            {
                Key.LeftShift => FlowDirection.LeftToRight,
                Key.RightShift => FlowDirection.RightToLeft,
                Key.LeftCtrl or Key.RightCtrl => shiftDirection,
                _ => null,
            };
            pending = e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        textBox.AddHandler(InputElement.KeyUpEvent, (_, e) =>
        {
            if (Se.Settings.General.AllowCtrlShiftToChangeTextDirection && pending && shiftDirection is { } direction &&
                e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl)
            {
                textBox.SetValue(TextDirectionOverrideProperty, direction);
                textBox.FlowDirection = direction;
            }

            shiftDirection = null;
            pending = false;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        textBox.LostFocus += (_, _) => shiftDirection = null;
    }

    private const string MirroredTag = "mirrored";

    /// <summary>True when <see cref="MirrorTextEditGrid"/> has mirrored the text edit grid for right to left.</summary>
    internal static bool IsTextEditGridMirrored(Grid grid) => Equals(grid.Tag, MirroredTag);

    /// <summary>
    /// Mirrors the main text edit grid so the current and original text boxes keep
    /// matching the mirrored subtitle grid columns (issue #12249). Setting
    /// FlowDirection on a grid does not rearrange its children, so the columns are
    /// swapped for real: the column definitions are reversed (the original column's
    /// width binding travels with its definition object) and every child is
    /// remapped to the mirrored column index. Idempotent via the grid's Tag.
    /// </summary>
    private static void MirrorTextEditGrid(Grid grid, FlowDirection flowDirection)
    {
        var wantMirrored = flowDirection == FlowDirection.RightToLeft;
        if (wantMirrored == IsTextEditGridMirrored(grid))
        {
            return;
        }

        grid.Tag = wantMirrored ? MirroredTag : null;

        var definitions = grid.ColumnDefinitions.ToList();
        grid.ColumnDefinitions.Clear();
        definitions.Reverse();
        foreach (var definition in definitions)
        {
            grid.ColumnDefinitions.Add(definition);
        }

        var last = definitions.Count - 1;
        foreach (var child in grid.Children)
        {
            // A child spanning columns (layout 14's tag chips) keeps its span: its last column becomes its first.
            Grid.SetColumn(child, last - Grid.GetColumn(child) - (Grid.GetColumnSpan(child) - 1));

            // Keep horizontal margins (the gap between the two text boxes) on the inner side.
            var margin = child.Margin;
            if (margin.Left != margin.Right)
            {
                child.Margin = new Thickness(margin.Right, margin.Top, margin.Left, margin.Bottom);
            }
        }
    }

    /// <summary>
    /// Re-run the direction converter on visible cells. Newly realized rows read the
    /// current setting when bound. Detaching ItemsSource during startup can leave
    /// SelectedItem stuck on the first row even as the highlight moves (#18051).
    /// </summary>
    internal static void RefreshDataGridBindings(TableView? grid)
    {
        if (grid == null)
        {
            return;
        }

        foreach (var container in grid.GetRealizedContainers())
        {
            if (container.DataContext is SubtitleLineViewModel line)
            {
                line.RefreshTextRendering();
            }
        }
    }

    private static void SetFlowDirectionRecursive(Visual visual, FlowDirection flowDirection)
    {
        if (visual is ComboBox)
        {
            return;
        }

        if (visual is NumericUpDown)
        {
            return;
        }

        if (visual is TimeCodeUpDown)
        {
            return;
        }

        if (visual is SecondsUpDown)
        {
            return;
        }

        if (visual is TableView tableView)
        {
            tableView.FlowDirection = flowDirection;
        }
        else if (visual is Grid grid && grid.Name == "SubtitleTextEditGrid")
        {
            MirrorTextEditGrid(grid, flowDirection);
        }
        else if (visual is TextBox textBox)
        {
            textBox.FlowDirection = GetTextBoxDirection(textBox, flowDirection);
        }
        else if (visual is SyntaxTextView sourceView)
        {
            sourceView.FlowDirection = GetContentDirection(sourceView.Document.GetLine(0), flowDirection);
        }

        foreach (var child in visual.GetVisualChildren())
        {
            SetFlowDirectionRecursive(child, flowDirection);
        }
    }
}
