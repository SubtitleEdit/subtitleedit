using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Assa;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;

namespace UITests.Features.Main;

/// <summary>
/// Track-aware authoring and track creation on <see cref="TimelineTracks"/>:
/// creating simultaneous overlapping ASSA subtitles (e.g. a top-of-screen note style alongside
/// bottom-centered dialogue) directly on grouped track rows, without changing libse or the
/// paragraph model.
/// </summary>
public class TimelineTrackAuthoringTests : IDisposable
{
    private readonly bool _showTimelineTracks = Se.Settings.Waveform.ShowTimelineTracks;
    private readonly string _grouping = Se.Settings.Waveform.TimelineTrackGrouping;
    private readonly bool _allowOverlap = Se.Settings.Waveform.AllowOverlap;
    private readonly bool _snapToFrames = Se.Settings.Waveform.SnapToFrames;
    private readonly bool _promptBeforeDelete = Se.Settings.General.PromptBeforeDelete;
    private readonly bool _showThumbnails = Se.Settings.Waveform.TimelineShowThumbnails;

    public void Dispose()
    {
        Se.Settings.Waveform.ShowTimelineTracks = _showTimelineTracks;
        Se.Settings.Waveform.TimelineTrackGrouping = _grouping;
        Se.Settings.Waveform.AllowOverlap = _allowOverlap;
        Se.Settings.Waveform.SnapToFrames = _snapToFrames;
        Se.Settings.General.PromptBeforeDelete = _promptBeforeDelete;
        Se.Settings.Waveform.TimelineShowThumbnails = _showThumbnails;
    }

    [AvaloniaFact]
    public void RestoreStartupFocus_LeavesFocusedUndockedWaveformActive()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            ShowTimeline(window, vm, TimelineTrackGrouping.Layer);
            vm.VideoUndockWaveformOnlyCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var waveform = vm.AudioVisualizer!;
            var tool = Assert.IsAssignableFrom<Window>(TopLevel.GetTopLevel(waveform));
            Assert.NotSame(window, tool);
            TestWindows.SimulateOsForegroundMove(window, tool);
            Assert.True(waveform.Focus());
            Dispatcher.UIThread.RunJobs();
            Assert.True(tool.IsActive);
            Assert.False(window.IsActive);

            vm.RestoreStartupFocus();
            Dispatcher.UIThread.RunJobs();

            Assert.False(window.IsActive);
            Assert.True(waveform.IsFocused);
        }
        finally
        {
            vm.VideoDockWaveformCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void SplitAtPosition_UsesClickedLaneAndTimeEvenIfPlayerIsBehind()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        Se.Settings.Waveform.SnapToFrames = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            foreach (var actor in new[] { "Alice", "Bob" })
            {
                vm.Subtitles.Add(new SubtitleLineViewModel
                {
                    Number = vm.Subtitles.Count + 1, Actor = actor, Text = "First part and second part",
                    StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(5),
                });
            }

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            RightClick(window, tracks, new Point(300, RowCenterY(tracks, 1)));
            Assert.True(vm.MenuItemAudioVisualizerSplitAtPosition.IsVisible);
            vm.GetVideoPlayerControl()!.Position = 0;
            vm.SplitAtPositionInWaveformCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var untouched = Assert.Single(vm.Subtitles, p => p.Actor == "Alice");
            Assert.Equal("First part and second part", untouched.Text);
            var halves = vm.Subtitles.Where(p => p.Actor == "Bob").ToList();
            Assert.Equal(2, halves.Count);
            Assert.True(halves[0].EndTime.TotalSeconds <= 3);
            Assert.True(halves[1].StartTime.TotalSeconds >= 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void MovingLastUnnamedActor_AllowsDraggingBackToUnnamedLane()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var line = new SubtitleLineViewModel
            {
                Number = 1, Text = "No actor", StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(4),
            };
            vm.Subtitles.Add(line);
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Number = 2, Actor = "Alice", Text = "Dialogue",
                StartTime = TimeSpan.FromSeconds(5), EndTime = TimeSpan.FromSeconds(6),
            });
            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            var first = new Point(200, RowCenterY(tracks, 0));
            var second = new Point(200, RowCenterY(tracks, 1));
            Drag(window, tracks, first, second);
            Assert.Equal("Alice", line.Actor);
            tracks.UpdateTracks();
            Assert.Equal(2, tracks.TrackCount);
            Drag(window, tracks, second, first);
            Assert.Equal(string.Empty, line.Actor);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void Overflow_SelectionStaysInOverflowAndMostRecentPinIsVisible()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            for (var i = 1; i <= 7; i++)
            {
                vm.Subtitles.Add(new SubtitleLineViewModel
                {
                    Number = i, Actor = $"Actor{i}", Text = $"Line {i}",
                    StartTime = TimeSpan.FromSeconds(i), EndTime = TimeSpan.FromSeconds(i + 0.6),
                });
            }

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            var y = RowCenterY(tracks, tracks.TrackCount - 1);
            Drag(window, tracks, new Point(210, y), new Point(310, y));
            Assert.Equal("Actor6", vm.AudioVisualizer!.NewSelectionParagraph!.Actor);

            for (var i = 1; i <= 6; i++)
            {
                vm.PinTimelineTrackKey(TimelineTrackGrouping.Actor, $"Actor{i}");
            }
            vm.PinTimelineTrackKey(TimelineTrackGrouping.Actor, "Zoe");
            tracks.RefreshAndActivate("Zoe");
            Assert.Equal("Zoe", tracks.ActiveKey);
            Assert.Equal(TimelineTracks.MaxGroupTracks, tracks.TrackCount);

            // Dragging a cue out of overflow should keep the destination visible.
            vm.AudioVisualizer.NewSelectionParagraph = null;
            Assert.Equal("Actor3", tracks.GetTrackLabel(0));
            Drag(window, tracks, new Point(130, y), new Point(130, RowCenterY(tracks, 0)));
            tracks.UpdateTracks();
            Assert.Equal("Actor3", vm.Subtitles[0].Actor);
            Assert.Equal("Actor3", tracks.ActiveKey);

            // Selecting a previously pinned actor should bring it back from overflow.
            vm.PinTimelineTrackKey(TimelineTrackGrouping.Actor, "Actor1");
            tracks.RefreshAndActivate("Actor1");
            Assert.Equal("Actor1", tracks.ActiveKey);
            Assert.Single(vm.GetPinnedTimelineTrackKeys(TimelineTrackGrouping.Actor), key => key == "Actor1");
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void VerticalDrag_PreviewsTimeSpanAndTargetUntilEscape()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var cue = new SubtitleLineViewModel
            {
                Actor = "Alex", Text = "We can still catch the last train.", Number = 1,
                StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(5),
            };
            vm.Subtitles.Add(cue);
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Actor = "Sam", Text = "Is this the right platform?", Number = 2,
                StartTime = TimeSpan.FromSeconds(6), EndTime = TimeSpan.FromSeconds(9),
            });
            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            var origin = tracks.TranslatePoint(default, window)!.Value;
            var start = tracks.TranslatePoint(new Point(250, RowCenterY(tracks, 0)), window)!.Value;
            var end = tracks.TranslatePoint(new Point(260, RowCenterY(tracks, 1)), window)!.Value;
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            using var before = CapturePng(window);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            using var during = CapturePng(window);
            Assert.Equal("Alex", cue.Actor);

            SKColor Pixel(SKBitmap image, double x, double y) =>
                image.GetPixel((int)Math.Round(origin.X + x), (int)Math.Round(y));
            // The original block is hollow, the target row is tinted beyond the cue
            // and the floating cue stays within its original 1-5 second range.
            Assert.NotEqual(Pixel(before, 430, start.Y), Pixel(during, 430, start.Y));
            Assert.NotEqual(Pixel(before, 550, end.Y), Pixel(during, 550, end.Y));
            Assert.NotEqual(Pixel(during, 430, end.Y), Pixel(during, 550, end.Y));
            Assert.Equal(Pixel(during, 510, end.Y), Pixel(during, 550, end.Y));

            var shotDir = Environment.GetEnvironmentVariable("SHOT_DIR");
            if (!string.IsNullOrEmpty(shotDir))
            {
                Directory.CreateDirectory(shotDir);
                window.CaptureRenderedFrame()!.Save(Path.Combine(shotDir, "lane-drag.png"), PngBitmapEncoderOptions.Default);
            }

            // Startup can finish while the pointer is still captured by the timeline.
            vm.RestoreStartupFocus();
            Dispatcher.UIThread.RunJobs();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            using var canceled = CapturePng(window);
            Assert.Equal(Pixel(before, 550, end.Y), Pixel(canceled, 550, end.Y));
            window.MouseUp(end, MouseButton.Left);
            Assert.Equal("Alex", cue.Actor);
            Assert.Equal(TimeSpan.FromSeconds(1), cue.StartTime);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(TimelineTrackGrouping.Style)]
    [InlineData(TimelineTrackGrouping.Actor)]
    [InlineData(TimelineTrackGrouping.Layer)]
    public void VerticalDrag_ChangesOnlyGroupedValueAndKeepsSourceLane(TimelineTrackGrouping grouping)
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var cue = new SubtitleLineViewModel
            {
                Actor = "Alice", Text = "Speech", Style = "Default", Number = 1, Layer = 1,
                StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(5),
            };
            vm.Subtitles.Add(cue);
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Actor = "Bob", Text = "Aside", Style = "Top", Number = 2, Layer = 3,
                StartTime = TimeSpan.FromSeconds(6), EndTime = TimeSpan.FromSeconds(7),
            });
            var tracks = ShowTimeline(window, vm, grouping);
            var first = new Point(250, RowCenterY(tracks, 0));
            var second = new Point(260, RowCenterY(tracks, 1));
            Drag(window, tracks, first, second);
            Assert.Equal(grouping == TimelineTrackGrouping.Actor ? "Bob" : "Alice", cue.Actor);
            Assert.Equal(grouping == TimelineTrackGrouping.Style ? "Top" : "Default", cue.Style);
            Assert.Equal(grouping == TimelineTrackGrouping.Layer ? 3 : 1, cue.Layer);
            Assert.Equal("Speech", cue.Text);
            Assert.Equal(TimeSpan.FromSeconds(1), cue.StartTime);
            Assert.Equal(TimeSpan.FromSeconds(5), cue.EndTime);
            tracks.UpdateTracks();
            Assert.Equal(2, tracks.TrackCount);
            Assert.Equal(1, tracks.GetGroupTrackIndex(cue));
            Assert.False(vm.AudioVisualizer!.IsEditingWithPointer);

            Drag(window, tracks, second, first);
            Assert.Equal(("Alice", "Default", 1), (cue.Actor, cue.Style, cue.Layer));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(250, 350, 2, 6)]
    [InlineData(100, 150, 1.5, 5)]
    public void HorizontalMoveOrEdgeResize_CrossingLaneDoesNotReassign(double from, double to, double start, double end)
    {
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var cue = new SubtitleLineViewModel
            {
                Actor = "Alice", Text = "Speech", Number = 1,
                StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(5),
            };
            vm.Subtitles.Add(cue);
            vm.Subtitles.Add(new SubtitleLineViewModel { Actor = "Bob", Text = "Aside", Number = 2,
                StartTime = TimeSpan.FromSeconds(7), EndTime = TimeSpan.FromSeconds(8) });
            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            Drag(window, tracks, new Point(from, RowCenterY(tracks, 0)), new Point(to, RowCenterY(tracks, 1)));
            Assert.Equal("Alice", cue.Actor);
            Assert.Equal(start, cue.StartTime.TotalSeconds, 1);
            Assert.Equal(end, cue.EndTime.TotalSeconds, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void LaneDragOutsideTimeline_DoesNotChangeCue()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            var cue = new SubtitleLineViewModel
            {
                Actor = "Alice", Text = "Speech", Number = 1,
                StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(5),
            };
            vm.Subtitles.Add(cue);
            vm.Subtitles.Add(new SubtitleLineViewModel { Actor = "Bob", Text = "Aside", Number = 2 });
            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            Drag(window, tracks, new Point(250, RowCenterY(tracks, 0)), new Point(254, tracks.Bounds.Height + 15));
            Assert.Equal("Alice", cue.Actor);
            Assert.Equal(TimeSpan.FromSeconds(1), cue.StartTime);
            Assert.False(vm.AudioVisualizer!.IsEditingWithPointer);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void IdleTimeline_DoesNotRescanLargeDocument_AndRefreshesWhenMetadataChanges()
    {
        var rows = Enumerable.Range(0, 10000).Select(i => new SubtitleLineViewModel { Actor = "Alice" }).ToList();
        var version = 0;
        var reads = 0;
        using var tracks = new TimelineTracks
        {
            GetAllParagraphs = () => { reads++; return rows; },
            GetTrackRevision = () => version,
            Grouping = TimelineTrackGrouping.Actor,
        };
        Assert.Equal(1, reads);
        for (var i = 0; i < 100; i++)
        {
            tracks.UpdateTracks();
        }
        Assert.Equal(1, reads);
        rows[^1].Actor = "Bob";
        version++;
        tracks.UpdateTracks();
        Assert.Equal(2, reads);
        Assert.Equal(2, tracks.TrackCount);
    }

    [AvaloniaFact]
    public void Waveform_AfterClickOnActor_InheritsThatActorsMetadataAcrossOverlappingDialogue()
    {
        Se.Settings.Waveform.AllowOverlap = false;
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Actor = "Alice", Text = "Speech", Style = "Default", Number = 1,
                StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(5),
            });
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Actor = "Bob", Text = "Aside", Style = "Top", Layer = 3, Number = 2,
                StartTime = TimeSpan.FromSeconds(6), EndTime = TimeSpan.FromSeconds(7),
            });
            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            var waveform = vm.AudioVisualizer!;
            var point = tracks.TranslatePoint(new Point(150, RowCenterY(tracks, 1)), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Bob", tracks.ActiveKey);
            window.MouseMove(tracks.TranslatePoint(new Point(230, RowCenterY(tracks, 0)), window)!.Value);
            Dispatcher.UIThread.RunJobs();
            var keyboardTarget = new SubtitleLineViewModel();
            waveform.PrepareNewParagraph!(keyboardTarget);
            Assert.Equal("Bob", keyboardTarget.Actor);
            Assert.False(waveform.HitTestFilter!(vm.Subtitles[0]));
            Drag(window, waveform, new Point(200, 15), new Point(400, 15));
            var selection = Assert.IsType<SubtitleLineViewModel>(waveform.NewSelectionParagraph);
            Assert.Equal(("Bob", "Top", 3), (selection.Actor, selection.Style, selection.Layer));
            Assert.Equal(2, selection.StartTime.TotalSeconds, 1);
            Assert.Equal(4, selection.EndTime.TotalSeconds, 1);
            waveform.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            var inserted = Assert.Single(vm.Subtitles, p => p.StartTime == selection.StartTime);
            Assert.Equal(selection.EndTime, inserted.EndTime);
            Assert.Equal(("Bob", "Top", 3), (inserted.Actor, inserted.Style, inserted.Layer));
            tracks.Grouping = TimelineTrackGrouping.Layer;
            Assert.Null(tracks.ActiveKey);
            Assert.Null(waveform.HitTestFilter);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void Waveform_WithoutActiveLane_UsesClosestVisibleCue()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Actor = "Alice", Text = "Speech", Style = "Default", Number = 1,
                StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(2),
            });
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Actor = "Bob", Text = "Aside", Style = "Top", Layer = 3, Number = 2,
                StartTime = TimeSpan.FromSeconds(6), EndTime = TimeSpan.FromSeconds(7),
            });
            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Style);
            Assert.Null(tracks.ActiveKey);
            Drag(window, vm.AudioVisualizer!, new Point(480, 15), new Point(550, 15));
            var selection = Assert.IsType<SubtitleLineViewModel>(vm.AudioVisualizer!.NewSelectionParagraph);
            Assert.Equal(("Bob", "Top", 3), (selection.Actor, selection.Style, selection.Layer));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void EmptyWaveformWindow_UsesClosestCueBeyondDisplayBuffer()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Actor = "Alice", Text = "Speech", Style = "Default", Number = 1,
                StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(2),
            });
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Actor = "Bob", Text = "Aside", Style = "Top", Layer = 3, Number = 2,
                StartTime = TimeSpan.FromSeconds(100), EndTime = TimeSpan.FromSeconds(101),
            });
            ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            var waveform = vm.AudioVisualizer!;
            waveform.SetPosition(60, vm.Subtitles, 60, -1, new List<SubtitleLineViewModel>());
            Dispatcher.UIThread.RunJobs();
            var line = new SubtitleLineViewModel { StartTime = TimeSpan.FromSeconds(62) };
            waveform.PrepareNewParagraph!(line);
            Assert.Equal(("Bob", "Top", 3), (line.Actor, line.Style, line.Layer));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(Key.Enter, false)]
    [InlineData(Key.Escape, false)]
    [InlineData(Key.Tab, false)]
    [InlineData(Key.Enter, true)]
    public void DoubleClick_EditOnlyTheClickedSubtitle(Key key, bool lockTimeCodes)
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        var (window, vm) = CreateMainViewModel();
        try
        {
            foreach (var actor in new[] { "Alice", "Bob" })
            {
                vm.Subtitles.Add(new SubtitleLineViewModel
                {
                    Number = vm.Subtitles.Count + 1, Actor = actor, Text = actor,
                    StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(5),
                });
            }

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            vm.AudioVisualizer!.IsReadOnly = lockTimeCodes;
            var point = tracks.TranslatePoint(new Point(250, RowCenterY(tracks, 1)), window)!.Value;
            window.MouseMove(point);
            for (var i = 0; i < 2; i++)
            {
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }
            Dispatcher.UIThread.RunJobs();
            var editor = Assert.IsType<TimelineTextBox>(window.FocusManager!.GetFocusedElement());
            Assert.Equal("Bob", editor.Text);
            Assert.True(vm.IsEditingTimelineText);
            editor.Text = "Live";
            Assert.Equal("Live", vm.Subtitles[1].Text);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Live", vm.EditTextBox.Text);
            editor.Text = "Updated\ntext";
            Assert.Equal("Updated\ntext", vm.Subtitles[1].Text);
            if (key == Key.Tab)
            {
                vm.AudioVisualizer!.Focus();
            }
            else
            {
                window.KeyPress(key, RawInputModifiers.None, key == Key.Enter ? PhysicalKey.Enter : PhysicalKey.Escape, null);
            }
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.GetLogicalDescendants().OfType<TimelineTextBox>());
            Assert.Equal("Alice", vm.Subtitles[0].Text);
            Assert.False(vm.IsEditingTimelineText);
            Assert.Equal(key == Key.Escape ? "Bob" : "Updated\ntext", vm.Subtitles[1].Text);
            Assert.Equal(TimeSpan.FromSeconds(1), vm.Subtitles[1].StartTime);
            Assert.Equal(TimeSpan.FromSeconds(5), vm.Subtitles[1].EndTime);
            Assert.Equal(vm.Subtitles[1].Text, vm.EditTextBox.Text);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void AssaStyleTrack_DragNewSelectionOverOtherTrack_IsNotClampedAndInsertsWithTargetStyle()
    {
        Se.Settings.Waveform.AllowOverlap = false;
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.TimelineShowThumbnails = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            SetAssaWithStyles(vm,
                new SsaStyle { Name = "Default", Alignment = "2" },
                new SsaStyle { Name = "Top", Alignment = "8" });

            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Number = 1,
                Text = "Bottom dialogue",
                Style = "Default",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(5),
            });

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Style);

            // Both defined styles fit within MaxGroupTracks, so the empty Top style is immediately available.
            Assert.Equal(2, tracks.TrackCount);
            Assert.Equal("Default", tracks.GetTrackLabel(0));
            Assert.Equal("Top", tracks.GetTrackLabel(1));

            // Drag a new selection on the empty Top row directly over the Default cue (1s..5s).
            var topY = RowCenterY(tracks, 1);
            Drag(window, tracks, new Point(200, topY), new Point(400, topY));

            var selection = Assert.IsType<SubtitleLineViewModel>(vm.AudioVisualizer!.NewSelectionParagraph);
            Assert.Equal("Top", selection.Style);
            Assert.Equal(2.0, selection.StartTime.TotalSeconds, 1);
            Assert.Equal(4.0, selection.EndTime.TotalSeconds, 1);

            // Press Enter to insert the selection: it must keep Style="Top" instead of copying neighbor "Default".
            vm.AudioVisualizer.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter,
            });
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(2, vm.Subtitles.Count);
            var inserted = Assert.Single(vm.Subtitles, p => p.Style == "Top");
            Assert.Equal(2.0, inserted.StartTime.TotalSeconds, 1);
            Assert.Equal(4.0, inserted.EndTime.TotalSeconds, 1);

            // Sync waveform with updated subtitles, then drag another selection on Top starting before the Top cue:
            // same-track overlap clamping must still stop at the Top cue at 2s.
            SyncVisualizer(vm);
            Drag(window, tracks, new Point(50, topY), new Point(300, topY));
            var clamped = Assert.IsType<SubtitleLineViewModel>(vm.AudioVisualizer.NewSelectionParagraph);
            Assert.Equal("Top", clamped.Style);
            Assert.True(clamped.EndTime.TotalSeconds <= 2.0,
                $"Expected same-track drag to stop before Top cue at 2.0s, got {clamped.EndTime.TotalSeconds:0.000}s.");
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void NewSelectionOnTrack_IsRenderedInTargetRow_AndDoesNotHijackOtherRowsHitTest()
    {
        Se.Settings.Waveform.AllowOverlap = false;
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.TimelineShowThumbnails = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            SetAssaWithStyles(vm,
                new SsaStyle { Name = "Default", Alignment = "2" },
                new SsaStyle { Name = "Top", Alignment = "8" });

            var bottomDialogue = new SubtitleLineViewModel
            {
                Number = 1,
                Text = "Bottom dialogue speaking here",
                Style = "Default",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(5.5),
            };
            var topNote = new SubtitleLineViewModel
            {
                Number = 2,
                Text = "On-screen note at top",
                Style = "Top",
                StartTime = TimeSpan.FromSeconds(6.6),
                EndTime = TimeSpan.FromSeconds(9.0),
            };
            var secondBottom = new SubtitleLineViewModel
            {
                Number = 3,
                Text = "Next bottom dialogue line",
                Style = "Default",
                StartTime = TimeSpan.FromSeconds(6.3),
                EndTime = TimeSpan.FromSeconds(9.8),
            };
            vm.Subtitles.Add(bottomDialogue);
            vm.Subtitles.Add(secondBottom);
            vm.Subtitles.Add(topNote);
            vm.ShowColumnStyle = true;
            vm.SelectAndScrollToSubtitle(topNote);

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Style);
            var topY = RowCenterY(tracks, 1);
            var defaultY = RowCenterY(tracks, 0);

            using var before = CapturePng(window);
            Drag(window, tracks, new Point(200, topY), new Point(420, topY));
            Assert.NotNull(vm.AudioVisualizer!.NewSelectionParagraph);
            Assert.Equal("Top", vm.AudioVisualizer.NewSelectionParagraph!.Style);

            // Optional screenshot export when SHOT_DIR is set (see BookmarksListFilterTests).
            var shotDir = Environment.GetEnvironmentVariable("SHOT_DIR");
            if (!string.IsNullOrEmpty(shotDir))
            {
                Directory.CreateDirectory(shotDir);
                for (var i = 0; i < 4; i++)
                {
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                }

                window.CaptureRenderedFrame()!.Save(
                    Path.Combine(shotDir, "timeline-track-authoring.png"),
                    PngBitmapEncoderOptions.Default);
            }

            using var after = CapturePng(window);

            // Pixels inside the Top row over x=220..400 must change when the selection is drawn there.
            var tracksOrigin = tracks.TranslatePoint(new Point(0, 0), window)!.Value;
            var sampleY = (int)Math.Round(tracksOrigin.Y + topY);
            var changedPixels = 0;
            for (var x = (int)Math.Round(tracksOrigin.X + 220); x <= (int)Math.Round(tracksOrigin.X + 400); x++)
            {
                if (before.GetPixel(x, sampleY) != after.GetPixel(x, sampleY))
                {
                    changedPixels++;
                }
            }

            Assert.True(changedPixels > 50, $"Expected NewSelectionParagraph to render inside the Top row, only {changedPixels} pixels changed.");

            // Moving/clicking on the Default row at x=300 must hit Default's cue, not Top's NewSelectionParagraph.
            var defaultPoint = tracks.TranslatePoint(new Point(300, defaultY), window)!.Value;
            window.MouseMove(defaultPoint);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(vm.Subtitles[0], tracks.HitTestParagraph(new Point(300, defaultY)));

            // Clicking Default row clears/ignores Top's selection and drags Default's cue as expected.
            Drag(window, tracks, new Point(300, defaultY), new Point(350, defaultY));
            Assert.Equal(1.5, vm.Subtitles[0].StartTime.TotalSeconds, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void RightClickEmptyTrackOverSelectedCue_ShowsInsertAtPositionAndInsertsWithoutCrossTrackTrim()
    {
        Se.Settings.Waveform.AllowOverlap = false;
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.TimelineShowThumbnails = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            SetAssaWithStyles(vm,
                new SsaStyle { Name = "Default", Alignment = "2" },
                new SsaStyle { Name = "Top", Alignment = "8" });

            var firstDefault = new SubtitleLineViewModel
            {
                Number = 1,
                Text = "First bottom line",
                Style = "Default",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(2.5),
            };
            var secondDefault = new SubtitleLineViewModel
            {
                Number = 2,
                Text = "Second bottom line",
                Style = "Default",
                StartTime = TimeSpan.FromSeconds(2.6),
                EndTime = TimeSpan.FromSeconds(5),
            };
            vm.Subtitles.Add(firstDefault);
            vm.Subtitles.Add(secondDefault);
            vm.SelectAndScrollToSubtitle(firstDefault);

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Style);
            var topY = RowCenterY(tracks, 1);

            // Right-click empty space on Top at 1.5s while firstDefault (selected) covers 1s..2.5s on Default.
            RightClick(window, tracks, new Point(150, topY));

            Assert.True(vm.MenuItemAudioVisualizerInsertAtPosition.IsVisible);
            Assert.False(vm.MenuItemAudioVisualizerDeleteAtPosition.IsVisible);

            // Insert at video position: must land on Top and keep full default duration (not trimmed to secondDefault at 2.6s).
            vm.GetVideoPlayerControl()!.Position = 0; // the async seek has not landed yet
            vm.WaveformInsertAtPositionAndFocusTextBoxCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var inserted = Assert.Single(vm.Subtitles, p => p.Style == "Top");
            Assert.Equal(1.5, inserted.StartTime.TotalSeconds, 1);
            Assert.Equal(1.5 + Se.Settings.General.NewEmptyDefaultMs / 1000.0, inserted.EndTime.TotalSeconds, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void RightClickDeleteAtPosition_OnTrackRow_DeletesOnlyThatTracksCue()
    {
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.TimelineShowThumbnails = false;
        Se.Settings.General.PromptBeforeDelete = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            SetAssaWithStyles(vm,
                new SsaStyle { Name = "Default", Alignment = "2" },
                new SsaStyle { Name = "Top", Alignment = "8" });

            var bottom = new SubtitleLineViewModel
            {
                Number = 1,
                Text = "Bottom",
                Style = "Default",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(4),
            };
            var top = new SubtitleLineViewModel
            {
                Number = 2,
                Text = "Top note",
                Style = "Top",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(4),
            };
            vm.Subtitles.Add(bottom);
            vm.Subtitles.Add(top);

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Style);
            var topY = RowCenterY(tracks, 1);

            RightClick(window, tracks, new Point(250, topY));
            Assert.True(vm.MenuItemAudioVisualizerDeleteAtPosition.IsVisible);

            vm.WaveformDeleteAtPositionCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var survivor = Assert.Single(vm.Subtitles);
            Assert.Same(bottom, survivor);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task AddLayer_AtMaximumLayerNumber_ChoosesFreeLayer()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.Subtitles.Add(new SubtitleLineViewModel { Number = 1, Layer = 1, Text = "First" });
            vm.Subtitles.Add(new SubtitleLineViewModel { Number = 2, Layer = int.MaxValue, Text = "Last" });
            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Layer);
            await vm.AddTimelineTrackAsync(tracks, _ => { });
            Assert.Equal("2", tracks.ActiveKey);
            Assert.Equal(3, tracks.TrackCount);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task AddTrack_LayerMode_AddsNextLayerAndAllowsAuthoringOnIt()
    {
        Se.Settings.Waveform.AllowOverlap = false;
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.TimelineShowThumbnails = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is AdvancedSubStationAlpha);
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Number = 1,
                Text = "Base layer",
                Layer = 0,
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(4),
            });

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Layer);
            var contentGrid = Assert.IsType<Grid>(vm.ContentGrid.Children[0]);
            var heightBefore = contentGrid.RowDefinitions[2].Height.Value;
            Assert.Equal(1, tracks.TrackCount);

            await vm.AddTimelineTrackAsync(tracks, _ => { });
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(2, tracks.TrackCount);
            Assert.Equal(Se.Language.General.Layer + " 0", tracks.GetTrackLabel(0));
            Assert.Equal(Se.Language.General.Layer + " 1", tracks.GetTrackLabel(1));
            Assert.True(contentGrid.RowDefinitions[2].Height.Value > heightBefore);

            // Drag directly on Layer 1 over the Layer 0 cue and insert with Enter.
            var layer1Y = RowCenterY(tracks, 1);
            Drag(window, tracks, new Point(150, layer1Y), new Point(350, layer1Y));
            // Startup focus restoration must not clear the waveform selection before Enter.
            vm.RestoreStartupFocus();
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.AudioVisualizer!.IsFocused);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();

            var layer1Line = Assert.Single(vm.Subtitles, p => p.Layer == 1);
            Assert.Equal(1.5, layer1Line.StartTime.TotalSeconds, 1);
            Assert.Equal(3.5, layer1Line.EndTime.TotalSeconds, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task AddTrack_AssaStyleDialog_FromNoneGrouping_SwitchesToStyleAndPinsNewTopStyle()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            SetAssaWithStyles(vm, new SsaStyle { Name = "Default", Alignment = "2" });
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Number = 1,
                Text = "Dialogue",
                Style = "Default",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(4),
            });

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.None);
            Assert.Equal(1, tracks.TrackCount);

            var groupingButton = Assert.Single(window.GetLogicalDescendants().OfType<Button>(),
                b => Avalonia.Automation.AutomationProperties.GetName(b) == Se.Language.Waveform.TimelineGroupTracksBy);
            var addTrackItem = Assert.Single(Assert.IsType<MenuFlyout>(groupingButton.Flyout).Items.OfType<MenuItem>(),
                m => Equals(m.Header, Se.Language.Waveform.TimelineAddTrack));

            addTrackItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            var stylesWindow = Assert.Single(window.OwnedWindows.OfType<AssaStylesWindow>());
            var stylesVm = Assert.IsType<AssaStylesViewModel>(stylesWindow.DataContext);
            stylesVm.FileNewCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var newStyle = stylesVm.FileStyles.Last();
            newStyle.Name = "TopNote";
            newStyle.AlignmentAn8 = true;
            await stylesVm.OkCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(TimelineTrackGrouping.Style, tracks.Grouping);
            Assert.Equal("Style", Se.Settings.Waveform.TimelineTrackGrouping);
            Assert.Equal(2, tracks.TrackCount);
            Assert.Equal("Default", tracks.GetTrackLabel(0));
            Assert.Equal("TopNote", tracks.GetTrackLabel(1));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void AddTrack_ActorMode_PromptsAndPinsNewActorRow()
    {
        Se.Settings.Waveform.AllowOverlap = false;
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.TimelineShowThumbnails = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Number = 1,
                Text = "Anna line",
                Actor = "Anna",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(4),
            });

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Actor);
            Assert.Equal(1, tracks.TrackCount);

            var task = vm.AddTimelineTrackAsync(tracks, _ => { });
            Dispatcher.UIThread.RunJobs();

            var prompt = Assert.Single(window.OwnedWindows.OfType<PromptTextBoxWindow>());
            var promptVm = Assert.IsType<PromptTextBoxViewModel>(prompt.DataContext);
            promptVm.Text = "Narrator";
            promptVm.OkCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(task.IsCompletedSuccessfully);

            Assert.Equal(2, tracks.TrackCount);
            Assert.Equal("Anna", tracks.GetTrackLabel(0));
            Assert.Equal("Narrator", tracks.GetTrackLabel(1));

            var narratorY = RowCenterY(tracks, 1);
            Drag(window, tracks, new Point(150, narratorY), new Point(350, narratorY));
            vm.AudioVisualizer!.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter,
            });
            Dispatcher.UIThread.RunJobs();

            var narratorLine = Assert.Single(vm.Subtitles, p => p.Actor == "Narrator");
            Assert.Equal(1.5, narratorLine.StartTime.TotalSeconds, 1);
            Assert.Equal(3.5, narratorLine.EndTime.TotalSeconds, 1);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void ManyHeaderStyles_DoNotFloodTimeline_AndPinnedStyleGetsDedicatedRow()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            var manyStyles = Enumerable.Range(1, 10)
                .Select(i => new SsaStyle { Name = $"Style{i:D2}", Alignment = "2" })
                .ToArray();
            SetAssaWithStyles(vm, manyStyles);

            // Only two of the ten styles are used.
            vm.Subtitles.Add(new SubtitleLineViewModel { Number = 1, Text = "One", Style = "Style01", StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(2) });
            vm.Subtitles.Add(new SubtitleLineViewModel { Number = 2, Text = "Two", Style = "Style02", StartTime = TimeSpan.FromSeconds(3), EndTime = TimeSpan.FromSeconds(4) });

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Style);

            // Unused header styles must not flood a 10-style file.
            Assert.Equal(2, tracks.TrackCount);
            Assert.Equal("Style01", tracks.GetTrackLabel(0));
            Assert.Equal("Style02", tracks.GetTrackLabel(1));

            // Explicitly pinning Style09 gives it a row, even when 7 other styles are in use.
            for (var i = 3; i <= 7; i++)
            {
                vm.Subtitles.Add(new SubtitleLineViewModel
                {
                    Number = i,
                    Text = $"Line {i}",
                    Style = $"Style{i:D2}",
                    StartTime = TimeSpan.FromSeconds(i * 2),
                    EndTime = TimeSpan.FromSeconds(i * 2 + 1),
                });
            }

            vm.PinTimelineTrackKey(TimelineTrackGrouping.Style, "Style09");
            tracks.RefreshAndActivate("Style09");

            Assert.Equal(TimelineTracks.MaxGroupTracks, tracks.TrackCount);
            var labels = Enumerable.Range(0, tracks.TrackCount).Select(tracks.GetTrackLabel).ToList();
            Assert.Contains("Style09", labels);
            Assert.DoesNotContain("Style09 ...", labels);
            Assert.EndsWith(" ...", labels[^1]);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void AssaEmptyStyle_NormalizesToDefaultRow()
    {
        Se.Settings.Waveform.TimelineShowThumbnails = false;

        var (window, vm) = CreateMainViewModel();
        try
        {
            SetAssaWithStyles(vm, new SsaStyle { Name = "Default", Alignment = "2" });
            vm.Subtitles.Add(new SubtitleLineViewModel { Number = 1, Text = "Implicit", Style = string.Empty, StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(2) });
            vm.Subtitles.Add(new SubtitleLineViewModel { Number = 2, Text = "Explicit", Style = "Default", StartTime = TimeSpan.FromSeconds(3), EndTime = TimeSpan.FromSeconds(4) });

            var tracks = ShowTimeline(window, vm, TimelineTrackGrouping.Style);

            Assert.Equal(1, tracks.TrackCount);
            Assert.Equal("Default", tracks.GetTrackLabel(0));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    private static void SetAssaWithStyles(MainViewModel vm, params SsaStyle[] styles)
    {
        vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is AdvancedSubStationAlpha);
        var header = AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(
            AdvancedSubStationAlpha.DefaultHeader,
            styles.ToList());
        vm.ApplyAssaHeader(header);
    }

    private static TimelineTracks ShowTimeline(Window window, MainViewModel vm, TimelineTrackGrouping grouping)
    {
        Se.Settings.Waveform.ShowTimelineTracks = true;
        Se.Settings.Waveform.TimelineTrackGrouping = grouping.ToString();
        InitLayout.MakeLayout(vm.MainView!, vm, 1);
        Dispatcher.UIThread.RunJobs();

        const int sampleRate = 100;
        var peaks = new WavePeak2[sampleRate * 120];
        for (var i = 0; i < peaks.Length; i++)
        {
            var amplitude = (short)(Math.Sin(i * 0.25) * 9000);
            peaks[i] = new WavePeak2(Math.Abs(amplitude), (short)-Math.Abs(amplitude));
        }

        if (vm.GetVideoPlayerControl() is { } vp)
        {
            vp.Duration = 120;
        }

        var visualizer = vm.AudioVisualizer!;
        visualizer.WavePeaks = new WavePeakData2(sampleRate, peaks);
        visualizer.ZoomFactor = 1.0;
        SyncVisualizer(vm);

        var tracks = window.GetLogicalDescendants().OfType<TimelineTracks>().Single();
        tracks.Grouping = grouping;
        tracks.UpdateTracks();
        Dispatcher.UIThread.RunJobs();
        return tracks;
    }

    private static void SyncVisualizer(MainViewModel vm)
    {
        vm.AudioVisualizer!.SetPosition(0, vm.Subtitles, 0, -1, new List<SubtitleLineViewModel>());
        Dispatcher.UIThread.RunJobs();
    }

    private static double RowCenterY(TimelineTracks tracks, int trackIndex)
    {
        var rowHeight = tracks.TrackCount > 2 ? TimelineTracks.CompactSubtitleRowHeight : TimelineTracks.SubtitleRowHeight;
        return tracks.SubtitleRowsTop + trackIndex * (rowHeight + TimelineTracks.RowGap) + rowHeight / 2;
    }

    private static void Drag(Window window, Control tracks, Point from, Point to)
    {
        var start = tracks.TranslatePoint(from, window)!.Value;
        var end = tracks.TranslatePoint(to, window)!.Value;
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        for (var i = 1; i <= 5; i++)
        {
            window.MouseMove(new Point(start.X + (end.X - start.X) * i / 5, start.Y + (end.Y - start.Y) * i / 5), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
        }

        window.MouseUp(end, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void RightClick(Window window, TimelineTracks tracks, Point point)
    {
        var winPoint = tracks.TranslatePoint(point, window)!.Value;
        window.MouseMove(winPoint);
        window.MouseDown(winPoint, MouseButton.Right);
        window.MouseUp(winPoint, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
    }

    private static SKBitmap CapturePng(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        using var frame = window.CaptureRenderedFrame()!;
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        stream.Position = 0;
        return SKBitmap.Decode(stream);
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
        if (vm.AudioVisualizer?.MenuFlyout?.IsOpen == true)
        {
            vm.AudioVisualizer.MenuFlyout.Hide();
            Dispatcher.UIThread.RunJobs();
        }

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
