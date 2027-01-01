using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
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
    private static bool _textDirectionHandlersRegistered;

    /// <summary>
    /// Makes every text box and every right-to-left text block in the app follow its
    /// content, in either mode, for its whole lifetime. Idempotent - safe to call
    /// again (e.g. from tests).
    ///
    /// The main subtitle editors and the bound grid cells already did this, but
    /// dialog boxes did not: the window pass in
    /// <see cref="SetRightToLeftForDataGridAndText"/> runs once, only in right-to-left
    /// mode, and before the window is shown - when it has no visual children yet, so
    /// the walk reaches nothing. Persian text with a zero-width non-joiner (for
    /// example نیم‌فاصله) therefore rendered with its segments swapped in Find,
    /// Multiple Replace and every other dialog, however the mode was set. A class
    /// handler also covers controls that only exist later: the inner text box of an
    /// AutoCompleteBox or an editable ComboBox, inline cell editors, menu and
    /// drop-down items, and text whose script changes while typing.
    /// </summary>
    internal static void RegisterTextDirectionHandlers()
    {
        if (_textDirectionHandlersRegistered)
        {
            return;
        }

        _textDirectionHandlersRegistered = true;

        TextBox.TextProperty.Changed.AddClassHandler<TextBox>((box, _) => ApplyTextBoxDirection(box));
        Control.LoadedEvent.AddClassHandler<TextBox>((box, _) => ApplyTextBoxDirection(box));

        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((block, _) => ApplyTextBlockDirection(block));
        TextBlock.InlinesProperty.Changed.AddClassHandler<TextBlock>((block, _) => ApplyTextBlockDirection(block));
        Control.LoadedEvent.AddClassHandler<TextBlock>((block, _) => ApplyTextBlockDirection(block));
        Run.TextProperty.Changed.AddClassHandler<Run>((run, e) => OnRunTextChanged(run, e));
        Span.InlinesProperty.Changed.AddClassHandler<Span>((span, e) => OnSpanInlinesChanged(span, e));
    }

    private static FlowDirection ModeDirection =>
        Se.Settings.Appearance.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    // File paths keep left-to-right component order even when a folder name
    // is right-to-left: one Persian folder must not move the file name to
    // the far left and the root slash to the far right. Path controls opt
    // out through KeepLeftToRight, and path-shaped content is also detected
    // so editable path fields stay left-to-right without extra wiring.
    private static readonly AttachedProperty<bool> KeepLeftToRightProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("KeepLeftToRight", typeof(RightToLeftHelper));

    internal static T KeepLeftToRight<T>(this T control) where T : Control
    {
        control.SetValue(KeepLeftToRightProperty, true);
        control.FlowDirection = FlowDirection.LeftToRight;
        return control;
    }

    private static bool IsFilePath(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed.StartsWith('/') ||
            trimmed.StartsWith(@"\\", StringComparison.Ordinal) ||
            trimmed.StartsWith("~/", StringComparison.Ordinal) ||
            trimmed.StartsWith("./", StringComparison.Ordinal) ||
            trimmed.StartsWith("../", StringComparison.Ordinal) ||
            (trimmed.Length > 2 && char.IsAsciiLetter(trimmed[0]) && trimmed[1] == ':' &&
             trimmed[2] is '\\' or '/'))
        {
            return true;
        }

        // A URL embedded in a subtitle must not set the direction of the whole line.
        var separator = trimmed.IndexOf("://", StringComparison.Ordinal);
        return separator > 0 && Uri.CheckSchemeName(trimmed[..separator]) && !trimmed.Any(char.IsWhiteSpace);
    }

    private static void ApplyTextBoxDirection(TextBox box)
    {
        var direction = GetTextBoxDirection(box, ModeDirection);
        if (box.FlowDirection != direction)
        {
            box.FlowDirection = direction;
        }
    }

    // Marks a text block this helper has flipped once, so it keeps following its
    // content when the text later becomes left-to-right or empty. Blocks that never
    // held right-to-left text are left completely alone: English labels, time codes
    // and other left-to-right display text keep whatever direction they were given.
    private static readonly AttachedProperty<bool> DirectionFollowsContentProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, bool>("DirectionFollowsContent", typeof(RightToLeftHelper));

    private static void ApplyTextBlockDirection(TextBlock block)
    {
        WatchInlines(block);

        var state = GetState(block);
        if (block.GetValue(KeepLeftToRightProperty) || IsFilePath(block.Text))
        {
            block.SetValue(DirectionFollowsContentProperty, true);
            if (block.FlowDirection != FlowDirection.LeftToRight)
            {
                block.FlowDirection = FlowDirection.LeftToRight;
            }

            return;
        }

        var hasRightToLeftText = state.RightToLeftRuns > 0 ||
            (!string.IsNullOrEmpty(block.Text) && LanguageAutoDetect.ContainsRightToLeftLetter(block.Text));
        if (!hasRightToLeftText && !block.GetValue(DirectionFollowsContentProperty))
        {
            return;
        }

        block.SetValue(DirectionFollowsContentProperty, true);
        var hasNonWhitespaceText = state.NonWhitespaceRuns > 0 || !string.IsNullOrWhiteSpace(block.Text);
        var direction = hasRightToLeftText
            ? FlowDirection.RightToLeft
            : hasNonWhitespaceText
                ? FlowDirection.LeftToRight
                : ModeDirection;
        if (block.FlowDirection != direction)
        {
            block.FlowDirection = direction;
        }
    }

    // Inline content is tracked incrementally: previews such as
    // RegexRulesWindow.RenderSegments add runs one by one, so rescanning every
    // run on each addition is quadratic in the preview length. Only the runs
    // that were added, removed or edited are examined; the counts below say
    // whether the block holds right-to-left or any non-whitespace run text.
    // Inline-only content leaves TextBlock.Text empty, so the runs themselves
    // decide: Latin runs are left-to-right content, and only empty or
    // whitespace-only content falls back to the mode.
    private sealed class InlineState
    {
        public int RightToLeftRuns;
        public int NonWhitespaceRuns;
        public readonly HashSet<Run> Runs = new();
        public InlineCollection? RootInlines;
    }

    private static readonly ConditionalWeakTable<TextBlock, InlineState> States = new();
    private static readonly ConditionalWeakTable<InlineCollection, TextBlock> WatchedInlines = new();
    private static readonly ConditionalWeakTable<Run, TextBlock> RunOwners = new();
    private static readonly ConditionalWeakTable<Span, TextBlock> SpanOwners = new();

    private static InlineState GetState(TextBlock block) => States.GetOrCreateValue(block);

    private static void WatchInlines(TextBlock block)
    {
        var state = GetState(block);
        if (!ReferenceEquals(state.RootInlines, block.Inlines))
        {
            // The whole collection was replaced: its runs no longer belong
            // to the block, so stop counting them before watching the new one.
            if (state.RootInlines != null)
            {
                foreach (var inline in state.RootInlines)
                {
                    RemoveInline(block, inline);
                }

                UnwatchInlines(state.RootInlines);
            }

            state.RootInlines = block.Inlines;
        }

        if (block.Inlines != null)
        {
            WatchInlines(block, block.Inlines);
        }
    }

    private static void WatchInlines(TextBlock block, InlineCollection inlines)
    {
        if (!WatchedInlines.TryAdd(inlines, block))
        {
            return;
        }

        inlines.CollectionChanged += OnInlinesChanged;
        foreach (var inline in inlines)
        {
            AddInline(block, inline);
        }
    }

    private static void AddInline(TextBlock block, object? item)
    {
        if (item is Run run)
        {
            var state = GetState(block);
            if (state.Runs.Add(run))
            {
                RunOwners.AddOrUpdate(run, block);
                AddRunCounts(state, run.Text, 1);
            }
        }
        else if (item is Span span)
        {
            SpanOwners.AddOrUpdate(span, block);
            WatchInlines(block, span.Inlines);
        }
    }

    // A removed collection must be unwatched, or re-adding the same span or
    // collection later would find it already watched and never recount it.
    private static void UnwatchInlines(InlineCollection inlines)
    {
        if (WatchedInlines.Remove(inlines))
        {
            inlines.CollectionChanged -= OnInlinesChanged;
        }
    }

    private static void RemoveInline(TextBlock block, object? item)
    {
        if (item is Run run)
        {
            var state = GetState(block);
            if (state.Runs.Remove(run))
            {
                RunOwners.Remove(run);
                AddRunCounts(state, run.Text, -1);
            }
        }
        else if (item is Span span)
        {
            SpanOwners.Remove(span);
            foreach (var inline in span.Inlines)
            {
                RemoveInline(block, inline);
            }

            UnwatchInlines(span.Inlines);
        }
    }

    private static void AddRunCounts(InlineState state, string? text, int delta)
    {
        if (!string.IsNullOrEmpty(text) && LanguageAutoDetect.ContainsRightToLeftLetter(text))
        {
            state.RightToLeftRuns += delta;
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            state.NonWhitespaceRuns += delta;
        }
    }

    private static void OnInlinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (sender is not InlineCollection inlines ||
            !WatchedInlines.TryGetValue(inlines, out var block))
        {
            return;
        }

        // InlineCollection sets ResetBehavior.Remove, so Clear() arrives as
        // a Remove carrying the old items; no Reset handling is needed.
        if (e.OldItems != null)
        {
            foreach (var item in e.OldItems)
            {
                RemoveInline(block, item);
            }
        }

        if (e.NewItems != null)
        {
            foreach (var item in e.NewItems)
            {
                AddInline(block, item);
            }
        }

        ApplyTextBlockDirection(block);
    }

    private static void OnSpanInlinesChanged(Span span, AvaloniaPropertyChangedEventArgs e)
    {
        if (!SpanOwners.TryGetValue(span, out var block))
        {
            return;
        }

        if (e.OldValue is InlineCollection oldInlines)
        {
            foreach (var inline in oldInlines)
            {
                RemoveInline(block, inline);
            }

            UnwatchInlines(oldInlines);
        }

        WatchInlines(block, span.Inlines);
        ApplyTextBlockDirection(block);
    }

    // A run edited in place raises no collection change, so its text is
    // watched directly and only its own contribution is recounted.
    private static void OnRunTextChanged(Run run, AvaloniaPropertyChangedEventArgs e)
    {
        if (!RunOwners.TryGetValue(run, out var block))
        {
            return;
        }

        var state = GetState(block);
        AddRunCounts(state, e.OldValue as string, -1);
        AddRunCounts(state, e.NewValue as string, 1);
        ApplyTextBlockDirection(block);
    }

    /// <summary>
    /// Password fields and the inner text boxes of the numeric and time controls keep
    /// their left-to-right direction: their content is digits and mask literals, and
    /// the caret and spinner logic is built around that order. The inner text box of
    /// an AutoCompleteBox or an editable ComboBox is a plain text field and follows
    /// its content like any other.
    /// </summary>
    private static bool IsDirectionExcluded(TextBox box)
    {
        if (box.PasswordChar != default)
        {
            return true;
        }

        if (IsExcludedOwner(box.TemplatedParent))
        {
            return true;
        }

        for (var visual = box.GetVisualParent(); visual != null; visual = visual.GetVisualParent())
        {
            if (IsExcludedOwner(visual) || IsExcludedOwner((visual as Control)?.TemplatedParent))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsExcludedOwner(object? owner) =>
        owner is NumericUpDown or TimeCodeUpDown or SecondsUpDown;

    internal static void SetRightToLeftForDataGridAndText(Window window)
    {
        SetFlowDirectionRecursive(window, ModeDirection);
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

    internal static readonly AttachedProperty<FlowDirection?> TextDirectionOverrideProperty =
        AvaloniaProperty.RegisterAttached<TextBox, FlowDirection?>("TextDirectionOverride", typeof(RightToLeftHelper), inherits: true);

    private static FlowDirection GetTextBoxDirection(TextBox box, FlowDirection requested)
    {
        // Apply the same exclusions on load, edits and window-wide direction refreshes.
        if (IsDirectionExcluded(box) || box.GetValue(KeepLeftToRightProperty))
        {
            return FlowDirection.LeftToRight;
        }

        if (!Se.Settings.General.AllowCtrlShiftToChangeTextDirection)
        {
            box.ClearValue(TextDirectionOverrideProperty);
        }

        if (box.GetValue(TextDirectionOverrideProperty) is { } direction)
        {
            return direction;
        }

        if (string.IsNullOrWhiteSpace(box.Text))
        {
            return requested;
        }

        if (IsFilePath(box.Text))
        {
            return FlowDirection.LeftToRight;
        }

        // Avalonia uses the box direction for horizontal caret movement, even
        // when individual paragraphs have their own layout direction.
        if (box.Classes.Contains("subtitle-editor") && box.Text is { } text && text.AsSpan().ContainsAny('\r', '\n'))
        {
            return IsRightToLeftAtCaret(text, box.SelectionEnd) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }

        return GetContentDirection(box.Text, requested);
    }

    internal static bool IsRightToLeftAtCaret(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        var start = text.AsSpan(0, caret).LastIndexOfAny('\r', '\n') + 1;
        var end = text.AsSpan(caret).IndexOfAny('\r', '\n');
        var line = text.AsSpan(start, (end < 0 ? text.Length : caret + end) - start);
        return line.IsWhiteSpace()
            ? LanguageAutoDetect.ContainsRightToLeftLetter(text)
            : LanguageAutoDetect.ContainsRightToLeftLetter(line);
    }

    // Follow the subtitle until the user chooses a direction for this editor (#16424).
    internal static void FollowContentDirection(TextBox textBox)
    {
        textBox.Classes.Add("subtitle-editor");
        textBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty ||
                (e.Property == TextBox.SelectionEndProperty && textBox.Text.AsSpan().ContainsAny('\r', '\n')))
            {
                ApplyTextBoxDirection(textBox);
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
