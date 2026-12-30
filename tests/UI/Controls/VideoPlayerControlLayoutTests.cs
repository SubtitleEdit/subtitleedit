using Nikse.SubtitleEdit.Controls;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Features.Options.Settings.VideoControlsItems;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Controls;

/// <summary>
/// The order and visibility of the controls under the video player can be customized (#15286).
/// </summary>
public class VideoPlayerControlLayoutTests
{
    [Theory]
    [InlineData(false, false, "1920x1080, 25 fps", "")]
    [InlineData(true, false, "1920x1080, 25 fps", " (25 fps)")]
    [InlineData(false, true, "1920x1080, 25 fps", " (1920×1080)")]
    [InlineData(true, true, "1920x1080, 25 fps", " (25 fps, 1920×1080)")]
    [InlineData(true, true, "1920x1080", " (1920×1080)")]
    [InlineData(true, true, "25 fps", " (25 fps)")]
    [InlineData(true, true, "", "")]
    public void FileNameSuffix_UsesOnlyEnabledAndAvailableDetails(bool fps, bool resolution, string stream, string expected)
    {
        var info = FfmpegMediaInfo2.ParseLog("Stream #0:0: Video: h264, " + stream);
        var settings = new SeVideo
        {
            ShowFrameRateAfterVideoFileName = fps,
            ShowResolutionAfterVideoFileName = resolution,
        };

        Assert.Equal(expected, VideoPlayerControl.FormatVideoFileNameSuffix(info, settings));
    }

    [Fact]
    public void FileNameSuffix_PreservesFractionalFrameRate()
    {
        var info = FfmpegMediaInfo2.ParseLog("Stream #0:0: Video: h264, 1920x1080, 23.976 fps");
        var settings = new SeVideo { ShowFrameRateAfterVideoFileName = true };

        Assert.Equal($" ({23.976m} fps)", VideoPlayerControl.FormatVideoFileNameSuffix(info, settings));
    }

    [AvaloniaFact]
    public async Task FileNameRefresh_UpdatesOpenPlayerAndDropsDetailsOnFileChange()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        var settings = new SeVideo();
        var info = FfmpegMediaInfo2.ParseLog("Stream #0:0: Video: h264, 1920x1080, 25 fps");
        control.VideoFileNameSuffix = path => path == "movie.mkv"
            ? VideoPlayerControl.FormatVideoFileNameSuffix(info, settings)
            : string.Empty;
        try
        {
            await control.Open("movie.mkv");
            var caption = GetControlsGrid(control).Children.OfType<TextBlock>().Single(t => t.Text == "movie.mkv");
            settings.ShowFrameRateAfterVideoFileName = true;
            control.RefreshVideoFileName();
            Assert.Equal("movie.mkv (25 fps)", caption.Text);

            settings.ShowResolutionAfterVideoFileName = true;
            control.RefreshVideoFileName();
            Assert.Equal("movie.mkv (25 fps, 1920×1080)", caption.Text);

            await control.Open("next.mkv");
            Assert.Equal("next.mkv", caption.Text);
        }
        finally
        {
            control.CloseAndDisposePlayer();
        }
    }

    private static Grid GetControlsGrid(VideoPlayerControl control)
    {
        var slider = GetPositionSlider(control);
        return (Grid)slider.Parent!;
    }

    private static Slider GetPositionSlider(VideoPlayerControl control)
    {
        return control.GetLogicalDescendants().OfType<Slider>()
            .First(p => AutomationProperties.GetName(p) == Se.Language.General.VideoPosition);
    }

    private static Button GetButton(VideoPlayerControl control, string automationName)
    {
        return control.GetLogicalDescendants().OfType<Button>()
            .First(p => AutomationProperties.GetName(p) == automationName);
    }

    private static List<SeVideoControlsItem> Order(params SeVideoControlsItemType[] types)
    {
        return types.Select((t, i) => new SeVideoControlsItem { Type = t, SortOrder = i }).ToList();
    }

    [AvaloniaFact]
    public void Default_KeepsTheClassicLayout()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        control.ApplyControlsLayout(SeVideoControlsItem.MakeDefaults());
        var grid = GetControlsGrid(control);

        Assert.Equal(5, grid.ColumnDefinitions.Count);
        Assert.True(grid.ColumnDefinitions[3].Width.IsStar);
        Assert.Equal(0, Grid.GetColumn(GetButton(control, Se.Language.General.Play)));
        Assert.Equal(1, Grid.GetColumn(GetButton(control, Se.Language.General.Stop)));
        Assert.Equal(3, Grid.GetColumn(GetPositionSlider(control)));

        var texts = grid.Children.OfType<TextBlock>().ToList();
        Assert.Equal(3, texts.Count);
        Assert.Contains(texts, p => p.HorizontalAlignment == HorizontalAlignment.Center && Grid.GetColumn(p) == 3 && Grid.GetColumnSpan(p) == 1);
    }

    [AvaloniaFact]
    public void Reordered_ButtonsFollowListOrder()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        control.ApplyControlsLayout(Order(
            SeVideoControlsItemType.PositionSlider,
            SeVideoControlsItemType.Volume,
            SeVideoControlsItemType.Play,
            SeVideoControlsItemType.Stop));

        Assert.Equal(0, Grid.GetColumn(GetPositionSlider(control)));
        Assert.Equal(2, Grid.GetColumn(GetButton(control, Se.Language.General.Play)));
        Assert.Equal(3, Grid.GetColumn(GetButton(control, Se.Language.General.Stop)));
    }

    [AvaloniaFact]
    public void FileNameBeforePositionText_SwapsTheCaptions()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        var items = SeVideoControlsItem.MakeDefaults();
        items.Single(p => p.Type == SeVideoControlsItemType.VideoFileName).SortOrder = 1;

        control.ApplyControlsLayout(items);

        var texts = GetControlsGrid(control).Children.OfType<TextBlock>().Where(p => p.VerticalAlignment == VerticalAlignment.Bottom).ToList();
        Assert.Equal(2, texts.Count);
        Assert.Contains(texts, p => p.HorizontalAlignment == HorizontalAlignment.Left);
        Assert.Contains(texts, p => p.HorizontalAlignment == HorizontalAlignment.Right);
    }

    [AvaloniaFact]
    public void HiddenItems_AreNotShown_ButHiddenSliderKeepsItsColumn()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        var grid = GetControlsGrid(control);
        var items = SeVideoControlsItem.MakeDefaults();
        foreach (var item in items.Where(p => p.Type is SeVideoControlsItemType.Play or SeVideoControlsItemType.PositionSlider or SeVideoControlsItemType.PlayerName))
        {
            item.IsVisible = false;
        }

        control.ApplyControlsLayout(items);

        Assert.DoesNotContain(grid.Children, p => p is Slider);
        Assert.DoesNotContain(grid.Children, p => p is Button b && AutomationProperties.GetName(b) == Se.Language.General.Play);
        Assert.Single(grid.ColumnDefinitions, p => p.Width.IsStar);
        Assert.Equal(2, grid.Children.OfType<TextBlock>().Count());
    }

    [AvaloniaFact]
    public void ApplyAgain_ReusesTheSameControls()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        var slider = GetPositionSlider(control);

        control.ApplyControlsLayout(Order(SeVideoControlsItemType.Volume, SeVideoControlsItemType.PositionSlider));
        control.ApplyControlsLayout(SeVideoControlsItem.MakeDefaults());

        Assert.Same(slider, GetPositionSlider(control));
        Assert.Equal(5, GetControlsGrid(control).ColumnDefinitions.Count);
    }

    [Fact]
    public void Normalize_DropsDuplicatesAndAddsMissing()
    {
        var items = new List<SeVideoControlsItem>
        {
            new() { Type = SeVideoControlsItemType.Volume, SortOrder = 5 },
            new() { Type = SeVideoControlsItemType.Volume, SortOrder = 6, IsVisible = false },
            new() { Type = (SeVideoControlsItemType)999, SortOrder = 7 },
        };

        var result = SeVideoControlsItem.Normalize(items);

        Assert.Equal(SeVideoControlsItem.MakeDefaults().Count, result.Count);
        Assert.Equal(SeVideoControlsItemType.Volume, result[0].Type);
        Assert.True(result[0].IsVisible);
        Assert.Equal(result.Count, result.Select(p => p.Type).Distinct().Count());
    }

    [AvaloniaFact]
    public void SubtitleButtons_ShownOnlyWhenEnabledAndInLayout()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        var items = SeVideoControlsItem.MakeDefaults();
        foreach (var item in items.Where(p => p.Type is SeVideoControlsItemType.PreviousSubtitle or SeVideoControlsItemType.NextSubtitle or SeVideoControlsItemType.ToggleSubtitles))
        {
            item.IsVisible = true;
        }

        control.ApplyControlsLayout(items);
        var previous = GetButton(control, Se.Language.Options.Settings.VideoControlsPreviousSubtitle);
        var next = GetButton(control, Se.Language.Options.Settings.VideoControlsNextSubtitle);
        Assert.Equal(2, Grid.GetColumn(previous));
        Assert.Equal(3, Grid.GetColumn(next));
        var toggle = GetButton(control, Se.Language.Video.ToggleSubtitlesOnVideoPlayer);
        Assert.Equal(4, Grid.GetColumn(toggle));
        Assert.False(previous.IsVisible); // dialogs without a subtitle list

        control.SubtitleButtonsIsVisible = true;
        Assert.True(previous.IsVisible);
        Assert.True(next.IsVisible);
        Assert.True(toggle.IsVisible);
        var toggleButton = Assert.IsType<NonSpaceToggleButton>(toggle);
        Assert.True(toggleButton.IsChecked);
        control.SubtitlesOnVideoIsVisible = false;
        Assert.False(toggleButton.IsChecked);

        control.ApplyControlsLayout(SeVideoControlsItem.MakeDefaults());
        Assert.DoesNotContain(previous, GetControlsGrid(control).Children);
    }

    [AvaloniaFact]
    public void PlaybackSpeedButton_ShownOnlyWhenEnabledAndInLayout_ShowsSpeed()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        var items = SeVideoControlsItem.MakeDefaults();
        items.Single(p => p.Type == SeVideoControlsItemType.PlaybackSpeed).IsVisible = true;

        control.ApplyControlsLayout(items);
        var speed = GetButton(control, Se.Language.General.PlaybackSpeed);
        Assert.Equal(5, Grid.GetColumn(speed)); // after the volume
        Assert.False(speed.IsVisible); // dialogs without a speed owner

        control.PlaybackSpeedIsVisible = true;
        Assert.True(speed.IsVisible);
        Assert.Equal("1.0x", speed.Content);
        control.PlaybackSpeedText = "1.4x";
        Assert.Equal("1.4x", speed.Content);

        control.ApplyControlsLayout(SeVideoControlsItem.MakeDefaults());
        Assert.DoesNotContain(speed, GetControlsGrid(control).Children);
    }

    [AvaloniaFact]
    public void FullScreen_ControlsScaledUpOverlaidAndFadeWithoutCollapsing()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer()) { PlayerContent = new Border() };
        var bar = (Border)GetControlsGrid(control).Parent!.Parent!;
        var scale = (LayoutTransformControl)bar.Child!;
        Assert.Equal(1, Grid.GetRow(bar));
        Assert.Null(scale.LayoutTransform);

        control.IsFullScreen = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, Grid.GetRow(bar)); // over the video
        Assert.NotNull(bar.Background);
        var transform = Assert.IsType<ScaleTransform>(scale.LayoutTransform);
        Assert.Equal(VideoPlayerControl.FullScreenControlsScale, transform.ScaleX);

        control.IsFullScreen = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, Grid.GetRow(bar));
        Assert.Null(bar.Background);
        Assert.Null(scale.LayoutTransform);
        Assert.True(bar.IsVisible);
        Assert.Equal(1, bar.Opacity);
        Assert.True(bar.IsHitTestVisible);
    }

    [Fact]
    public void Dialog_OkReturnsOrderAndVisibility()
    {
        var vm = new VideoControlsItemsViewModel();
        vm.Initialize(SeVideoControlsItem.MakeDefaults());

        vm.SelectedItem = vm.Items.Single(p => p.Type == SeVideoControlsItemType.VideoFileName);
        vm.MoveUpCommand.Execute(null);
        vm.Items.Single(p => p.Type == SeVideoControlsItemType.Stop).IsVisible = false;
        vm.OkCommand.Execute(null);

        Assert.False(vm.ResultItems.Single(p => p.Type == SeVideoControlsItemType.Stop).IsVisible);
        var fileName = vm.ResultItems.Single(p => p.Type == SeVideoControlsItemType.VideoFileName);
        var positionText = vm.ResultItems.Single(p => p.Type == SeVideoControlsItemType.PositionText);
        Assert.True(fileName.SortOrder < positionText.SortOrder);
    }

    [Fact]
    public void Migrate_OldShowStopAndFullscreenSettings_BecomeItemVisibility()
    {
        var video = new SeVideo { ControlsItems = null!, ShowStopButton = false, ShowFullscreenButton = true };

        Se.MigrateVideoControlsItems(video);

        Assert.False(video.ControlsItems.Single(p => p.Type == SeVideoControlsItemType.Stop).IsVisible);
        Assert.True(video.ControlsItems.Single(p => p.Type == SeVideoControlsItemType.FullScreen).IsVisible);
        Assert.Null(video.ShowStopButton); // not written back
        Assert.Null(video.ShowFullscreenButton);
    }

    [AvaloniaFact]
    public void Reordered_VolumeFirst_KeepsSpacingToTheNextItem()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        control.ApplyControlsLayout(Order(
            SeVideoControlsItemType.Volume,
            SeVideoControlsItemType.Play,
            SeVideoControlsItemType.Stop));

        var play = GetButton(control, Se.Language.General.Play);
        Assert.Equal(10, play.Margin.Left);
        Assert.Equal(3, GetButton(control, Se.Language.General.Stop).Margin.Left);
    }

    [AvaloniaFact]
    public void HiddenStopItem_IsNotShown()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        var items = SeVideoControlsItem.MakeDefaults();
        items.Single(p => p.Type == SeVideoControlsItemType.Stop).IsVisible = false;

        control.ApplyControlsLayout(items);

        Assert.DoesNotContain(GetControlsGrid(control).Children, p => p is Button b && AutomationProperties.GetName(b) == Se.Language.General.Stop);
    }

    [AvaloniaFact]
    public void Narrow_PositionSliderAndTimeCodeMoveAboveTheControls_AndBack()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        control.ApplyControlsLayout(SeVideoControlsItem.MakeDefaults());
        control.SetPreviewCaptions(" 00:01:23:12 / 01:39:43:04 (SMPTE)", "movie.mkv", "libmpv");
        var slider = GetPositionSlider(control);
        var grid = GetControlsGrid(control);
        var timeCode = grid.Children.OfType<TextBlock>().Single(p => p.Text == control.ProgressText);
        var window = new Window { Width = 900, Height = 400, Content = control };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var fullWidth = timeCode.Bounds.Width;
            Assert.True(fullWidth > 0);
            var fixedWidth = window.Width - grid.ColumnDefinitions[Grid.GetColumn(slider)].ActualWidth;

            // Just too narrow for the full time code in the inline column.
            Resize(fixedWidth + fullWidth - 10);
            Assert.Equal(0, Grid.GetRow(slider));
            Assert.Equal(0, Grid.GetRow(timeCode));
            Assert.True(slider.Bounds.Right <= timeCode.Bounds.Left);

            // The time code alone now takes almost the entire width.
            Resize(fullWidth + 30);
            Assert.Equal(0, Grid.GetRow(slider));
            Assert.Equal(1, Grid.GetRow(timeCode));
            Assert.Equal(grid.Bounds.Width, slider.Bounds.Width);
            Assert.Equal(2, Grid.GetRow(GetButton(control, Se.Language.General.Play)));

            // Even the time code alone cannot fit on a single line.
            Resize(fullWidth, expectWrap: true);
            Assert.True(timeCode.TextLayout.TextLines.Count > 1);
            Assert.True(timeCode.Bounds.Bottom <= GetButton(control, Se.Language.General.Play).Bounds.Top);

            Resize(900);
            Assert.Equal(2, Grid.GetRow(slider));
            Assert.Equal(2, Grid.GetRow(timeCode));

            void Resize(double width, bool expectWrap = false)
            {
                window.Width = width;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                Assert.True(slider.Bounds.Width >= 80);
                if (!expectWrap)
                {
                    Assert.Equal(fullWidth, timeCode.Bounds.Width);
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SliderLast_FileNameDoesNotOverlapTheTimeCode()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer());
        var items = SeVideoControlsItem.MakeDefaults();
        items.Single(p => p.Type == SeVideoControlsItemType.PositionSlider).SortOrder = 100;
        control.ApplyControlsLayout(items);
        control.SetPreviewCaptions(" 00:01:23:12 / 01:39:43:04 (SMPTE)", "movie.mkv", "libmpv");
        var grid = GetControlsGrid(control);
        var timeCode = grid.Children.OfType<TextBlock>().Single(p => p.Text == control.ProgressText);
        var fileName = grid.Children.OfType<TextBlock>().Single(p => p.Text == "movie.mkv");
        var window = new Window { Width = 900, Height = 400, Content = control };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.Width -= grid.ColumnDefinitions.Last().ActualWidth - timeCode.Bounds.Width - 10;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Grid.GetRow(fileName), Grid.GetRow(timeCode));
            Assert.True(fileName.Bounds.Width == 0 || fileName.Bounds.Left >= timeCode.Bounds.Right);
        }
        finally
        {
            window.Close();
        }
    }
}
