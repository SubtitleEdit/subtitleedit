using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Features.Video.SpeechToText;

/// <summary>
/// The speech-to-text window builds its layout in code. Grid.Row values past the last
/// RowDefinition silently clamp onto the final row, which once put the post-processing and
/// advanced-settings labels on top of the "Transcribing..." / "Time elapsed" text when the
/// Google Cloud engine added rows without extending the definitions. The settings now live in
/// their own scrolling column, with the progress strip and the buttons in rows of their own.
/// </summary>
public class SpeechToTextWindowLayoutTests : TestWithFreshSettings
{
    private readonly List<Window> _windows = new();

    protected override void CleanUp()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();
    }

    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private (SpeechToTextWindow Window, SpeechToTextViewModel Vm, Grid Grid) BuildWindow()
    {
        var vm = new SpeechToTextViewModel(new WindowService(new NullServiceProvider()), new FileHelper(), new FolderHelper());
        var window = new SpeechToTextWindow(vm);
        _windows.Add(window);
        return (window, vm, Assert.IsType<Grid>(window.Content));
    }

    private static Control Named(Window window, string name) =>
        window.GetLogicalDescendants().OfType<Control>().Single(c => c.Name == name);

    [AvaloniaFact]
    public async Task DeviceBadge_FollowsWorkerUpdatesBesideProgressAndLeavesTimerAlone()
    {
        var (window, vm, _) = BuildWindow();
        vm.ProgressOpacity = 1;
        vm.ProgressText = "Transcribing 42%";
        vm.ElapsedText = "Time elapsed: 01:24";
        var progress = Named(window, SpeechToTextWindow.ProgressPanelName);
        var labels = progress.GetLogicalDescendants().OfType<TextBlock>().ToList();
        var status = Assert.Single(labels, t => t.Text == vm.ProgressText);
        var row = Assert.IsType<Grid>(status.Parent);
        var badge = Assert.IsType<Border>(row.Children[1]);
        Assert.False(badge.IsVisible);

        await Task.Run(() => vm.ComputeDevice = "CUDA0");
        Dispatcher.UIThread.RunJobs();
        Assert.True(badge.IsVisible);
        Assert.Contains(badge.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "CUDA0");
        Assert.Contains(labels, t => t.Text == "Time elapsed: 01:24");

        vm.ProgressText = new string('W', 250);
        row.Measure(new Avalonia.Size(300, 50));
        row.Arrange(new Avalonia.Rect(0, 0, 300, 50));
        Assert.True(badge.Bounds.Width > 0);
        Assert.True(badge.Bounds.Right <= 300);
        Assert.True(status.Bounds.Right <= badge.Bounds.Left);

        vm.ComputeDevice = string.Empty;
        Assert.False(badge.IsVisible);
    }

    [AvaloniaFact]
    public void EveryChild_SitsInsideTheDefinedRows()
    {
        var (window, _, _) = BuildWindow();

        foreach (var grid in window.GetLogicalDescendants().OfType<Grid>().Where(g => g.RowDefinitions.Count > 0))
        {
            var rowCount = grid.RowDefinitions.Count;
            foreach (var child in grid.Children)
            {
                var row = Grid.GetRow(child);
                var span = Grid.GetRowSpan(child);
                Assert.True(row + span <= rowCount, $"{child.GetType().Name} at row {row} span {span} exceeds {rowCount} rows");
            }
        }
    }

    [AvaloniaFact]
    public async Task ModeButtons_FollowTranscriptionStateFromWorkerThread()
    {
        var (window, vm, _) = BuildWindow();
        var buttons = window.GetLogicalDescendants().OfType<Button>()
            .Where(b => b.Command == vm.SingleModeCommand || b.Command == vm.BatchModeCommand).ToList();
        Assert.Equal(2, buttons.Count);

        foreach (var enabled in new[] { false, true })
        {
            await Task.Run(() => vm.IsTranscribeEnabled = enabled);
            Dispatcher.UIThread.RunJobs();
            Assert.All(buttons, button => Assert.Equal(enabled, button.IsEnabled));
        }
    }

    [AvaloniaFact]
    public async Task ToolsLogDialog_OffersOpenLogAndDefaultsToOk()
    {
        var (_, vm, _) = BuildWindow();
        var owner = new Window();
        _windows.Add(owner);
        vm.Window = owner;
        owner.Show();

        var task = vm.ShowToolsLogDialog(Se.Language.General.Error,
            string.Format(Se.Language.Video.AudioToText.CouldNotGenerateAudioFileX, 69));
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(owner.OwnedWindows.OfType<MessageBox>());
        var buttons = dialog.GetLogicalDescendants().OfType<Button>().ToList();
        Assert.Equal(2, buttons.Count);
        var openLog = Assert.Single(buttons, b => Equals(b.Content, Se.Language.Video.AudioToText.OpenLog));
        var ok = Assert.Single(buttons, b => b.Classes.Contains("primary"));
        Assert.NotSame(openLog, ok);
        ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await task;
        Assert.Empty(owner.OwnedWindows);
    }

    [AvaloniaFact]
    public void ProgressAndButtons_HaveRowsOfTheirOwn()
    {
        var (window, _, grid) = BuildWindow();

        var progress = Named(window, SpeechToTextWindow.ProgressPanelName);
        var buttons = Named(window, SpeechToTextWindow.ButtonBarName);
        Assert.Same(grid, progress.Parent);
        Assert.Same(grid, buttons.Parent);

        var progressRow = Grid.GetRow(progress);
        var buttonRow = Grid.GetRow(buttons);
        Assert.NotEqual(progressRow, buttonRow);
        foreach (var row in new[] { progressRow, buttonRow })
        {
            Assert.Single(grid.Children, c => Grid.GetRow(c) == row);
            Assert.True(grid.RowDefinitions[row].Height.IsAuto);
        }
    }

    [AvaloniaFact]
    public void SettingsAndConsoleLog_ShareTheStretchingRowAboveProgress()
    {
        var (window, vm, grid) = BuildWindow();

        var progressRow = Grid.GetRow(Named(window, SpeechToTextWindow.ProgressPanelName));
        var content = grid.Children.Single(c => Grid.GetRow(c) < progressRow);
        Assert.True(grid.RowDefinitions[Grid.GetRow(content)].Height.IsStar);

        // The settings column scrolls, so no settings row can spill onto the progress text
        var settings = Named(window, SpeechToTextWindow.SettingsPanelName);
        Assert.Contains(settings, content.GetLogicalDescendants());
        Assert.IsType<ScrollViewer>(((Border)settings).Child);

        Assert.Contains(vm.TextBoxConsoleLogSingle, content.GetLogicalDescendants());
        Assert.Contains(vm.TextBoxConsoleLogBatch, content.GetLogicalDescendants());
    }
}
