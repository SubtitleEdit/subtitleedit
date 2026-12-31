using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Files.Compare;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.Collections.ObjectModel;

namespace UITests.Features.Files.Compare;

/// <summary>
/// Compare's merge view edits the current (left) subtitle only: a differing pair can take the
/// reference's text and timing, a reference-only line can be inserted, an extra line deleted,
/// and all of it undone - and Apply hands the lines back with their row ids intact (#14358).
/// </summary>
public class CompareEditTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly SeCompare _savedSettings = Se.Settings.File.Compare;

    // Closing a CompareWindow saves its size and the next one opens at it (#15393), so a test's
    // own Width/Height lost to whatever window an earlier test closed - a 500 px tall one left
    // no room for the inline editor. Each test starts with no saved positions and leaves none.
    private readonly SettingsScope _windowPositions = new("General.WindowPositions");

    public CompareEditTests()
    {
        Se.Settings.File.Compare = new SeCompare();
        Se.Settings.General.WindowPositions = new List<SeWindowPosition>();
    }

    public void Dispose()
    {
        try
        {
            foreach (var window in _windows)
            {
                if (window is CompareWindow compare)
                {
                    compare.CloseAfterTest();
                }
                else
                {
                    window.Close();
                }
            }

            _windows.Clear();
        }
        finally
        {
            Se.Settings.File.Compare = _savedSettings;
            _windowPositions.Dispose();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Opening_DefaultsTo1300AndFitsTheWorkingArea(bool oversized)
    {
        var vm = Open(MakeLines(("One", 0)), MakeLines(("One", 0)));
        var window = new CompareWindow(vm);
        _windows.Add(window);
        Assert.Equal(1300, window.Width);

        // Exercise the narrow-screen path even on a wide headless display.
        var available = window.Screens.Primary!.WorkingArea.Width / window.DesktopScaling;
        if (oversized)
        {
            window.Width = available + 100;
        }

        window.Show();
        Settle(window);

        Assert.Equal(oversized ? available : Math.Min(1300, available), window.Bounds.Width, 1);
    }

    [AvaloniaFact]
    public void TakeReference_CopiesTextAndTiming_AndKeepsTheLineId()
    {
        var left = MakeLines(("One", 0), ("Too", 2000), ("Three", 4000));
        var right = MakeLines(("One", 0), ("Two", 2100), ("Three", 4000));
        var vm = Open(left, right);
        var row = vm.Rows.Single(p => p.Kind == CompareRowKind.Changed);

        vm.TakeReferenceCommand.Execute(row);
        Settle();

        var edited = vm.GetEditedLines();
        Assert.Equal("Two", edited[1].Text);
        Assert.Equal(2100, edited[1].StartTime.TotalMilliseconds);
        Assert.Equal(left[1].Id, edited[1].Id);
        Assert.Equal(1, vm.PendingChangeCount);
        Assert.All(vm.Rows, p => Assert.Equal(CompareRowKind.Same, p.Kind));
        Assert.True(vm.Rows[1].IsEdited);

        // The editor's own rows are untouched until Apply.
        Assert.Equal("Too", left[1].Text);
    }

    [AvaloniaFact]
    public void TakeReferenceText_LeavesTheTimingAlone()
    {
        var vm = Open(MakeLines(("One", 0), ("Too", 2000)), MakeLines(("One", 0), ("Two", 2500)));
        var row = vm.Rows.Single(p => p.Kind == CompareRowKind.Changed);

        vm.TakeReferenceTextCommand.Execute(row);
        Settle();

        var edited = vm.GetEditedLines();
        Assert.Equal("Two", edited[1].Text);
        Assert.Equal(2000, edited[1].StartTime.TotalMilliseconds);
    }

    [AvaloniaTheory]
    [InlineData("Hello dear world")]
    [InlineData("Hello brave world")]
    [InlineData(null)]
    public async Task DraggingAcrossReferenceText_CopiesOnlyTheSelection(string? currentText)
    {
        var left = currentText == null
            ? MakeLines(("First", 0))
            : MakeLines(("First", 0), (currentText, 2000));
        var vm = Open(left, MakeLines(("First", 0), ("Hello brave world", 2000)));
        var window = new CompareWindow(vm);
        _windows.Add(window);
        window.Show();
        vm.SelectRow(0);
        Settle(window);

        var row = vm.Rows[1];
        var reference = Assert.IsType<SelectableTextBlock>(Assert.Single(row.Right.TextPanel.Children));

        Point TextPosition(int index)
        {
            var caret = reference.TextLayout.HitTestTextPosition(index);
            return reference.TranslatePoint(new Point(caret.X, caret.Center.Y), window)!.Value;
        }

        window.MouseDown(TextPosition(6), MouseButton.Left);
        window.MouseMove(TextPosition(11), RawInputModifiers.LeftMouseButton);
        window.MouseUp(TextPosition(11), MouseButton.Left);
        Assert.Equal("brave", reference.SelectedText);

        await ClipboardHelper.SetTextAsync(window, string.Empty);
        var copyGesture = Application.Current!.PlatformSettings!.HotkeyConfiguration.Copy.First(g => g.Key == Key.C);
        var modifier = copyGesture.KeyModifiers.HasFlag(KeyModifiers.Meta) ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.KeyPress(Key.C, modifier, PhysicalKey.C, "c");
        Settle(window);
        Assert.Equal("brave", await ClipboardHelper.GetTextAsync(window));
        Assert.Same(row, vm.SelectedRow);
        Assert.False(row.IsEditing);
        Assert.Equal(0, vm.PendingChangeCount);
    }

    [AvaloniaFact]
    public void TakeReferenceTextKeepFormatting_KeepsTheCurrentItalics()
    {
        var vm = Open(MakeLines(("One", 0), ("{\\i1}von derUniversityofSouthern California.{\\i0}", 2000)),
                      MakeLines(("One", 0), ("von der University of Southern California.", 2500)));
        var row = vm.Rows.Single(p => p.Kind == CompareRowKind.Changed);
        Assert.True(row.CanTakeTextKeepFormatting);

        vm.TakeReferenceTextKeepFormattingCommand.Execute(row);
        Settle();

        var edited = vm.GetEditedLines();
        Assert.Equal("{\\i1}von der University of Southern California.{\\i0}", edited[1].Text);
        Assert.Equal(2000, edited[1].StartTime.TotalMilliseconds);
    }

    [AvaloniaFact]
    public void TakeReference_OnAReferenceOnlyLine_InsertsItInTimeOrderAndRenumbers()
    {
        var vm = Open(
            MakeLines(("One", 0), ("Three", 4000)),
            MakeLines(("One", 0), ("Two", 2000), ("Three", 4000)));
        var row = vm.Rows.Single(p => p.Kind == CompareRowKind.OnlyRight);

        vm.TakeReferenceCommand.Execute(row);
        Settle();

        var edited = vm.GetEditedLines();
        Assert.Equal(new[] { "One", "Two", "Three" }, edited.Select(p => p.Text));
        Assert.Equal(new[] { 1, 2, 3 }, edited.Select(p => p.Number));
        Assert.All(vm.Rows, p => Assert.Equal(CompareRowKind.Same, p.Kind));
    }

    [AvaloniaFact]
    public void DeleteCurrentLine_RemovesAnExtraLine()
    {
        var vm = Open(
            MakeLines(("One", 0), ("[DOOR SLAMS]", 2000), ("Three", 4000)),
            MakeLines(("One", 0), ("Three", 4000)));
        var row = vm.Rows.Single(p => p.Kind == CompareRowKind.OnlyLeft);
        Assert.True(row.CanDeleteCurrent);

        vm.DeleteCurrentLineCommand.Execute(row);
        Settle();

        Assert.Equal(new[] { "One", "Three" }, vm.GetEditedLines().Select(p => p.Text));
        Assert.All(vm.Rows, p => Assert.Equal(CompareRowKind.Same, p.Kind));
    }

    [AvaloniaFact]
    public void CommitEdit_WritesTheInlineEditorBack()
    {
        var vm = Open(MakeLines(("One", 0), ("Two", 2000)), MakeLines(("One", 0), ("Two", 2000)));
        var row = vm.Rows[1];

        vm.BeginEditCommand.Execute(row);
        row.EditText = "Two, changed";
        row.EditEnd = TimeSpan.FromMilliseconds(3000);
        vm.CommitEditCommand.Execute(row);
        Settle();

        var edited = vm.GetEditedLines()[1];
        Assert.Equal("Two, changed", edited.Text);
        Assert.Equal(3000, edited.EndTime.TotalMilliseconds);
        Assert.Equal(1, vm.PendingChangeCount);
    }

    [AvaloniaFact]
    public void CommitEdit_WithNothingChanged_IsNotAChange()
    {
        var vm = Open(MakeLines(("One", 0)), MakeLines(("One", 0)));
        var row = vm.Rows[0];

        vm.BeginEditCommand.Execute(row);
        vm.CommitEditCommand.Execute(row);
        Settle();

        Assert.Equal(0, vm.PendingChangeCount);
        Assert.False(vm.HasPendingChanges);
    }

    [AvaloniaFact]
    public void Undo_StepsBackOneChangeAtATime()
    {
        var vm = Open(
            MakeLines(("One", 0), ("Too", 2000), ("Tree", 4000)),
            MakeLines(("One", 0), ("Two", 2000), ("Three", 4000)));

        vm.TakeReferenceCommand.Execute(vm.Rows[1]);
        Settle();
        vm.TakeReferenceCommand.Execute(vm.Rows[2]);
        Settle();
        Assert.Equal(2, vm.PendingChangeCount);

        vm.UndoCommand.Execute(null);
        Settle();

        Assert.Equal(new[] { "One", "Two", "Tree" }, vm.GetEditedLines().Select(p => p.Text));
        Assert.Equal(1, vm.PendingChangeCount);
        Assert.False(vm.Rows[2].IsEdited);

        vm.UndoCommand.Execute(null);
        Settle();

        Assert.Equal(new[] { "One", "Too", "Tree" }, vm.GetEditedLines().Select(p => p.Text));
        Assert.False(vm.HasPendingChanges);
    }

    [AvaloniaFact]
    public void IgnoreNumbering_DropsNumberOnlyDifferences()
    {
        var left = MakeLines(("One", 0), ("Two", 2000));
        var right = MakeLines(("One", 0), ("Two", 2000));
        right[1].Number = 7;

        var vm = Open(left, right);
        Assert.Equal(CompareRowKind.NumberOnly, vm.Rows[1].Kind);

        vm.IgnoreNumbering = true;
        vm.Initialize(left, "left.srt", right, "right.srt", false);
        Settle();

        Assert.All(vm.Rows, p => Assert.Equal(CompareRowKind.Same, p.Kind));
    }

    [AvaloniaFact]
    public void Counts_CoverTheWholeComparison_WhateverTheView()
    {
        var vm = Open(
            MakeLines(("One", 0), ("Too", 2000), ("Three", 4000)),
            MakeLines(("One", 0), ("Two", 2000), ("Three", 4500)));

        Assert.Equal(3, vm.AllCount);
        Assert.Equal(2, vm.DifferenceCount);
        Assert.Equal(1, vm.TextDifferenceCount);

        vm.ShowTextDifferencesCommand.Execute(null);
        Settle();

        Assert.Single(vm.Rows);
        Assert.Equal(2, vm.DifferenceCount);
    }

    [AvaloniaFact]
    public void Gaps_CommentsNeitherCoverDialogueNorCreateGaps()
    {
        var left = MakeLines(("Visible", 0), ("Production note", 4000));
        left[1].IsComment = true;
        var right = MakeLines(("Hidden", 0));
        right[0].IsComment = true;
        var vm = Open(left, right);
        vm.ShowGapsCommand.Execute(null);
        Settle();

        Assert.Equal(1, vm.GapCount);
        Assert.Equal("Visible", Assert.Single(vm.Rows).Left.Text);
    }

    [AvaloniaFact]
    public void Gaps_TakingDialogueAtACommentInsertsItWithoutOverwritingTheComment()
    {
        var left = MakeLines(("Director note", 0));
        left[0].IsComment = true;
        var vm = Open(left, MakeLines(("Dialogue", 0)));
        vm.ShowGapsCommand.Execute(null);
        Settle();

        var gap = Assert.Single(vm.Rows);
        Assert.Equal(CompareRowKind.OnlyRight, gap.Kind);
        vm.TakeReferenceCommand.Execute(gap);
        Settle();

        Assert.Empty(vm.Rows);
        Assert.Contains(vm.GetEditedLines(), line => line.IsComment && line.Text == "Director note");
        Assert.Contains(vm.GetEditedLines(), line => !line.IsComment && line.Text == "Dialogue");
    }

    [AvaloniaFact]
    public void Gaps_DeletingLastCurrentLineLeavesReferenceAvailableToInsert()
    {
        var vm = Open(MakeLines(("Left", 0)), MakeLines(("Right", 8000)));
        vm.ShowGapsCommand.Execute(null);
        Settle();
        vm.DeleteCurrentLineCommand.Execute(vm.Rows.Single(r => r.CanEdit));
        Settle();

        var row = Assert.Single(vm.Rows);
        Assert.Equal(1, vm.GapCount);
        Assert.Equal(CompareRowKind.OnlyRight, row.Kind);
        Assert.True(row.CanTakeReference);
        vm.TakeReferenceCommand.Execute(row);
        Settle();
        Assert.Empty(vm.Rows);
        Assert.Equal(0, vm.GapCount);
        Assert.Equal("Right", Assert.Single(vm.GetEditedLines()).Text);
    }

    [AvaloniaFact]
    public void Gaps_EmptyReferenceDiffersFromNoReference()
    {
        var vm = new CompareViewModel(new FileHelper(), new FolderHelper());
        var left = MakeLines(("Left", 0));
        vm.Initialize(left, "left.srt", MakeLines(), string.Empty, false);
        Settle();
        Assert.Equal(0, vm.GapCount);
        Assert.Equal(CompareRowKind.Same, Assert.Single(vm.Rows).Kind);

        vm.Initialize(left, "left.srt", MakeLines(), "right.srt", false);
        Settle();
        Assert.Equal(1, vm.GapCount);
        Assert.Equal(CompareRowKind.OnlyLeft, Assert.Single(vm.Rows).Kind);
    }

    [AvaloniaFact]
    public void Gaps_SplitAndOverlappingLinesCoverTheSameTime()
    {
        var left = MakeLines(("A B", 0), ("Last", 5000));
        left[0].EndTime = TimeSpan.FromMilliseconds(3000);
        var right = MakeLines(("A", 0), ("B", 1500), ("Extra", 3200), ("Last", 5000));
        var vm = Open(left, right);
        var all = vm.AllCount;

        vm.ShowGapsCommand.Execute(null);
        Settle();

        Assert.Equal("Extra", Assert.Single(vm.Rows).Right.Text);
        Assert.Equal(1, vm.GapCount);
        Assert.Equal(string.Format(Se.Language.File.XNumberOfDifference, 1), vm.StatusText);
        vm.ShowAllCommand.Execute(null);
        Settle();
        Assert.Equal(all, vm.Rows.Count);
        Assert.Equal(1, vm.GapCount);
    }

    [AvaloniaFact]
    public void Gaps_ChecksBothDirectionsAndIgnoresDifferentText()
    {
        var vm = Open(
            MakeLines(("First", 0), ("Left only", 2000), ("End", 6000)),
            MakeLines(("Different", 0), ("Right only", 4000), ("End", 6000)));

        vm.ShowGapsCommand.Execute(null);
        Settle();

        Assert.Contains(vm.Rows, row => row.Left.Text == "Left only");
        Assert.Contains(vm.Rows, row => row.Right.Text == "Right only");
        Assert.DoesNotContain(vm.Rows, row => row.Left.Text == "First" || row.Left.Text == "End");
    }

    [AvaloniaTheory]
    [InlineData(0, 1)]
    [InlineData(49, 1)]
    [InlineData(50, 0)]
    public void Gaps_UsesTheExistingToleranceAtEachBoundary(int tolerance, int expected)
    {
        var left = MakeLines(("Whole", 0));
        left[0].EndTime = TimeSpan.FromMilliseconds(3100);
        var vm = Open(left, MakeLines(("One", 0), ("Two", 1600)));
        vm.IgnoreTimeDifferenceMs = tolerance;
        vm.ShowGapsCommand.Execute(null);
        Settle();

        Assert.Equal(expected, vm.GapCount);
        Assert.Equal(expected, vm.Rows.Count);
    }

    [AvaloniaFact]
    public void Gaps_IgnoresNestedAndOutOfOrderLinesWhenThereIsFullCoverage()
    {
        var left = MakeLines(("Whole", 0));
        left[0].EndTime = TimeSpan.FromMilliseconds(4000);
        var right = MakeLines(("End", 2500), ("Beginning", 0), ("Nested", 500));
        right[1].EndTime = TimeSpan.FromMilliseconds(2700);

        var vm = Open(left, right);
        vm.ShowGapsCommand.Execute(null);
        Settle();

        Assert.Empty(vm.Rows);
    }

    [AvaloniaFact]
    public void OtherDifferences_ShowsTheRowsWithTheSameText()
    {
        var left = MakeLines(("One", 0), ("Too", 2000), ("Three", 4000), ("Four", 6000));
        var right = MakeLines(("One", 0), ("Two", 2500), ("Three", 4500), ("Four", 6000));
        right[3].Number = 7;

        var vm = Open(left, right);
        Assert.Equal(2, vm.OtherDifferenceCount);

        vm.ShowOtherDifferencesCommand.Execute(null);
        Settle();

        Assert.Equal(new[] { "Three", "Four" }, vm.Rows.Select(p => p.Left.Text));
        Assert.Equal(3, vm.DifferenceCount);
        Assert.Equal(1, vm.TextDifferenceCount);
        Assert.Equal(string.Format(Se.Language.File.XNumberOfDifference, 2), vm.StatusText);
    }

    [AvaloniaFact]
    public void OtherDifferences_AllLinesRetimed_ReportsCount()
    {
        var vm = Open(MakeLines(("One", 0), ("Two", 2000)), MakeLines(("One", 350), ("Two", 2350)));
        vm.ShowOtherDifferencesCommand.Execute(null);
        Settle();

        Assert.Equal(string.Format(Se.Language.File.XNumberOfDifference, 2), vm.StatusText);
    }

    [AvaloniaFact]
    public void OnlyTheCurrentSideCanBeEdited()
    {
        var vm = Open(MakeLines(("Too", 0)), MakeLines(("Two", 0)));
        var row = vm.Rows[0];

        Assert.True(row.CanEdit);
        Assert.True(row.CanTakeReference);
        Assert.True(vm.IsLeftEditable);
        Assert.Equal(row.Left.Line!.Id, vm.GetEditedLines()[0].Id);
    }

    // The rows share one list, so a pair can no longer drift apart; scrolling far down recycles
    // row containers, which moves each item's text panel into a new host - that must not throw.
    [AvaloniaFact]
    public void Window_ScrollingRecyclesRowsWithoutLosingTheText()
    {
        var left = new ObservableCollection<SubtitleLineViewModel>();
        var right = new ObservableCollection<SubtitleLineViewModel>();
        for (var i = 0; i < 200; i++)
        {
            left.Add(MakeLine($"Line {i + 1}", i * 2000, i + 1));
            right.Add(MakeLine($"Line {i + 1}" + Environment.NewLine + "second line", i * 2000, i + 1));
        }

        var vm = new CompareViewModel(new FileHelper(), new FolderHelper());
        vm.Initialize(left, "left.srt", right, "right.srt", false);
        var window = new CompareWindow(vm);
        _windows.Add(window);
        window.Show();
        Settle(window);

        var scrollViewer = vm.RowsView!.GetVisualDescendants().OfType<ScrollViewer>().First();
        scrollViewer.Offset = new Vector(0, 5000);
        Settle(window);
        scrollViewer.Offset = new Vector(0, 0);
        Settle(window);

        Assert.Equal(200, vm.Rows.Count);
        var realized = vm.RowsView!.GetRealizedContainers().ToList();
        Assert.NotEmpty(realized);
        Assert.All(vm.Rows.Take(3), row => Assert.NotNull(row.Left.TextPanel.Parent));
    }

    [AvaloniaFact]
    public void OpeningAndClosingTheEditor_DoesNotMoveTheList()
    {
        var left = new ObservableCollection<SubtitleLineViewModel>(Enumerable.Range(0, 60).Select(i => MakeLine("Line " + i, i * 2000, i + 1)));
        var right = new ObservableCollection<SubtitleLineViewModel>(Enumerable.Range(0, 60).Select(i => MakeLine("Line " + i, i * 2000 + 300, i + 1)));
        var vm = Open(left, right);
        var window = new CompareWindow(vm) { Width = 1300, Height = 800 };
        _windows.Add(window);
        window.Show();
        Settle(window);

        var scrollViewer = vm.RowsView!.GetVisualDescendants().OfType<ScrollViewer>().First();
        scrollViewer.Offset = new Vector(0, 600);
        Settle(window);

        var containers = vm.RowsView!.GetRealizedContainers().ToList();
        // Near the top, so the opened editor fits in the view - focusing it must not need a scroll
        // (rows are taller with the Linux fonts on CI, and a lower row's editor would overflow).
        var row = (CompareRow)containers[2].DataContext!;
        double RowTop() => vm.RowsView.ContainerFromItem(row)!.TranslatePoint(new Point(0, 0), window)!.Value.Y;
        var top = RowTop();

        vm.BeginEditCommand.Execute(row);
        Settle(window);
        Assert.True(row.IsEditing);
        Assert.Equal(top, RowTop(), 1);

        vm.CancelEditCommand.Execute(row);
        Settle(window);
        Assert.False(row.IsEditing);
        Assert.Equal(top, RowTop(), 1);
    }

    // Wheel scrolling leaves keyboard focus on the selected row, out of view; the virtualizing list
    // keeps it at an estimated position, and focus going back to it scrolled the list there -
    // hundreds of rows off with these mixed row heights (#15843).
    [AvaloniaFact]
    public void ReactivatingTheWindow_KeepsTheView_WhenTheFocusedRowIsScrolledAway()
    {
        var (vm, window, scrollViewer) = OpenScrolledAwayFromFocusedRow();
        var first = FirstVisibleRow(vm, scrollViewer);

        var other = new Window { Width = 200, Height = 200 };
        _windows.Add(other);
        other.Show();
        other.Activate();
        Settle(other);
        window.Activate();
        Settle(window);

        Assert.Equal(first, FirstVisibleRow(vm, scrollViewer));
    }

    [AvaloniaFact]
    public void ClosingTheEditor_KeepsTheView_WhenTheFocusedRowIsScrolledAway()
    {
        var (vm, window, scrollViewer) = OpenScrolledAwayFromFocusedRow();
        var row = vm.Rows[FirstVisibleRow(vm, scrollViewer) + 2];

        vm.BeginEditCommand.Execute(row);
        Settle(window);
        var first = FirstVisibleRow(vm, scrollViewer); // the editor's text box may nudge the list to show it
        vm.CancelEditCommand.Execute(row);
        Settle(window);
        Assert.Equal(first, FirstVisibleRow(vm, scrollViewer));

        vm.BeginEditCommand.Execute(row);
        Settle(window);
        first = FirstVisibleRow(vm, scrollViewer);
        vm.CommitEditCommand.Execute(row);
        Settle(window);
        Assert.Equal(first, FirstVisibleRow(vm, scrollViewer));
    }

    // Far down a list of mixed row heights, opening the editor made the row taller and the
    // virtualizing list re-estimated every row's place: the one-off scroll correction overshot
    // by about 90 rows and left the edited row out of view; saving a change rebuilt the rows and
    // put the old pixel offset back, which pointed at other rows (#17366).
    [AvaloniaTheory]
    [InlineData(300, 1.0)]
    [InlineData(800, 1.0)]
    [InlineData(800, 0.95)] // Reproduces the Linux CI jump from row 803 to 806 on macOS.
    public void EditingFarDownAMixedHeightList_DoesNotMoveTheList(int scrollTo, double fontScale)
    {
        using var settings = new SettingsScope("Appearance.FontScale");
        Se.Settings.Appearance.FontScale = fontScale;

        var left = new ObservableCollection<SubtitleLineViewModel>();
        var right = new ObservableCollection<SubtitleLineViewModel>();
        for (var i = 0; i < 1000; i++)
        {
            var text = i % 4 != 0 ? "Line " + i : "Line " + i + Environment.NewLine + "second" + Environment.NewLine + "third";
            left.Add(MakeLine(text, i * 2000, i + 1));
            right.Add(MakeLine(i % 3 == 0 ? text + " x" : text, i * 2000, i + 1));
        }

        var vm = Open(left, right);
        var window = new CompareWindow(vm) { Width = 1300, Height = 800 };
        _windows.Add(window);
        window.Show();
        window.Activate();
        Settle(window);

        var scrollViewer = vm.RowsView!.GetVisualDescendants().OfType<ScrollViewer>().First();
        while (FirstVisibleRow(vm, scrollViewer) < scrollTo)
        {
            scrollViewer.Offset = new Vector(0, scrollViewer.Offset.Y + 300);
            Settle(window);
        }

        var first = FirstVisibleRow(vm, scrollViewer);
        var row = vm.Rows[first + 3];
        vm.SelectedRow = row;
        Settle(window);
        ((Control)vm.RowsView!.ContainerFromItem(row)!).Focus();
        Settle(window);

        vm.BeginEditCommand.Execute(row);
        Settle(window);
        Assert.True(row.IsEditing);
        Assert.Equal(first, FirstVisibleRow(vm, scrollViewer));

        row.EditText += " edited";
        vm.CommitEditCommand.Execute(row);
        Settle(window);
        Assert.Equal(first, FirstVisibleRow(vm, scrollViewer));
        Assert.Equal(first + 3, vm.Rows.IndexOf(vm.SelectedRow!));
    }

    [AvaloniaTheory]
    [InlineData("second")]
    [InlineData("top")]
    [InlineData("clipped")]
    [InlineData("bottom")]
    public void TakeReference_InTheDifferencesView_KeepsTheRowsAboveInPlace(string where)
    {
        var (vm, window, scrollViewer) = OpenDifferences(100);
        if (where is "top" or "clipped")
        {
            // Line the first row up with the top of the view, or hide its first few pixels.
            var hidden = where == "clipped" ? 10 : 0;
            scrollViewer.Offset = new Vector(0, scrollViewer.Offset.Y + VisibleRows(vm, scrollViewer)[0].Top + hidden);
            Settle(window);
            Assert.Equal(-hidden, VisibleRows(vm, scrollViewer)[0].Top, 1.0);
        }

        var visible = VisibleRows(vm, scrollViewer);
        var index = where switch
        {
            "top" or "clipped" => visible[0].Index,
            "bottom" => visible[^1].Index,
            _ => visible[1].Index,
        };
        var row = vm.Rows[index];
        var top = RowTop(vm, scrollViewer, index);
        var aboveId = vm.Rows[index - 1].Left.Line!.Id;
        var aboveTop = where == "second" ? RowTop(vm, scrollViewer, index - 1) : 0; // off screen rows may not exist
        var nextId = vm.Rows[index + 1].Left.Line!.Id;

        vm.TakeReferenceCommand.Execute(row);
        Settle(window);

        Assert.Equal(nextId, vm.Rows[index].Left.Line!.Id);
        Assert.Same(vm.Rows[index], vm.SelectedRow);
        Assert.Equal(aboveId, vm.Rows[index - 1].Left.Line!.Id);
        if (where == "bottom")
        {
            // The row moving up is selected, so the list may scroll to show all of it.
            Assert.InRange(RowTop(vm, scrollViewer, index), 0, top + 1);
        }
        else
        {
            Assert.Equal(top, RowTop(vm, scrollViewer, index), 1.0);
            if (where == "second")
            {
                Assert.Equal(aboveTop, RowTop(vm, scrollViewer, index - 1), 1.0);
            }
        }
    }

    [AvaloniaFact]
    public void TakeReference_WhenOnlyTheBottomOfATallRowIsVisible_KeepsTheShorterReplacementVisible()
    {
        var (vm, window, scrollViewer) = OpenDifferences(100);
        var index = VisibleRows(vm, scrollViewer).Skip(1).First(p =>
            vm.RowsView!.ContainerFromIndex(p.Index)!.Bounds.Height >
            vm.RowsView.ContainerFromIndex(p.Index + 1)!.Bounds.Height + 5).Index;
        var bottom = RowTop(vm, scrollViewer, index + 1);
        scrollViewer.Offset = new Vector(0, scrollViewer.Offset.Y + bottom - 5);
        Settle(window);
        Assert.Equal(index, VisibleRows(vm, scrollViewer)[0].Index);
        Assert.Equal(5, RowTop(vm, scrollViewer, index + 1), 1.0);

        vm.TakeReferenceCommand.Execute(vm.Rows[index]);
        Settle(window);

        Assert.Same(vm.Rows[index], vm.SelectedRow);
        Assert.Contains(VisibleRows(vm, scrollViewer), p => p.Index == index);
    }

    [AvaloniaFact]
    public void TakeReference_ByClickingTheArrow_DoesNotMoveTheList()
    {
        var (vm, window, scrollViewer) = OpenDifferences(100);
        var index = VisibleRows(vm, scrollViewer)[2].Index;
        var top = RowTop(vm, scrollViewer, index);
        var nextId = vm.Rows[index + 1].Left.Line!.Id;
        var arrow = vm.RowsView!.ContainerFromIndex(index)!.GetVisualDescendants().OfType<Button>()
            .First(p => p.Command == vm.TakeReferenceCommand && p.IsEffectivelyVisible);
        var point = arrow.TranslatePoint(new Point(arrow.Bounds.Width / 2, arrow.Bounds.Height / 2), window)!.Value;

        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Settle(window);

        Assert.Equal(1, vm.PendingChangeCount);
        Assert.Equal(nextId, vm.Rows[index].Left.Line!.Id);
        Assert.Equal(top, RowTop(vm, scrollViewer, index), 1.0);
    }

    [AvaloniaFact]
    public void TakeReference_OnTheLastDifference_SelectsTheOneBefore()
    {
        var (vm, window, scrollViewer) = OpenDifferences(int.MaxValue);
        var count = vm.Rows.Count;
        var previousId = vm.Rows[count - 2].Left.Line!.Id;

        vm.TakeReferenceCommand.Execute(vm.Rows[count - 1]);
        Settle(window);

        Assert.Equal(count - 1, vm.Rows.Count);
        Assert.Equal(previousId, vm.SelectedRow!.Left.Line!.Id);
        Assert.Contains(VisibleRows(vm, scrollViewer), p => p.Index == count - 2);
    }

    [AvaloniaFact]
    public void TakeReference_OnTheOnlyDifference_EmptiesTheList()
    {
        var vm = Open(MakeLines(("One", 0), ("Too", 2000)), MakeLines(("One", 0), ("Two", 2000)));
        vm.ShowDifferencesCommand.Execute(null);
        Settle();

        vm.TakeReferenceCommand.Execute(Assert.Single(vm.Rows));
        Settle();

        Assert.Empty(vm.Rows);
    }

    [AvaloniaTheory]
    [InlineData("delete")]
    [InlineData("insert")]
    [InlineData("undo")]
    public void ChangingTheDifferences_DoesNotMoveTheList(string change)
    {
        var (vm, window, scrollViewer) = OpenDifferences(100);
        var index = VisibleRows(vm, scrollViewer)[2].Index;
        var aboveId = vm.Rows[index - 1].Left.Line!.Id;

        if (change == "insert")
        {
            // Deleting leaves its reference line behind as a row that can be inserted again.
            vm.DeleteCurrentLineCommand.Execute(vm.Rows[index]);
            Settle(window);
        }
        else if (change == "undo")
        {
            vm.TakeReferenceCommand.Execute(vm.Rows[index]);
            Settle(window);
        }

        // Undo brings a line back, so it is the selected line that stays put there.
        var held = change == "undo" ? vm.Rows.IndexOf(vm.SelectedRow!) : index - 1;
        var heldId = vm.Rows[held].Left.Line!.Id;
        var heldTop = RowTop(vm, scrollViewer, held);
        if (change == "delete")
        {
            vm.DeleteCurrentLineCommand.Execute(vm.Rows[index]);
        }
        else if (change == "insert")
        {
            Assert.Equal(CompareRowKind.OnlyRight, vm.Rows[index].Kind);
            vm.TakeReferenceCommand.Execute(vm.Rows[index]);
        }
        else
        {
            vm.UndoCommand.Execute(null);
        }

        Settle(window);

        Assert.Equal(aboveId, vm.Rows[index - 1].Left.Line!.Id);
        var heldNow = vm.Rows.ToList().FindIndex(p => p.Left.Line?.Id == heldId);
        Assert.Equal(heldTop, RowTop(vm, scrollViewer, heldNow), 1.0);
    }

    [AvaloniaFact]
    public void SwitchingToDifferences_WithTheSelectedLineFilteredOut_KeepsThePlace()
    {
        var (vm, window, scrollViewer) = OpenDifferences(100);
        vm.ShowAllCommand.Execute(null);
        Settle(window);
        var visible = VisibleRows(vm, scrollViewer);
        var index = visible.Skip(1).First(p => vm.Rows[p.Index].Kind == CompareRowKind.Same).Index;
        vm.SelectedRow = vm.Rows[index];
        Settle(window);
        var top = RowTop(vm, scrollViewer, index);
        var nextId = vm.Rows.Skip(index).First(p => p.Kind != CompareRowKind.Same).Left.Line!.Id;

        vm.ShowDifferencesCommand.Execute(null);
        Settle(window);

        Assert.Equal(nextId, vm.SelectedRow!.Left.Line!.Id);
        Assert.Equal(top, RowTop(vm, scrollViewer, vm.Rows.IndexOf(vm.SelectedRow)), 1.0);
    }

    [AvaloniaFact]
    public void SyncPoint_WithTheCurrentLineFilteredOut_SelectsItAfterRealigning()
    {
        var (vm, window, scrollViewer) = OpenDifferences(100);
        vm.ShowAllCommand.Execute(null);
        Settle(window);
        var index = VisibleRows(vm, scrollViewer).Skip(1).First(p => vm.Rows[p.Index].Kind == CompareRowKind.Same).Index;
        var currentId = vm.Rows[index].Left.Line!.Id;
        var referenceId = vm.Rows[index + 1].Right.Line!.Id;
        vm.PickSyncCurrentCommand.Execute(vm.Rows[index]);
        vm.ShowDifferencesCommand.Execute(null);
        Settle(window);
        Assert.DoesNotContain(vm.Rows, p => p.Left.Line?.Id == currentId);

        vm.PickSyncReferenceCommand.Execute(vm.Rows.Single(p => p.Right.Line?.Id == referenceId));
        Settle(window);

        Assert.Equal(currentId, vm.SelectedRow!.Left.Line!.Id);
        Assert.Contains(VisibleRows(vm, scrollViewer), p => p.Index == vm.Rows.IndexOf(vm.SelectedRow));
    }

    /// <summary>A long list of mixed row heights in the differences view, scrolled down to row <paramref name="scrollTo"/> or the end.</summary>
    private (CompareViewModel Vm, CompareWindow Window, ScrollViewer ScrollViewer) OpenDifferences(int scrollTo)
    {
        var left = new ObservableCollection<SubtitleLineViewModel>();
        var right = new ObservableCollection<SubtitleLineViewModel>();
        for (var i = 0; i < 600; i++)
        {
            var text = i % 4 != 0 ? "Line " + i : "Line " + i + Environment.NewLine + "second" + Environment.NewLine + "third";
            left.Add(MakeLine(text, i * 2000, i + 1));
            right.Add(MakeLine(i % 3 != 0 ? text + " x" : text, i * 2000, i + 1));
        }

        var vm = Open(left, right);
        var window = new CompareWindow(vm) { Width = 1300, Height = 800 };
        _windows.Add(window);
        window.Show();
        window.Activate();
        Settle(window);
        vm.ShowDifferencesCommand.Execute(null);
        Settle(window);

        var scrollViewer = vm.RowsView!.GetVisualDescendants().OfType<ScrollViewer>().First();
        var offset = -1d;
        while (FirstVisibleRow(vm, scrollViewer) < scrollTo && scrollViewer.Offset.Y > offset)
        {
            offset = scrollViewer.Offset.Y;
            scrollViewer.Offset = new Vector(0, offset + 300);
            Settle(window);
        }

        return (vm, window, scrollViewer);
    }

    private static List<(int Index, double Top)> VisibleRows(CompareViewModel vm, ScrollViewer scrollViewer)
    {
        return vm.RowsView!.GetRealizedContainers()
            .Select(c => (Container: c, Top: c.TranslatePoint(new Point(0, 0), scrollViewer)!.Value.Y))
            .Where(p => p.Top + p.Container.Bounds.Height > 0 && p.Top < scrollViewer.Viewport.Height)
            .OrderBy(p => p.Top)
            .Select(p => (vm.RowsView.IndexFromContainer(p.Container), p.Top))
            .ToList();
    }

    private static double RowTop(CompareViewModel vm, ScrollViewer scrollViewer, int index) =>
        vm.RowsView!.ContainerFromIndex(index)!.TranslatePoint(new Point(0, 0), scrollViewer)!.Value.Y;

    private (CompareViewModel Vm, CompareWindow Window, ScrollViewer ScrollViewer) OpenScrolledAwayFromFocusedRow()
    {
        var left = new ObservableCollection<SubtitleLineViewModel>();
        var right = new ObservableCollection<SubtitleLineViewModel>();
        for (var i = 0; i < 1000; i++)
        {
            var text = i < 450 ? "Line " + i : "Line " + i + Environment.NewLine + "second" + Environment.NewLine + "third";
            left.Add(MakeLine(text, i * 2000, i + 1));
            right.Add(MakeLine(i % 3 == 0 ? text + " x" : text, i * 2000, i + 1));
        }

        var vm = Open(left, right);
        var window = new CompareWindow(vm) { Width = 1300, Height = 800 };
        _windows.Add(window);
        window.Show();
        window.Activate();
        Settle(window);

        var scrollViewer = vm.RowsView!.GetVisualDescendants().OfType<ScrollViewer>().First();
        vm.SelectRow(420);
        Settle(window);
        ((Control)vm.RowsView!.ContainerFromIndex(420)!).Focus();
        Settle(window);
        while (FirstVisibleRow(vm, scrollViewer) < 500)
        {
            scrollViewer.Offset = new Vector(0, scrollViewer.Offset.Y + 300);
            Settle(window);
        }

        return (vm, window, scrollViewer);
    }

    private static int FirstVisibleRow(CompareViewModel vm, ScrollViewer scrollViewer) =>
        VisibleRows(vm, scrollViewer).First().Index;

    private CompareViewModel Open(ObservableCollection<SubtitleLineViewModel> left, ObservableCollection<SubtitleLineViewModel> right)
    {
        var vm = new CompareViewModel(new FileHelper(), new FolderHelper());
        vm.Initialize(left, "left.srt", right, "right.srt", false);
        Settle();
        return vm;
    }

    private static ObservableCollection<SubtitleLineViewModel> MakeLines(params (string Text, int StartMs)[] lines)
    {
        var result = new ObservableCollection<SubtitleLineViewModel>();
        for (var i = 0; i < lines.Length; i++)
        {
            result.Add(MakeLine(lines[i].Text, lines[i].StartMs, i + 1));
        }

        return result;
    }

    private static SubtitleLineViewModel MakeLine(string text, int startMs, int number)
    {
        return new SubtitleLineViewModel(new Paragraph(text, startMs, startMs + 1500), null!)
        {
            Number = number,
        };
    }

    private static void Settle(Window? window = null)
    {
        for (var pump = 0; pump < 12; pump++)
        {
            Dispatcher.UIThread.RunJobs();
            window?.UpdateLayout();
        }
    }
}
