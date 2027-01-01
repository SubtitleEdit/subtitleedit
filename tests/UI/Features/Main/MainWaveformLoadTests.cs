using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using SkiaSharp;

namespace UITests.Features.Main;

/// <summary>
/// The waveform cache file names are a hash of the video's own bytes. A read of an online-only file
/// in Dropbox or iCloud Drive waits until the file is downloaded, so hashing on the UI thread froze
/// the app when a subtitle was opened next to such a video (#14912).
/// </summary>
public class MainWaveformLoadTests
{
    [AvaloniaFact]
    public void RemoveSelectedShotChanges_PreservesGapsAndText_AndPersistsUndoRedo()
    {
        var (window, vm) = CreateMainViewModel();
        var video = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(video, Guid.NewGuid().ToByteArray().Concat(new byte[70_000]).ToArray());
            typeof(MainViewModel).GetField("_videoFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(vm, video);
            var request = vm.BeginWaveformLoad(video, -1);
            foreach (var start in new[] { 4000, 2500, 1000, 1500 })
            {
                vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph("Text", start, start + 1000), null!)
                {
                    Number = vm.Subtitles.Count + 1,
                });
            }

            Dispatcher.UIThread.RunJobs();
            vm.SubtitleGrid.SelectedItems!.Clear();
            vm.SubtitleGrid.SelectedItems.Add(vm.Subtitles[0]);
            vm.SubtitleGrid.SelectedItems.Add(vm.Subtitles[2]);
            vm.SubtitleGrid.SelectedItems.Add(vm.Subtitles[3]);
            vm.Subtitles[0].Text = "Unsaved edit";
            var subtitleHash = vm.GetFastHash();
            double[] before = [0.999, 1, 1.75, 2.5, 2.501, 3, 4, 5, 5.001];
            double[] after = [0.999, 2.501, 3, 5.001];
            vm.AudioVisualizer!.ShotChanges = [.. before];

            vm.RemoveShotChangesFromSelectedLinesCommand.Execute(null);
            vm.SaveDetectedShotChanges(request, [9]);
            Assert.Equal(after, vm.AudioVisualizer.ShotChanges);
            Assert.Equal(after, ShotChangesHelper.FromDisk(video));
            Assert.Equal(subtitleHash, vm.GetFastHash());

            // Repeating the command without a matching cut must not add an undo step.
            vm.RemoveShotChangesFromSelectedLinesCommand.Execute(null);
            vm.UndoCommand.Execute(null);
            Assert.Equal(before, vm.AudioVisualizer.ShotChanges);
            Assert.Equal(before, ShotChangesHelper.FromDisk(video));
            Assert.Equal("Unsaved edit", vm.Subtitles[0].Text);
            vm.RedoCommand.Execute(null);
            Assert.Equal(after, ShotChangesHelper.FromDisk(video));
            Assert.Equal(subtitleHash, vm.GetFastHash());
        }
        finally
        {
            ShotChangesHelper.DeleteShotChanges(video, -1);
            File.Delete(video);
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemoveLastShotChange_UndoRespectsLaterEditsAndNewLoads(bool reload)
    {
        var (window, vm) = CreateMainViewModel();
        var video = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(video, Guid.NewGuid().ToByteArray().Concat(new byte[70_000]).ToArray());
            typeof(MainViewModel).GetField("_videoFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(vm, video);
            vm.BeginWaveformLoad(video, -1);
            vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph("Text", 1000, 2000), null!) { Number = 1 });
            vm.SelectAndScrollToSubtitle(vm.Subtitles[0]);
            vm.AudioVisualizer!.ShotChanges = [1.5];
            ShotChangesHelper.SaveShotChanges(video, [1.5], -1);
            vm.RemoveShotChangesFromSelectedLinesCommand.Execute(null);
            Assert.Empty(ShotChangesHelper.FromDisk(video));
            Assert.False(vm.ShowShotChangesListMenuItem);

            if (reload)
            {
                vm.BeginWaveformLoad(video, -1);
            }
            else
            {
                vm.AudioVisualizer.CurrentVideoPositionSeconds = 3;
                vm.ToggleShotChangesAtVideoPositionCommand.Execute(null);
            }

            double[] expected = reload ? [] : [3];
            vm.UndoCommand.Execute(null);
            Assert.Equal(expected, vm.AudioVisualizer.ShotChanges);
            Assert.Equal(expected, ShotChangesHelper.FromDisk(video));
        }
        finally
        {
            ShotChangesHelper.DeleteShotChanges(video, -1);
            File.Delete(video);
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ManualShotEdit_WinsOverQueuedDetectionAndFinalSave(bool removeLast)
    {
        var (window, vm) = CreateMainViewModel();
        var video = Path.GetTempFileName();
        File.WriteAllBytes(video, Guid.NewGuid().ToByteArray().Concat(new byte[70_000]).ToArray());
        try
        {
            typeof(MainViewModel).GetField("_videoFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(vm, video);
            var request = vm.BeginWaveformLoad(video, -1);
            var av = vm.AudioVisualizer!;
            vm.PublishShotChanges(request, [1], 0);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, Assert.Single(av.ShotChanges));

            vm.PublishShotChanges(request, [1, 3], 1);
            av.CurrentVideoPositionSeconds = removeLast ? 1 : 2;
            vm.ToggleShotChangesAtVideoPositionCommand.Execute(null);
            double[] expected = removeLast ? [] : [1, 2];
            Assert.Equal(expected, av.ShotChanges);

            Dispatcher.UIThread.RunJobs();
            vm.SaveDetectedShotChanges(request, [1, 3]);
            Assert.Equal(expected, ShotChangesHelper.FromDisk(video));
            Assert.Equal(expected, av.ShotChanges);

            // A late cache hit can still supply peaks, but its cuts predate the edit.
            var peaks = new WavePeakData2(1, [new WavePeak2(10, -10)]);
            vm.PostCachedWaveform(request, new("a.wav", "a.spec", peaks, null, [1, 3]));
            Dispatcher.UIThread.RunJobs();
            Assert.Same(peaks, av.WavePeaks);
            Assert.Equal(expected, av.ShotChanges);

            // A new load can still detect and persist cuts.
            var next = vm.BeginWaveformLoad(video, -1);
            vm.SaveDetectedShotChanges(next, [4]);
            Assert.Equal(4, Assert.Single(ShotChangesHelper.FromDisk(video)));
        }
        finally
        {
            ShotChangesHelper.DeleteShotChanges(video, -1);
            File.Delete(video);
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task MissingWaveform_RestoresSavedShotChangesOnFirstOpen()
    {
        using var settings = new SettingsScope("Waveform.WaveformAutoGenerate");
        Se.Settings.Waveform.WaveformAutoGenerate = false;
        var (window, vm) = CreateMainViewModel();
        var video = Path.GetTempFileName();
        File.WriteAllBytes(video, Guid.NewGuid().ToByteArray().Concat(new byte[70_000]).Concat(Guid.NewGuid().ToByteArray()).ToArray());
        try
        {
            ShotChangesHelper.SaveShotChanges(video, [1.25, 4.5], -1);
            typeof(MainViewModel).GetField("_videoFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(vm, video);
            await vm.LoadWaveformAndSpectrogram(video);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new[] { 1.25, 4.5 }, vm.AudioVisualizer!.ShotChanges);
        }
        finally
        {
            ShotChangesHelper.DeleteShotChanges(video, -1);
            File.Delete(video);
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RebuildingAudioCache_KeepsSavedShotChanges(bool existingPeaks)
    {
        var (window, vm) = CreateMainViewModel();
        var video = Path.GetTempFileName();
        File.WriteAllBytes(video, Guid.NewGuid().ToByteArray().Concat(new byte[70_000]).Concat(Guid.NewGuid().ToByteArray()).ToArray());
        var peak = WavePeakGenerator2.GetPeakWaveFileName(video, 1);
        try
        {
            ShotChangesHelper.SaveShotChanges(video, [2.5], -1);
            if (existingPeaks)
            {
                using var stream = File.Create(peak);
                WavePeakGenerator2.WriteWaveformData(stream, 100, [new WavePeak2(42, -42)]);
            }

            var request = vm.BeginWaveformLoad(video, 1);
            var cached = await vm.LookUpCachedWaveformAsync(request, autoGenerate: true, generateSpectrogram: true);
            Assert.NotNull(cached);
            Assert.Null(cached.WavePeaks);
            Assert.Equal(2.5, Assert.Single(cached.ShotChanges));
        }
        finally
        {
            ShotChangesHelper.DeleteShotChanges(video, -1);
            File.Delete(peak);
            File.Delete(video);
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReturningToTrack_WaitsForPendingCacheWrite(bool autoGenerate)
    {
        var (window, vm) = CreateMainViewModel();
        var video = Path.GetTempFileName();
        File.WriteAllBytes(video, Guid.NewGuid().ToByteArray());
        var peak = WavePeakGenerator2.GetPeakWaveFileName(video, 1);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var pending = (HashSet<string>)typeof(MainViewModel).GetField("_waveformsBeingGenerated", flags)!.GetValue(vm)!;
        var gate = (Lock)typeof(MainViewModel).GetField("_waveformsBeingGeneratedLock", flags)!.GetValue(vm)!;
        try
        {
            typeof(MainViewModel).GetField("_videoFileName", flags)!.SetValue(vm, video);
            vm.BeginWaveformLoad(video, 1);
            lock (gate) pending.Add(peak);
            vm.BeginWaveformLoad(video, 2);
            var current = vm.BeginWaveformLoad(video, 1);
            var lookup = vm.LookUpCachedWaveformAsync(current, autoGenerate, false);
            Assert.False(lookup.IsCompleted);

            using (var stream = File.Create(peak))
            {
                WavePeakGenerator2.WriteWaveformData(stream, 100, [new WavePeak2(42, -42)]);
            }

            lock (gate) pending.Remove(peak);
            var result = await lookup.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(42, result?.WavePeaks?.HighestPeak);
        }
        finally
        {
            lock (gate) pending.Remove(peak);
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
            File.Delete(peak);
            File.Delete(video);
        }
    }

    // A start that fails after the peak file is registered must release it, or every later
    // visit to the track waits for a cache write that never comes.
    [AvaloniaFact]
    public void FailedExtractionStart_DoesNotLeavePeakFilePending()
    {
        using var settings = new SettingsScope("General.FfmpegPath", "General.FfmpegUseCenterChannelOnly");
        var (window, vm) = CreateMainViewModel();
        var video = Path.GetTempFileName();
        var peak = WavePeakGenerator2.GetPeakWaveFileName(video, 1);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var pending = (HashSet<string>)typeof(MainViewModel).GetField("_waveformsBeingGenerated", flags)!.GetValue(vm)!;
        var control = vm.GetVideoPlayerControl()!;
        var playerField = control.GetType().GetField("_videoPlayerInstance", flags)!;
        var originalPlayer = playerField.GetValue(control);
        try
        {
            // Any existing file selects the ffmpeg encoder; nothing is started before the failure.
            Se.Settings.General.FfmpegPath = video;
            Se.Settings.General.FfmpegUseCenterChannelOnly = false;
            playerField.SetValue(control, DispatchProxy.Create<IVideoPlayer, DisposedPlayer>());
            var start = typeof(MainViewModel).GetMethod("StartWaveformExtraction", flags)!;

            var exception = Assert.Throws<TargetInvocationException>(() => start.Invoke(vm, [video, 1, peak, peak + ".tiles"]));

            Assert.IsType<ObjectDisposedException>(exception.InnerException);
            Assert.DoesNotContain(peak, pending);
        }
        finally
        {
            playerField.SetValue(control, originalPlayer);
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
            File.Delete(video);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LateCacheWrite_CannotSupplyOtherChannelMix(bool originalCenterOnly)
    {
        using var settings = new SettingsScope("General.FfmpegUseCenterChannelOnly");
        var video = Path.GetTempFileName();
        File.WriteAllBytes(video, Guid.NewGuid().ToByteArray());
        Se.Settings.General.FfmpegUseCenterChannelOnly = originalCenterOnly;
        var peak = WavePeakGenerator2.GetPeakWaveFileName(video, 1);
        var tiles = WavePeakGenerator2.SpectrogramDrawer.GetSpectrogramFileName(video, 1);
        try
        {
            Se.Settings.General.FfmpegUseCenterChannelOnly = !originalCenterOnly;
            File.WriteAllBytes(peak, []);
            File.WriteAllBytes(tiles, []);
            foreach (var track in new[] { 1, -1 })
            {
                Assert.False(File.Exists(WavePeakGenerator2.GetPeakWaveFileName(video, track)));
                Assert.False(File.Exists(WavePeakGenerator2.SpectrogramDrawer.GetSpectrogramFileName(video, track)));
            }
        }
        finally
        {
            File.Delete(peak);
            File.Delete(tiles);
            File.Delete(video);
        }
    }

    [AvaloniaFact]
    public async Task LoadWaveformAndSpectrogram_VideoReadBlocks_ReturnsWithoutWaiting()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Needs mkfifo to make a video whose read blocks.");
        }

        // A named pipe stands in for the online-only file: opening it for reading blocks until a
        // writer shows up, just as reading a cloud placeholder blocks until the download is done.
        var folder = Path.Combine(SettingsIsolationFixture.SettingsDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var videoFileName = Path.Combine(folder, "movie.mp4");
        MakeFifo(videoFileName);

        var released = 0;
        void Release()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                // Opening the write end blocks too, until the reader is there - keep it off this thread.
                _ = Task.Run(() =>
                {
                    using var writer = new FileStream(videoFileName, FileMode.Open, FileAccess.Write);
                });
            }
        }

        // Reading on the calling thread would never return; this turns that hang into a failure.
        using var watchdog = new Timer(_ => Release(), null, TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan);

        var (window, vm) = CreateMainViewModel();
        try
        {
            var load = vm.LoadWaveformAndSpectrogram(videoFileName);
            var returnedBeforeRelease = Volatile.Read(ref released) == 0;
            var completedBeforeRelease = load.IsCompleted;
            Release();

            Assert.True(returnedBeforeRelease, "The video was read on the calling (UI) thread.");
            Assert.False(completedBeforeRelease, "The video was never read, so the test proves nothing.");

            // A pipe cannot be hashed (no length), so the load ends in a logged error, not a crash.
            await load.WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void QueuedWaveform_OnlyCurrentLoadCanPublish(bool cached, bool changeTrack)
    {
        var (window, vm) = CreateMainViewModel();
        using var tile = new SKBitmap(1, 1);
        using var stale = new SpectrogramData2(2, 1, 1, [tile]);
        try
        {
            var video = typeof(MainViewModel).GetField("_videoFileName", BindingFlags.NonPublic | BindingFlags.Instance)!;
            video.SetValue(vm, "a.mkv");
            var first = vm.BeginWaveformLoad("a.mkv", 1);
            var oldPeaks = new WavePeakData2(1, [new WavePeak2(10, -10)]);
            if (cached)
            {
                vm.PostCachedWaveform(first, new("a.wav", "a.spec", oldPeaks, stale, [1]));
            }
            else
            {
                vm.PostExtractedWaveform(first, "a.wav", oldPeaks, stale);
            }

            // Switch after the worker posted its result but before the dispatcher runs.
            if (changeTrack)
            {
                vm.BeginWaveformLoad("a.mkv", 2);
            }
            else
            {
                video.SetValue(vm, "b.mkv");
            }

            var current = new WavePeakData2(1, [new WavePeak2(20, -20)]);
            var av = vm.AudioVisualizer!;
            av.WavePeaks = current;
            av.ShotChanges = [2];
            Dispatcher.UIThread.RunJobs();

            Assert.Same(current, av.WavePeaks);
            Assert.Equal(2, Assert.Single(av.ShotChanges));
            Assert.Null(av.GetSpectrogram());
            Assert.Empty(stale.Images);
        }
        finally
        {
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void QueuedWaveform_CurrentLoadPublishesPeaksAndTiles(bool cached)
    {
        var (window, vm) = CreateMainViewModel();
        using var tile = new SKBitmap(1, 1);
        using var tiles = new SpectrogramData2(2, 1, 1, [tile]);
        try
        {
            typeof(MainViewModel).GetField("_videoFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(vm, "a.mkv");
            var request = vm.BeginWaveformLoad("a.mkv", 1);
            var peaks = new WavePeakData2(1, [new WavePeak2(10, -10)]);
            if (cached)
            {
                vm.PostCachedWaveform(request, new("a.wav", "a.spec", peaks, tiles, [1]));
            }
            else
            {
                vm.PostExtractedWaveform(request, "a.wav", peaks, tiles);
            }

            Dispatcher.UIThread.RunJobs();
            Assert.Same(peaks, vm.AudioVisualizer!.WavePeaks);
            Assert.Same(tiles, vm.AudioVisualizer.GetSpectrogram());
            Assert.Single(tiles.Images);
        }
        finally
        {
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ClearDuringTileGeneration_DiscardsCompletedSpectrogram()
    {
        var (window, vm) = CreateMainViewModel();
        using var pending = new SpectrogramData2(256, 8, 0.01, new float[256 * 8]);
        try
        {
            var av = vm.AudioVisualizer!;
            var loading = av.SetSpectrogramAsync(pending);
            av.SetSpectrogram(null);
            await loading;
            Assert.Null(av.GetSpectrogram());
            Assert.Empty(pending.Images);
        }
        finally
        {
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("VideoCloseFile", true)]
    [InlineData("ReloadWaveformForCurrentAudioTrack", true)]
    [InlineData("ResetSubtitle", false)]
    public async Task RunningExtraction_IsKilledWithItsVideoOrAudioTrack(string method, bool expectKilled)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Uses sleep as a stand-in for a long-running ffmpeg.");
        }

        // The track switch loads the next waveform; that must not start a real extraction here.
        using var settings = new SettingsScope("Waveform.WaveformAutoGenerate");
        Se.Settings.Waveform.WaveformAutoGenerate = false;
        var (window, vm) = CreateMainViewModel();
        using var process = new Process { StartInfo = new ProcessStartInfo("sleep", "60") { UseShellExecute = false } };
        var processId = 0;
        Task? extraction = null;
        try
        {
            typeof(MainViewModel).GetField("_videoFileName", NonPublic)!.SetValue(vm, "a.mkv");
            var request = vm.BeginWaveformLoad("a.mkv", 1);
            var token = GetTrackJobsSource(vm).Token;
            var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
            extraction = (Task)Invoke(vm, "ExtractWaveformAndSpectrogramAndShotChanges",
                [process, temp, "a.wav", "a.spec", request, token, 0d])!;
            processId = process.Id;

            var target = typeof(MainViewModel).GetMethod(method, NonPublic)!;
            target.Invoke(vm, target.GetParameters().Select(p => p.DefaultValue).ToArray());

            if (expectKilled)
            {
                // The worker waits for the process to exit, so it completing means ffmpeg is gone.
                await extraction.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.ThrowsAny<ArgumentException>(() => Process.GetProcessById(processId));
            }
            else
            {
                await Task.Delay(500);
                Assert.False(process.HasExited);
            }
        }
        finally
        {
            if (extraction is { IsCompleted: false })
            {
                Invoke(vm, "CancelVideoJobs");
                await extraction.WaitAsync(TimeSpan.FromSeconds(10));
            }

            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ClosingTheVideo_KillsTheRunningFfmpegExtraction()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Uses a shell script as a stand-in for ffmpeg.");
        }

        var folder = Path.Combine(SettingsIsolationFixture.SettingsDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var pidFile = Path.Combine(folder, "extract.pid");
        var video = Path.Combine(folder, "movie.mkv");
        File.WriteAllBytes(video, Guid.NewGuid().ToByteArray());
        var ffmpeg = Path.Combine(folder, "ffmpeg");
        File.WriteAllText(ffmpeg, $"#!/bin/sh\ncase \"$*\" in *.wav*) ;; *) exit 0 ;; esac\necho $$ > '{pidFile}'\nexec sleep 30\n");
        if (!OperatingSystem.IsWindows()) // skipped above; this is for the analyzer
        {
            File.SetUnixFileMode(ffmpeg, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        using var settings = new SettingsScope("General.FfmpegPath");
        var (window, vm) = CreateMainViewModel();
        var previousFfmpeg = Configuration.Settings.General.FFmpegLocation;
        try
        {
            // The extraction reads the first, the "is ffmpeg installed" check the second.
            Se.Settings.General.FfmpegPath = ffmpeg;
            Configuration.Settings.General.FFmpegLocation = ffmpeg;
            typeof(MainViewModel).GetField("_videoFileName", NonPublic)!.SetValue(vm, video);
            Invoke(vm, "StartWaveformExtraction",
                [video, -1, Path.Combine(folder, "peaks.wav"), Path.Combine(folder, "spectrogram")]);
            for (var i = 0; i < 100 && (!File.Exists(pidFile) || new FileInfo(pidFile).Length == 0); i++)
            {
                await Task.Delay(50);
            }

            using var process = Process.GetProcessById(int.Parse(File.ReadAllText(pidFile)));
            Invoke(vm, "VideoCloseFile");

            Assert.True(process.WaitForExit(5000), "ffmpeg outlived its video");
        }
        finally
        {
            Configuration.Settings.General.FFmpegLocation = previousFfmpeg;
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
            Directory.Delete(folder, recursive: true);
        }
    }

    public class DelayedPlayer : DispatchProxy
    {
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IVideoPlayer.LoadFile))
            {
                Started.TrySetResult();
                return Loaded.Task;
            }

            if (method.Name == nameof(IVideoPlayer.GetAudioTracks))
            {
                return new List<AudioTrackInfo>();
            }

            if (method.Name == "get_Duration")
            {
                return 60d;
            }

            return method.ReturnType.IsValueType && method.ReturnType != typeof(void)
                ? Activator.CreateInstance(method.ReturnType)
                : null;
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PlayerLoad_IsCancelledByCloseButSurvivesTrackSwitch(bool closeVideo)
    {
        var (window, vm) = CreateMainViewModel();
        var control = vm.GetVideoPlayerControl()!;
        var field = control.GetType().GetField("_videoPlayerInstance", NonPublic)!;
        var original = field.GetValue(control);
        var player = DispatchProxy.Create<IVideoPlayer, DelayedPlayer>();
        var delayed = (DelayedPlayer)player;
        using var settings = new SettingsScope("Waveform.WaveformAutoGenerate");
        Se.Settings.Waveform.WaveformAutoGenerate = false;
        var fileName = typeof(MainViewModel).GetField("_videoFileName", NonPublic)!;
        try
        {
            field.SetValue(control, player);
            fileName.SetValue(vm, "old.mkv");
            var open = (Task)Invoke(vm, "VideoOpenFile", ["delayed.mkv", -1, 0d])!;
            await delayed.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var sequence = typeof(MainViewModel).GetField("_waveformLoadSequence", NonPublic)!;
            var loadingSequence = sequence.GetValue(vm);
            if (closeVideo)
            {
                Invoke(vm, "VideoCloseFile");
            }
            else
            {
                Invoke(vm, "PickAudioTrack", [new AudioTrackInfo { Id = 2, FfIndex = 2 }]);
                Assert.Null(typeof(MainViewModel).GetField("_audioTrack", NonPublic)!.GetValue(vm));
                Assert.Equal(loadingSequence, sequence.GetValue(vm)); // No new request for old.mkv.
            }

            var sequenceBeforeCompletion = sequence.GetValue(vm);
            delayed.Loaded.SetResult();
            await open.WaitAsync(TimeSpan.FromSeconds(5));

            var expected = closeVideo ? string.Empty : "delayed.mkv";
            Assert.Equal(expected, fileName.GetValue(vm));
            Assert.Equal(expected, control.GetType().GetField("_videoFileName", NonPublic)!.GetValue(control));
            Assert.Equal(!closeVideo, vm.IsVideoLoaded);
            Assert.Equal(closeVideo, GetTrackJobsSource(vm).IsCancellationRequested);
            if (closeVideo)
            {
                Assert.Equal(sequenceBeforeCompletion, sequence.GetValue(vm));
            }
            else
            {
                var track = GetTrackJobsSource(vm);
                var video = (CancellationTokenSource)typeof(MainViewModel).GetField("_videoOpenTokenSource", NonPublic)!.GetValue(vm)!;
                Invoke(vm, "PickAudioTrack", [new AudioTrackInfo { Id = 2, FfIndex = 2 }]);
                Assert.True(track.IsCancellationRequested);
                Assert.False(video.IsCancellationRequested);
                Assert.False(GetTrackJobsSource(vm).IsCancellationRequested);
            }
        }
        finally
        {
            delayed.Loaded.TrySetResult();
            field.SetValue(control, original);
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void VideoJob_IsCancellableBeforeWorkerStarts()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Uses sleep as a stand-in for ffmpeg.");
        }

        var (window, vm) = CreateMainViewModel();
        using var process = new Process { StartInfo = new ProcessStartInfo("sleep", "30") { UseShellExecute = false } };
        try
        {
            var token = GetTrackJobsSource(vm).Token;
            using var registration = (CancellationTokenRegistration)Invoke(vm, "StartVideoJob", [process, token])!;
            Invoke(vm, "CancelVideoJobs");
            Assert.True(process.WaitForExit(5000));

            using var late = new Process();
            Assert.Null(Invoke(vm, "StartVideoJob", [late, token]));
        }
        finally
        {
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void VideoJobs_StayCancelledAfterTheWindowClosed()
    {
        var (window, vm) = CreateMainViewModel();
        window.SuppressSaveChangesPromptOnClose(vm);
        window.Close();

        var request = vm.BeginWaveformLoad(string.Empty, -1);
        var visualizer = vm.AudioVisualizer!;
        visualizer.ShotChanges = [];
        vm.PublishShotChanges(request, [1], 0);
        Invoke(vm, "CleanUp");
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(visualizer.ShotChanges);

        // A video open that was still in flight cancels the previous jobs before starting its own.
        Invoke(vm, "CancelVideoJobs");

        Assert.True(GetTrackJobsSource(vm).IsCancellationRequested);
    }

    private const BindingFlags NonPublic = BindingFlags.NonPublic | BindingFlags.Instance;

    private static object? Invoke(MainViewModel vm, string method, object?[]? args = null) =>
        typeof(MainViewModel).GetMethod(method, NonPublic)!.Invoke(vm, args);

    private static CancellationTokenSource GetTrackJobsSource(MainViewModel vm) =>
        (CancellationTokenSource)typeof(MainViewModel).GetField("_trackJobsTokenSource", NonPublic)!.GetValue(vm)!;

    private static void MakeFifo(string path)
    {
        var startInfo = new ProcessStartInfo("mkfifo") { UseShellExecute = false };
        startInfo.ArgumentList.Add(path);
        using var process = Process.Start(startInfo)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    // Reading the duration of a disposed mpv or VLC player throws.
    public class DisposedPlayer : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new ObjectDisposedException(nameof(IVideoPlayer));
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
}
