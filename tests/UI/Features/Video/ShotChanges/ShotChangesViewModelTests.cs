using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Video.ShotChanges;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.Diagnostics;

namespace UITests.Features.Video.ShotChanges;

public class ShotChangesViewModelTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly List<string> _files = new();

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();

        foreach (var file in _files.Where(File.Exists))
        {
            File.Delete(file);
        }
    }

    private ShotChangesViewModel ShowWindow(string videoFileName = "")
    {
        var vm = new ShotChangesViewModel();
        var window = new ShotChangesWindow(vm);
        _windows.Add(window);
        window.Show();
        vm.Initialize(videoFileName);
        Dispatcher.UIThread.RunJobs();
        return vm;
    }

    private string WriteTempFile(string extension, string content)
    {
        var fileName = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);
        File.WriteAllText(fileName, content);
        _files.Add(fileName);
        return fileName;
    }

    [AvaloniaFact]
    public async Task ClosingTheWindowWhileGenerating_KillsFfmpeg()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Uses a shell script as a stand-in for ffmpeg.");
        }

        var pidFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pid");
        var ffmpeg = WriteTempFile(".sh", $"#!/bin/sh\ncase \"$*\" in *scene*) ;; *) exit 0 ;; esac\necho $$ > '{pidFile}'\nexec sleep 30\n");
        _files.Add(pidFile);
        if (!OperatingSystem.IsWindows()) // skipped above; this is for the analyzer
        {
            File.SetUnixFileMode(ffmpeg, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var previousFfmpeg = Configuration.Settings.General.FFmpegLocation;
        var vm = ShowWindow();
        try
        {
            Configuration.Settings.General.FFmpegLocation = ffmpeg;
            vm.GenerateShotChangesFfmpegCommand.Execute(null);
            for (var i = 0; i < 100 && (!File.Exists(pidFile) || new FileInfo(pidFile).Length == 0); i++)
            {
                await Task.Delay(50);
            }

            using var process = Process.GetProcessById(int.Parse(File.ReadAllText(pidFile)));
            _windows[0].Close();

            Assert.True(process.WaitForExit(5000), "ffmpeg outlived its window");
        }
        finally
        {
            Configuration.Settings.General.FFmpegLocation = previousFfmpeg;
        }
    }

    [AvaloniaFact]
    public void SecondsWithDecimalCommaAreImported()
    {
        var vm = ShowWindow();
        vm.TimeCodeSeconds = true;
        vm.ImportText = "1,5" + Environment.NewLine + "2,25";

        vm.OkCommand.Execute(null);

        Assert.Equal(new[] { 1.5, 2.25 }, vm.FfmpegLines.Select(p => p.Seconds));
    }

    [AvaloniaFact]
    public void MatroskaChapterFileKeepsSubSecondPrecision()
    {
        // 00:00:12.480 - the old writer emitted frames in the last field (":12"), which the
        // hours:minutes:seconds:milliseconds parser then read back as 12 milliseconds.
        var fileName = WriteTempFile(".xml",
            "<Chapters><EditionEntry><ChapterAtom>" +
            "<ChapterTimeStart>00:00:12.480000000</ChapterTimeStart>" +
            "</ChapterAtom></EditionEntry></Chapters>");

        var vm = ShowWindow();
        vm.LoadTextFile(fileName).GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();

        vm.OkCommand.Execute(null);

        var item = Assert.Single(vm.FfmpegLines);
        Assert.Equal(12.48, item.Seconds, 3);
    }

    [AvaloniaFact]
    public void JsonShotChangesFileIsImported()
    {
        var fileName = WriteTempFile(".json",
            "[{\"frame_time\": 1.5}, {\"frame_time\": 12.48}]");

        var vm = ShowWindow();
        vm.LoadTextFile(fileName).GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();

        vm.OkCommand.Execute(null);

        Assert.Equal(new[] { 1.5, 12.48 }, vm.FfmpegLines.Select(p => p.Seconds));
    }

    [Theory]
    [InlineData(86400, 23.976)]
    [InlineData(108000, 29.97)]
    [InlineData(216000, 59.94)]
    public void FrameNumbers_UseExactRateAndContainerStart(int frame, double fps)
    {
        Assert.Equal(0.02, ShotChangesViewModel.FrameToSeconds(0, fps, 0.02), 9);
        Assert.Equal(3603.62, ShotChangesViewModel.FrameToSeconds(frame, fps, 0.02), 9);
    }

    [AvaloniaFact]
    public async Task FrameNumberImport_UsesProjectRateWithoutVideoMetadata()
    {
        var general = Se.Settings.General;
        var oldRate = general.CurrentFrameRate;
        var waveform = Se.Settings.Waveform;
        var oldFormat = waveform.ShotChangesImportTimeCodeFormat;
        try
        {
            general.CurrentFrameRate = 29.97;
            var vm = ShowWindow();
            vm.TimeCodeFrames = true;
            vm.ImportText = "108000";

            await vm.OkCommand.ExecuteAsync(null);

            Assert.Equal(3603.6, Assert.Single(vm.FfmpegLines).Seconds, 6);
        }
        finally
        {
            general.CurrentFrameRate = oldRate;
            waveform.ShotChangesImportTimeCodeFormat = oldFormat;
        }
    }

    [AvaloniaFact]
    public async Task ImmediateFrameImport_WaitsForVideoRateAndStart()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Uses a shell script as a stand-in for ffmpeg.");
        }

        var video = WriteTempFile(".mkv", "video");
        var ffmpeg = WriteTempFile(".sh", "#!/bin/sh\necho 'Duration: 02:00:00.00, start: 0.020, bitrate: 500 kb/s'\necho 'Video: h264, 29.97 fps'\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(ffmpeg, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var oldFfmpeg = Configuration.Settings.General.FFmpegLocation;
        var oldFormat = Se.Settings.Waveform.ShotChangesImportTimeCodeFormat;
        try
        {
            Configuration.Settings.General.FFmpegLocation = ffmpeg;
            var vm = ShowWindow(video);
            vm.TimeCodeFrames = true;
            vm.ImportText = "0" + Environment.NewLine + "108000";

            await vm.OkCommand.ExecuteAsync(null);

            Assert.Equal(0.02, vm.FfmpegLines[0].Seconds, 6);
            Assert.Equal(3603.62, vm.FfmpegLines[1].Seconds, 6);
        }
        finally
        {
            Configuration.Settings.General.FFmpegLocation = oldFfmpeg;
            Se.Settings.Waveform.ShotChangesImportTimeCodeFormat = oldFormat;
        }
    }

    [Fact]
    public void FrameNumbers_BeyondInt32Milliseconds_KeepTheirTime()
    {
        Assert.Equal(2_400_000.02, ShotChangesViewModel.FrameToSeconds(60_000_000, 25, 0.02), 6);
    }

    [Fact]
    public void FrameImport_UsesCachedPresentationTimesWithOneTimelineOffset()
    {
        var times = new VariableFrameGrid([0, 0.0417, 0.125125, 0.167], 0.02);
        Assert.Equal(0.145125, ShotChangesViewModel.FrameToSeconds(2, 25, 0.02, times), 9);
        Assert.Equal(0.42, ShotChangesViewModel.FrameToSeconds(10, 25, 0.02, times), 9);
    }

    [AvaloniaFact]
    public async Task FrameImport_UsesTheActiveTimelineAndDoesNotRescaleExplicitTimes()
    {
        var previousFormat = Se.Settings.Waveform.ShotChangesImportTimeCodeFormat;
        try
        {
            var grid = new VariableFrameGrid([0, 0.0417, 0.125125, 0.1665], 0.02002, true);
            var vm = ShowWindow();
            vm.Initialize("", () => grid, smpte: true);
            vm.TimeCodeFrames = true;
            vm.ImportText = "0\n2";
            await vm.OkCommand.ExecuteAsync(null);
            Assert.Equal(0.02, vm.FfmpegLines[0].Seconds, 9);
            Assert.Equal(0.145, vm.FfmpegLines[1].Seconds, 9);

            var explicitTimes = ShowWindow();
            explicitTimes.Initialize("", () => grid, smpte: true);
            explicitTimes.TimeCodeSeconds = true;
            explicitTimes.ImportText = "0.145125";
            await explicitTimes.OkCommand.ExecuteAsync(null);
            Assert.Equal(0.145125, Assert.Single(explicitTimes.FfmpegLines).Seconds, 9);
        }
        finally
        {
            Se.Settings.Waveform.ShotChangesImportTimeCodeFormat = previousFormat;
        }
    }

    [Fact]
    public void ShotOffsets_CountActualFramesAcrossAHeldPicture()
    {
        var grid = new VariableFrameGrid([0, 0.0417, 0.125125, 1.1665], 0.02);
        Assert.True(ShotChangesHelper.TryGetOffsetFromCut(0.145125, 1187, 25, 2, out _, out var frames, grid));
        Assert.Equal(1, frames);
    }
}
