using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Tools.FixCommonErrors;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Tools.FixCommonErrors;

/// <summary>
/// Step 2's edit box has the main window's start time, duration and line break controls
/// (PR #16082 feedback), and what they change goes into the fixed subtitle.
/// </summary>
public class FixCommonErrorsEditBoxTests
{
    private static (FixCommonErrorsViewModel Vm, SubtitleLineViewModel Line, Paragraph Paragraph) MakeVm(string text)
    {
        var vm = new FixCommonErrorsViewModel(null!, null!, null!);
        var paragraph = new Paragraph(text, 1000, 3000);
        vm.FixedSubtitle.Paragraphs.Add(paragraph);
        var line = new SubtitleLineViewModel(paragraph, new SubRip());
        vm.Paragraphs.Add(line);
        vm.SelectedParagraph = line;
        return (vm, line, paragraph);
    }

    [AvaloniaFact]
    public void StartTime_MovesTheLine_KeepingItsDuration()
    {
        var (_, line, paragraph) = MakeVm("Hello");

        line.StartTimeKeepDuration = TimeSpan.FromMilliseconds(1500);

        Assert.Equal(1500, paragraph.StartTime.TotalMilliseconds);
        Assert.Equal(3500, paragraph.EndTime.TotalMilliseconds);
    }

    [AvaloniaFact]
    public void Duration_MovesTheEndTime()
    {
        var (_, line, paragraph) = MakeVm("Hello");

        line.Duration = TimeSpan.FromMilliseconds(4000);

        Assert.Equal(1000, paragraph.StartTime.TotalMilliseconds);
        Assert.Equal(5000, paragraph.EndTime.TotalMilliseconds);
    }

    [AvaloniaFact]
    public void AutoBreakAndUnbreak_ChangeTheSelectedLine()
    {
        var (vm, line, paragraph) = MakeVm("This is a rather long line of text that really should be broken in two.");

        vm.AutoBreakCommand.Execute(null);
        Assert.Contains(Environment.NewLine, paragraph.Text);

        vm.UnbreakCommand.Execute(null);
        Assert.DoesNotContain(Environment.NewLine, line.Text);
        Assert.Equal(line.Text, paragraph.Text);
    }

    private static void ClickRow(Window window, TableView grid, int index)
    {
        // Click past the Apply checkbox in the fixes grid.
        var row = grid.ContainerFromIndex(index)!;
        var point = row.TranslatePoint(new Point(110, row.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void SelectingAnotherPreviewLine_ClearsHighlightButKeepsApplyChecked()
    {
        var (vm, first, paragraph) = MakeVm("Hello");
        paragraph.Number = first.Number = 1;
        var other = new Paragraph("World", 4000, 5000) { Number = 2 };
        vm.FixedSubtitle.Paragraphs.Add(other);
        var second = new SubtitleLineViewModel(other, new SubRip());
        vm.Paragraphs.Add(second);
        vm.IsStepOne = false;
        var window = new FixCommonErrorsWindow(vm);
        try
        {
            var fix = new FixDisplayItem(other, 2, "Spaces", " World", "World", true);
            vm.VisibleFixes.Add(fix);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var fixes = window.GetVisualDescendants().OfType<TableView>()
                .Single(grid => grid.ItemsSource == vm.VisibleFixes);

            ClickRow(window, fixes, 0);
            Assert.Same(second, vm.SelectedParagraph);
            Assert.Same(fix, vm.SelectedFix);

            ClickRow(window, vm.GridSubtitles, 0);
            Assert.Same(first, vm.SelectedParagraph);
            Assert.Null(fixes.SelectedItem);
            Assert.Null(vm.SelectedFix);
            Assert.True(fix.IsSelected);

            ClickRow(window, fixes, 0);
            Assert.Same(second, vm.SelectedParagraph);
            Assert.Same(fix, fixes.SelectedItem);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClickingAlreadySelectedFirstFix_ReturnsPreviewToItsLine(bool selectByClick)
    {
        var (vm, first, paragraph) = MakeVm("Hello");
        paragraph.Number = first.Number = 1;
        for (var i = 2; i <= 50; i++)
        {
            var other = new Paragraph("World", i * 3000, i * 3000 + 1000) { Number = i };
            vm.FixedSubtitle.Paragraphs.Add(other);
            vm.Paragraphs.Add(new SubtitleLineViewModel(other, new SubRip()));
        }

        vm.IsStepOne = false;
        var window = new FixCommonErrorsWindow(vm);
        try
        {
            var fix = new FixDisplayItem(paragraph, 1, "Spaces", " Hello", "Hello", true);
            vm.VisibleFixes.Add(fix);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var fixes = window.GetVisualDescendants().OfType<TableView>()
                .Single(grid => grid.ItemsSource == vm.VisibleFixes);
            Assert.Null(fixes.SelectedItem);
            if (selectByClick)
            {
                // A quick second click on the same row can be recognized as a double tap.
                ClickRow(window, fixes, 0);
            }
            else
            {
                fixes.SelectedIndex = 0;
            }

            Assert.Same(fix, fixes.SelectedItem);
            var preview = vm.GridSubtitles.GetRowsScrollViewer()!;
            preview.ScrollToEnd();
            Dispatcher.UIThread.RunJobs();
            Assert.True(preview.Offset.Y > 0);
            Assert.Same(first, vm.GridSubtitles.SelectedItem);

            ClickRow(window, fixes, 0);
            Assert.Equal(0, preview.Offset.Y);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Window_HasTheTimeAndBreakControls()
    {
        var (vm, _, _) = MakeVm("Hello");
        vm.IsStepOne = false;
        var window = new FixCommonErrorsWindow(vm);
        try
        {
            var descendants = window.GetLogicalDescendants().ToList();
            Assert.Contains(descendants.OfType<TimeCodeUpDown>(), c => AutomationProperties.GetName(c) == Se.Language.General.StartTime);
            Assert.Contains(descendants.OfType<SecondsUpDown>(), c => AutomationProperties.GetName(c) == Se.Language.General.Duration);
            Assert.Contains(descendants.OfType<Button>(), b => AutomationProperties.GetName(b) == Se.Language.Main.AutoBreakHint);
            Assert.Contains(descendants.OfType<Button>(), b => AutomationProperties.GetName(b) == Se.Language.Main.UnbreakHint);
        }
        finally
        {
            window.Close();
        }
    }
}
