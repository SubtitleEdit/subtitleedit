using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Features.Options.Settings;

namespace UITests.Features.Main;

/// <summary>
/// Settings OK/Apply rebuilds the whole main layout, which creates a new edit section row.
/// A text box the user had dragged taller snapped back to its minimum size (#15318).
/// </summary>
public class EditSectionHeightAfterApplySettingsTests
{
    [AvaloniaFact]
    public void ApplySettings_KeepsDraggedEditSectionHeight()
    {
        using var scope = new MainLayoutScope();
        Se.Settings.General.LayoutNumber = 1;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var oldRow = Assert.IsType<RowDefinition>(vm.EditSectionRow);
            var dragged = DragEditor(window, oldRow, 60);

            vm.ApplySettings();
            Dispatcher.UIThread.RunJobs();

            var newRow = Assert.IsType<RowDefinition>(vm.EditSectionRow);
            Assert.NotSame(oldRow, newRow);
            Assert.Equal(dragged, newRow.Height.Value, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(1, true)]  // Below the subtitle grid, inside the video split.
    [InlineData(7, true)]  // Edit row in the first nested grid.
    [InlineData(10, true)] // Detached, below the waveform.
    [InlineData(12, true)]
    [InlineData(13, true)]
    [InlineData(13, true, true)] // Drag all the way down to the measured minimum.
    [InlineData(1, true, false, true)] // Editor above the subtitle grid.
    [InlineData(15, true)] // Subtitle grid only.
    [InlineData(1, false)]
    public void Reopening_RestoresDraggedEditSectionHeightOnlyWhenEnabled(int layout, bool remember, bool minimum = false, bool above = false)
    {
        var previous = Se.Settings;
        var previousServices = Locator.Services;
        var previousPath = Se.SettingsFilePathOverride;
        try
        {
            Se.SettingsFilePathOverride = Path.Combine(SettingsIsolationFixture.SettingsDirectory, Guid.NewGuid() + ".json");
            Se.Settings = new Se();
            Se.Settings.General.SettingsBackupOn = false;
            Se.Settings.General.LayoutNumber = layout;
            Se.Settings.Appearance.ShowUpDownEndTime = true;
            Se.Settings.General.RememberPositionAndSize = remember;
            Se.Settings.Appearance.SubtitleEditBoxPosition = (above ? SubtitleEditBoxPosition.Above : SubtitleEditBoxPosition.Below).ToString();
            var (window, vm) = CreateMainViewModel();
            double dragged;
            double initialHeight;
            try
            {
                var row = Assert.IsType<RowDefinition>(vm.EditSectionRow);
                initialHeight = row.Height.Value;
                Assert.Equal(0, InitLayout.SaveLayoutPositions((Grid)vm.ContentGrid.Children[0]).EditSectionHeight);
                dragged = DragEditor(window, row, minimum ? -90 : 60);
                if (minimum)
                {
                    Assert.Equal(row.MinHeight, dragged, 1);
                    vm.ApplySettings();
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(dragged, vm.EditSectionRow!.Height.Value, 1);
                }

                window.Close();
                Assert.False(window.IsVisible);
            }
            finally
            {
                CloseWindow(window, vm);
            }

            Se.LoadSettings();
            Assert.Equal(dragged, Se.Settings.Appearance.CurrentLayoutPositions.EditSectionHeight, 1);
            var (reopened, next) = CreateMainViewModel();
            try
            {
                var row = Assert.IsType<RowDefinition>(next.EditSectionRow);
                Assert.True(row.Height.IsAbsolute);
                Assert.Equal(remember ? dragged : initialHeight, row.Height.Value, 1);
            }
            finally
            {
                CloseWindow(reopened, next);
            }
        }
        finally
        {
            Se.SettingsFilePathOverride = previousPath;
            Locator.Services = previousServices;
            Se.Settings = previous;
            Se.UpdateLibSeSettings();
        }
    }

    [AvaloniaFact]
    public void LegacyNestedEditorHeight_SurvivesUpgradeAndKeyboardAdjustment()
    {
        using var scope = new MainLayoutScope();
        Se.Settings.General.LayoutNumber = 7;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var grid = (Grid)vm.ContentGrid.Children[0];
            var row = vm.EditSectionRow!;
            var splitter = FindSplitter(window, row);
            var positions = InitLayout.SaveLayoutPositions(grid);
            positions.NestedRowHeights[Grid.GetRow(splitter)] = 245;
            InitLayout.RestoreLayoutPositions(positions, grid);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(245, row.Height.Value);
            Assert.Equal(245, InitLayout.SaveLayoutPositions(grid).EditSectionHeight);

            Assert.True(splitter.Focus());
            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(245, row.Height.Value);
            Assert.Equal(row.Height.Value, InitLayout.SaveLayoutPositions(grid).EditSectionHeight);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task ReopeningRecentFile_RestoresEditorAfterStartupLayout()
    {
        var previous = Se.Settings;
        var services = Locator.Services;
        var startupDone = Program.StartupFileDecisionDone;
        try
        {
            Se.Settings = new Se();
            Se.Settings.General.LayoutNumber = 13;
            Se.Settings.Video.AutoOpen = false;
            var file = Path.Combine(SettingsIsolationFixture.SettingsDirectory, Guid.NewGuid() + ".srt");
            Directory.CreateDirectory(SettingsIsolationFixture.SettingsDirectory);
            File.WriteAllText(file, "1\n00:00:01,000 --> 00:00:02,000\nRemember me\n");
            Se.Settings.File.RecentFiles.Add(new RecentFile { SubtitleFileName = file });
            Se.Settings.Appearance.CurrentLayoutPositions = new InitLayout.LayoutPositions
            {
                EditSectionHeight = 235,
            };
            var (window, vm) = CreateMainViewModel();
            try
            {
                for (var i = 0; i < 200 && !vm.Subtitles.Any(s => s.Text == "Remember me"); i++)
                {
                    await Task.Delay(20);
                }

                Assert.Contains(vm.Subtitles, s => s.Text == "Remember me");
                Assert.Equal(235, vm.EditSectionRow!.Height.Value, 1);
            }
            finally
            {
                CloseWindow(window, vm);
            }
        }
        finally
        {
            Program.StartupFileDecisionDone = startupDone;
            Locator.Services = services;
            Se.Settings = previous;
            Se.UpdateLibSeSettings();
        }
    }

    private static GridSplitter FindSplitter(Window window, RowDefinition row) =>
        window.GetVisualDescendants().OfType<GridSplitter>().Single(s =>
            s.Parent is Grid grid && grid.RowDefinitions.IndexOf(row) == Grid.GetRow(s));

    private static double DragEditor(Window window, RowDefinition row, double delta)
    {
        var splitter = FindSplitter(window, row);
        var initial = row.Height.Value;
        var line = splitter.GetVisualDescendants().OfType<Border>().Single(b => b.Height == 1);
        var normal = line.Background;
        Assert.True(splitter.Bounds.Height >= 8);
        var start = splitter.TranslatePoint(new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2), window)!.Value;
        window.MouseMove(start);
        Assert.NotSame(normal, line.Background);
        window.MouseDown(start, MouseButton.Left);
        var dy = splitter.VerticalAlignment == VerticalAlignment.Top ? -delta : delta;
        for (var i = 1; i <= 6; i++)
        {
            window.MouseMove(new Point(start.X, start.Y + dy * i / 6), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
        }

        window.MouseUp(new Point(start.X, start.Y + dy), MouseButton.Left);
        window.MouseMove(new Point(2, 2));
        Dispatcher.UIThread.RunJobs();
        Assert.Same(normal, line.Background);
        Assert.Equal(Math.Max(initial + delta, row.MinHeight), row.Height.Value, 1);
        return row.Height.Value;
    }

    private static (Window Window, MainViewModel Vm) CreateMainViewModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        return (window, (MainViewModel)view.DataContext!);
    }

    private static void CloseWindow(Window window, MainViewModel vm)
    {
        foreach (var ownedWindow in window.OwnedWindows.ToArray())
        {
            ownedWindow.Close();
        }

        window.SuppressSaveChangesPromptOnClose(vm);
        if (window.IsVisible)
        {
            window.Close();
        }
    }
}
