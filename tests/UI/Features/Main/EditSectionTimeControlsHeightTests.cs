using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

public class EditSectionTimeControlsHeightTests
{
    [AvaloniaTheory]
    [InlineData(true, false)]  // Start + End + Duration
    [InlineData(true, true)]   // Start + End + Duration + Layer + Actor (ASSA)
    [InlineData(false, false)] // default: Start + Duration
    public void TimeControls_ScrollWithinTheEditSection(bool showEndTime, bool showLayer)
    {
        var appearance = Se.Settings.Appearance;
        var oldStart = appearance.ShowUpDownStartTime;
        var oldEnd = appearance.ShowUpDownEndTime;
        var oldDuration = appearance.ShowUpDownDuration;
        var oldLabels = appearance.ShowUpDownLabels;
        var oldLayer = appearance.ShowLayer;
        appearance.ShowUpDownStartTime = true;
        appearance.ShowUpDownEndTime = showEndTime;
        appearance.ShowUpDownDuration = true;
        appearance.ShowUpDownLabels = true;
        appearance.ShowLayer = showLayer;

        var (window, vm) = CreateMainViewModel();
        try
        {
            if (showLayer)
            {
                vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f.Name == "Advanced Sub Station Alpha");
                vm.ShowLayer = true;
                vm.ShowActorBox = true;
            }

            Dispatcher.UIThread.RunJobs();

            var textEditGrid = Assert.Single(window.GetLogicalDescendants().OfType<Grid>(), g => g.Name == "SubtitleTextEditGrid");
            var editGrid = Assert.IsType<Grid>(textEditGrid.GetLogicalParent());
            var scroll = Assert.Single(editGrid.Children.OfType<ScrollViewer>());
            var timeControls = Assert.IsType<StackPanel>(scroll.Content);
            Assert.Equal(InitListViewAndEditBox.TimeControlsPanelName, timeControls.Name);

            var visible = timeControls.Children.Where(c => c.IsVisible).ToList();
            Assert.Equal(showEndTime ? (showLayer ? 5 : 3) : 2, visible.Count);

            Assert.True(scroll.Bounds.Bottom <= editGrid.Bounds.Height + 0.5);
            if (showLayer)
            {
                Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
                Assert.True(scroll.Viewport.Width < scroll.Bounds.Width);
                var panelWidth = timeControls.Bounds.Width;
                var start = vm.EditBoxStartTimeUpDown!;
                var originalTime = start.Value;
                var point = start.TranslatePoint(new Point(30, start.Bounds.Height / 2), window)!.Value;
                window.MouseWheel(point, new Vector(0, -1));
                Dispatcher.UIThread.RunJobs();
                Assert.True(scroll.Offset.Y > 0);
                Assert.Equal(originalTime, start.Value);

                scroll.ScrollToEnd();
                Dispatcher.UIThread.RunJobs();
                Assert.True(scroll.Offset.Y > 0);
                Assert.True(visible.Last().Bounds.Bottom <= scroll.Offset.Y + scroll.Viewport.Height + 0.5);

                vm.EditSectionRow!.Height = new GridLength(350);
                Dispatcher.UIThread.RunJobs();
                Assert.True(scroll.Extent.Height <= scroll.Viewport.Height);
                Assert.Equal(0, scroll.Offset.Y);
                Assert.Equal(panelWidth, timeControls.Bounds.Width, 1);
                Assert.Equal(scroll.Bounds.Width, scroll.Viewport.Width, 1);
            }
            else if (!showEndTime)
            {
                Assert.True(scroll.Extent.Height <= scroll.Viewport.Height);
            }
        }
        finally
        {
            CloseWindow(window, vm);
            appearance.ShowUpDownStartTime = oldStart;
            appearance.ShowUpDownEndTime = oldEnd;
            appearance.ShowUpDownDuration = oldDuration;
            appearance.ShowUpDownLabels = oldLabels;
            appearance.ShowLayer = oldLayer;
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
