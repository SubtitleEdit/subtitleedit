using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic.Config;
using System.Text.Json;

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
        using var scope = new SettingsScope("Appearance.CurrentLayoutPositions");
        var (window, vm) = CreateMainViewModel();
        try
        {
            var oldRow = Assert.IsType<RowDefinition>(vm.EditSectionRow);
            var dragged = oldRow.MinHeight + 150;
            oldRow.Height = new GridLength(dragged, GridUnitType.Pixel);
            Dispatcher.UIThread.RunJobs();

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
    [InlineData(15, true)] // Subtitle grid only.
    [InlineData(1, false)]
    public void Reopening_RestoresDraggedEditSectionHeightOnlyWhenEnabled(int layout, bool remember)
    {
        var previous = Se.Settings;
        var previousServices = Locator.Services;
        try
        {
            var path = Path.Combine(SettingsIsolationFixture.SettingsDirectory, Guid.NewGuid() + ".json");
            Se.Settings = new Se();
            Se.Settings.General.SettingsBackupOn = false;
            Se.Settings.General.LayoutNumber = layout;
            Se.Settings.Appearance.ShowUpDownEndTime = true;
            var (window, vm) = CreateMainViewModel();
            double dragged;
            double initialHeight;
            try
            {
                var row = Assert.IsType<RowDefinition>(vm.EditSectionRow);
                initialHeight = row.Height.Value;
                dragged = row.MinHeight + 90;
                row.Height = new GridLength(dragged);
                Dispatcher.UIThread.RunJobs();

                // Save as OnClosing does, without running unrelated shutdown cleanup.
                Se.Settings.Appearance.CurrentLayoutPositions = InitLayout.SaveLayoutPositions((Grid)vm.ContentGrid.Children[0]);
                Se.Settings.General.RememberPositionAndSize = remember;
                Se.SaveSettings(path);
            }
            finally
            {
                CloseWindow(window, vm);
            }

            Se.Settings = JsonSerializer.Deserialize(File.ReadAllText(path), SeJsonContext.Default.Se)!;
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
            Locator.Services = previousServices;
            Se.Settings = previous;
            Se.UpdateLibSeSettings();
        }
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
