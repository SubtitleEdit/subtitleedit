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
using Nikse.SubtitleEdit.Features.Main.MainHelpers;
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
            Assert.True(visible[showEndTime ? 2 : 1].Bounds.Bottom <= scroll.Viewport.Height + 0.5);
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
            else
            {
                Assert.True(scroll.Extent.Height <= scroll.Viewport.Height);
                if (showEndTime)
                {
                    var row = vm.EditSectionRow!;
                    row.Height = new GridLength(row.MinHeight);
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
                    scroll.ScrollToEnd();
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(scroll.Offset.Y > 0);

                    vm.ApplySettings();
                    Dispatcher.UIThread.RunJobs();
                    var rebuilt = window.GetLogicalDescendants().OfType<ScrollViewer>()
                        .Single(s => s.Content is StackPanel { Name: InitListViewAndEditBox.TimeControlsPanelName });
                    Assert.True(rebuilt.Extent.Height <= rebuilt.Viewport.Height);
                }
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

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TextBoxButtons_WrapWithinEditSectionAndMirrorSpacing(bool showBold)
    {
        var previous = Se.Settings.Appearance;
        Se.Settings.Appearance = new SeAppearance
        {
            TextBoxShowButtonItalic = true,
            TextBoxShowButtonBold = showBold,
            TextBoxShowButtonUnderline = true,
            TextBoxShowButtonAlignment = true,
            TextBoxShowButtonSplit = true,
            TextBoxShowButtonFont = true,
            TextBoxShowButtonColor = true,
            TextBoxShowButtonRemoveFormatting = true,
            TextBoxShowButtonRecordSpeech = true,
        };

        try
        {
            var (window, vm) = CreateMainViewModel();
            try
            {
                var grid = window.GetLogicalDescendants().OfType<Grid>().Single(g => g.Name == "SubtitleTextEditGrid");
                var panel = grid.GetLogicalDescendants().OfType<WrapPanel>()
                    .Single(p => p.Children.OfType<Button>().Any(b => b.Command == vm.AutoBreakCommand));
                var buttons = panel.Children.OfType<Button>().ToList();
                Assert.Equal(showBold, buttons.Any(b => b.Command == vm.ToggleLinesBoldOrSelectedTextCommand));

                foreach (var height in new[] { 140, 450, 140 })
                {
                    vm.EditSectionRow!.Height = new GridLength(height);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(height == 140, buttons.Last().Bounds.X > buttons.First().Bounds.X);
                    foreach (var button in buttons)
                    {
                        Assert.True(button.Bounds.Bottom <= panel.Bounds.Height + 0.5);
                        Assert.True(button.Bounds.Right <= panel.Bounds.Width + 0.5);
                    }
                }

                var host = Assert.IsType<Border>(panel.GetLogicalParent());
                var gap = host.Margin.Left;
                Assert.True(gap > host.Margin.Right);
                Se.Settings.Appearance.RightToLeft = true;
                RightToLeftHelper.SetRightToLeftForDataGridAndText(window);
                Assert.Equal(gap, host.Margin.Right);
            }
            finally
            {
                CloseWindow(window, vm);
            }
        }
        finally
        {
            Se.Settings.Appearance = previous;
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
