using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Options.Settings.WaveformToolbarItems;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Item = Nikse.SubtitleEdit.Logic.Config.SeWaveformToolbarItemType;

namespace UITests.Features.Main;

/// <summary>
/// Layout 14's track rows above the waveform as an option for every layout (#16354): the rows
/// appear on request, and the waveform's fixed-height row grows by their height so the waveform
/// itself keeps its size.
/// </summary>
public class TimelineTracksAllLayoutsTests
{
    [AvaloniaTheory]
    [InlineData(1.0, 24)]
    [InlineData(1.25, 30)]
    public async Task ToolbarChangesApplyToWholeItemsAndKeepTheResizedWaveform(double scale, double expectedSize)
    {
        using var scope = new FreshSettings();
        Se.Settings.General.LayoutNumber = 1;
        Se.Settings.Appearance.FontScale = scale;
        Item[] visible = [Item.Play, Item.HorizontalZoom, Item.VerticalZoom, Item.PlaybackSpeed, Item.VideoSeek, Item.More];
        foreach (var item in Se.Settings.Waveform.ToolbarItems)
        {
            item.IsVisible = visible.Contains(item.Type);
        }

        var (window, vm) = CreateMainViewModel();
        try
        {
            FindWaveformRow(vm)!.Height = new GridLength(240);
            Settle(window);
            var task = vm.ConfigureWaveformToolbarItemsCommand.ExecuteAsync(null);
            Settle(window);
            var dialog = Assert.Single(window.OwnedWindows.OfType<WaveformToolbarItemsWindow>());
            var editor = Assert.IsType<WaveformToolbarItemsViewModel>(dialog.DataContext);
            var fields = dialog.GetVisualDescendants().OfType<NumericUpDown>().Where(n => n.IsEffectivelyVisible).ToArray();
            Assert.Equal(3, fields.Length);
            foreach (var type in visible)
            {
                editor.SelectedToolbarItem = editor.ToolbarItems.Single(i => i.Type == type);
                fields[0].Value = 24;
                fields[1].Value = 31;
                fields[2].Value = 17;
            }

            editor.OkCommand.Execute(null);
            await task;
            Settle(window);

            Assert.Equal(240, FindWaveformRow(vm)!.Height.Value, 1);
            var toolbar = Assert.IsType<WrapPanel>(vm.ButtonWaveformPlay.Parent);
            Assert.Equal(visible.Length, toolbar.Children.Count);
            Assert.All(toolbar.Children, child => Assert.Equal(new Thickness(31, 0, 17, 0), child.Margin));
            Assert.All(toolbar.Children.OfType<Button>(), button => Assert.Equal(expectedSize, button.FontSize));
            var combos = toolbar.GetVisualDescendants().OfType<ComboBox>().ToList();
            Assert.Equal(2, combos.Count);
            Assert.All(combos, combo =>
            {
                Assert.Equal(expectedSize, combo.FontSize);
                Assert.True(combo.Bounds.Height > 22);
            });
            var zooms = toolbar.Children.OfType<StackPanel>().Where(panel => panel.GetVisualDescendants().OfType<Slider>().Any()).ToList();
            Assert.Equal(2, zooms.Count);
            foreach (var zoom in zooms)
            {
                Assert.Equal(24, Assert.Single(zoom.Children.OfType<Optris.Icons.Avalonia.Icon>()).FontSize);
                Assert.Contains(zoom.GetVisualDescendants().OfType<TextBlock>(), label => label.FontSize == expectedSize);
            }
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RowsAreIndependentAndRepeatedSettingsRestoresKeepTheWaveformHeight(bool subtitles, bool video)
    {
        using var scope = new SettingsScope("General.LayoutNumber", "Waveform.ShowTimelineTracks", "Waveform.TimelineShowThumbnails",
            "Waveform.TimelineThumbnailHeight");
        Se.Settings.General.LayoutNumber = 1;
        Se.Settings.Waveform.ShowTimelineTracks = subtitles;
        Se.Settings.Waveform.TimelineShowThumbnails = video;
        Se.Settings.Waveform.TimelineThumbnailHeight = 54;
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.AudioVisualizer!.WavePeaks = WavePeakData2.CreatePlaceholder(120);
            var extra = TimelineTracks.GetTotalHeight(subtitles ? 1 : 0, video);
            FindWaveformRow(vm)!.Height = new GridLength(200 + extra);
            Settle(window);
            for (var i = 0; i < 2; i++)
            {
                // Settings are updated before the old layout is saved and rebuilt.
                Se.Settings.Waveform.TimelineThumbnailHeight = i == 0 ? 120 : 20;
                extra = TimelineTracks.GetTotalHeight(subtitles ? 1 : 0, video);
                var positions = InitLayout.SaveLayoutPositions((Grid)vm.ContentGrid.Children[0]);
                InitLayout.MakeLayout(vm.MainView!, vm, 1);
                InitLayout.RestoreLayoutPositions(positions, (Grid)vm.ContentGrid.Children[0]);
                Settle(window);

                var tracks = window.GetVisualDescendants().OfType<TimelineTracks>().SingleOrDefault();
                Assert.Equal(subtitles || video, tracks != null);
                Assert.Equal(video, tracks?.ShowVideoRow ?? false);
                Assert.Equal(subtitles ? 1 : 0, tracks?.TrackCount ?? 0);
                Assert.Equal(!subtitles, vm.AudioVisualizer!.ShowParagraphText);
                Assert.Equal(200 + extra, FindWaveformRow(vm)!.Height.Value, 1);
            }

            var toggle = Assert.Single(vm.AudioVisualizer!.MenuFlyout.Items.OfType<MenuItem>(),
                m => Equals(m.Header, Se.Language.Waveform.TimelineShowThumbnails));
            toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Settle(window);
            Assert.Equal(!video, window.GetVisualDescendants().OfType<TimelineTracks>().SingleOrDefault()?.ShowVideoRow ?? false);
            Assert.Equal(200 + TimelineTracks.GetTotalHeight(subtitles ? 1 : 0, !video), FindWaveformRow(vm)!.Height.Value, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task NewFileClearsWaveformActionsWhenNoPeaksWereLoaded()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.AudioVisualizer!.ShowClickToGenerateHint = true;
            await vm.CommandFileNewCommand.ExecuteAsync(null);
            Settle(window);
            Assert.False(vm.AudioVisualizer.ShowClickToGenerateHint);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(12)]
    public void TrackRowsFollowWaveformAndResetOnVideoClose(int layout)
    {
        using var _ = new SettingsScope("General.LayoutNumber", "Waveform.ShowTimelineTracks");
        Se.Settings.General.LayoutNumber = layout;
        Se.Settings.Waveform.ShowTimelineTracks = true;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var tracks = window.GetVisualDescendants().OfType<TimelineTracks>().SingleOrDefault();
            Assert.NotNull(tracks);
            Assert.False(vm.AudioVisualizer!.ShowParagraphText);
            Assert.False(tracks.IsVisible);
            vm.AudioVisualizer.WavePeaks = WavePeakData2.CreatePlaceholder(120);
            Assert.True(tracks.IsVisible);

            var row = FindWaveformRow(vm);
            if (row != null)
            {
                Assert.Equal(InitLayout.WaveFormHeight + tracks.Height, row.Height.Value, 1);
            }

            vm.AudioVisualizer.ShowClickToGenerateHint = true;
            vm.CommandVideoCloseCommand.Execute(null);
            Assert.False(vm.AudioVisualizer.ShowClickToGenerateHint);
            Assert.Null(vm.AudioVisualizer.WavePeaks);
            Assert.False(tracks.IsVisible);
            if (row != null)
            {
                Assert.Equal(InitLayout.WaveFormHeight, row.Height.Value, 1);
            }
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void SettingOff_NoTrackRows()
    {
        using var _ = new SettingsScope("General.LayoutNumber", "Waveform.ShowTimelineTracks");
        Se.Settings.General.LayoutNumber = 1;
        Se.Settings.Waveform.ShowTimelineTracks = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            Assert.Empty(window.GetVisualDescendants().OfType<TimelineTracks>());
            Assert.True(vm.AudioVisualizer!.ShowParagraphText);
            Assert.Equal(InitLayout.WaveFormHeight, FindWaveformRow(vm)!.Height.Value, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void Toggle_RebuildsTheLayoutWithTheRows()
    {
        using var _ = new SettingsScope("General.LayoutNumber", "Waveform.ShowTimelineTracks");
        Se.Settings.General.LayoutNumber = 1;
        Se.Settings.Waveform.ShowTimelineTracks = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.ToggleWaveformTimelineTracksCommand.Execute(null);
            Settle(window);

            Assert.True(Se.Settings.Waveform.ShowTimelineTracks);
            Assert.Single(window.GetVisualDescendants().OfType<TimelineTracks>());

            vm.ToggleWaveformTimelineTracksCommand.Execute(null);
            Settle(window);

            Assert.False(Se.Settings.Waveform.ShowTimelineTracks);
            Assert.Empty(window.GetVisualDescendants().OfType<TimelineTracks>());
            Assert.Equal(InitLayout.WaveFormHeight, FindWaveformRow(vm)!.Height.Value, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void ThumbnailsOff_ShrinksTheRowWithTheTracks()
    {
        using var _ = new SettingsScope("General.LayoutNumber", "Waveform.ShowTimelineTracks", "Waveform.TimelineShowThumbnails");
        Se.Settings.General.LayoutNumber = 1;
        Se.Settings.Waveform.ShowTimelineTracks = true;
        Se.Settings.Waveform.TimelineShowThumbnails = true;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var tracks = window.GetVisualDescendants().OfType<TimelineTracks>().Single();
            var row = FindWaveformRow(vm)!;
            vm.AudioVisualizer!.WavePeaks = WavePeakData2.CreatePlaceholder(120);
            var before = row.Height.Value;

            tracks.ShowVideoRow = false;
            Settle(window);

            Assert.Equal(InitLayout.WaveFormHeight + tracks.Height, row.Height.Value, 1);
            Assert.True(row.Height.Value < before);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    /// <summary>The fixed-height row holding the waveform, if the layout has one.</summary>
    private static RowDefinition? FindWaveformRow(MainViewModel vm)
    {
        Control child = vm.AudioVisualizer!;
        while (child.Parent is Control parent && child != vm.ContentGrid)
        {
            if (parent is Grid grid && grid.RowDefinitions.Count > 0)
            {
                var row = grid.RowDefinitions[Math.Clamp(Grid.GetRow(child), 0, grid.RowDefinitions.Count - 1)];
                if (row.Height.IsAbsolute)
                {
                    return row;
                }
            }

            child = parent;
        }

        return null;
    }

    private static void Settle(Window window)
    {
        for (var pump = 0; pump < 8; pump++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static (Window Window, MainViewModel Vm) CreateMainViewModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1400, Height = 900 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Settle(window);

        var vm = (MainViewModel)view.DataContext!;
        window.SuppressSaveChangesPromptOnClose(vm);
        return (window, vm);
    }

    private static void CloseWindow(Window window, MainViewModel vm)
    {
        foreach (var ownedWindow in window.OwnedWindows.ToArray())
        {
            ownedWindow.Close();
        }

        window.Closing -= vm.OnClosing;
        if (window.IsVisible)
        {
            window.Close();
        }
    }
}
