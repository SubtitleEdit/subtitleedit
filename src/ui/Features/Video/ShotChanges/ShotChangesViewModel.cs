using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using System.Xml;

namespace Nikse.SubtitleEdit.Features.Video.ShotChanges;

public partial class ShotChangesViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private ObservableCollection<TimeItem> _ffmpegLines;
    [ObservableProperty] private TimeItem? _selectedFfmpegLine;
    [ObservableProperty] private string? _importText;
    [ObservableProperty] private double _sensitivity;
    [ObservableProperty] private bool _timeCodeFrames;
    [ObservableProperty] private bool _timeCodeSeconds;
    [ObservableProperty] private bool _timeCodeMilliseconds;
    [ObservableProperty] private bool _timeCodeHhMmSsMs;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private bool _isGenerating;
    // Hold off system sleep while the job runs (#16183); the display may still turn off.
    private readonly SleepInhibitorScope _sleepInhibitor = new(Se.Language.General.GenerateImportShotChanges);


    public Window? Window { get; set; }
    public double LastSeconds { get; private set; }
    public bool OkPressed { get; private set; }
    private StringBuilder Log { get; set; } = new StringBuilder();
    public TableView FfmpegLinesGrid { get; set; }

    private string _videoFileName = string.Empty;
    private double _timelineOffsetSeconds;
    private Func<VariableFrameGrid?>? _getGrid;
    private bool _smpte;
    private Process? _ffmpegProcess;
    private FfmpegProgressTracker? _progressTracker;
    private readonly System.Timers.Timer _timerGenerate;
    private bool _doAbort;
    private Task _videoInfoReady = Task.CompletedTask;
    private bool _closed;
    private Lock TimeCodesLock = new Lock();
    private TimeCode? _duration;
    private double _frameRate;
    private static readonly char[] SplitChars = { ':', '.', ',' };

    public ShotChangesViewModel()
    {
        FfmpegLines = new ObservableCollection<TimeItem>();
        FfmpegLinesGrid = new TableView();
        ProgressText = string.Empty;
        TimeCodeSeconds = true;
        var fps = Se.Settings.General.CurrentFrameRate;
        _frameRate = fps >= 1 ? fps : 23.976;
        LoadSettings();

        _timerGenerate = new();
        _timerGenerate.Elapsed += TimerGenerateElapsed;
        _timerGenerate.Interval = 100;
    }

    private void LoadSettings()
    {
        Sensitivity = Se.Settings.Waveform.ShotChangesSensitivity;

        var timeCodeFormat = Se.Settings.Waveform.ShotChangesImportTimeCodeFormat;
        TimeCodeFrames = timeCodeFormat == "Frames";
        TimeCodeHhMmSsMs = timeCodeFormat == "HH:MM:SS.FFF";
        TimeCodeMilliseconds = timeCodeFormat == "Milliseconds";
        TimeCodeSeconds = !TimeCodeFrames && !TimeCodeHhMmSsMs && !TimeCodeMilliseconds;
    }

    private void SaveSettings()
    {
        Se.Settings.Waveform.ShotChangesSensitivity = Math.Round(Sensitivity, 2);

        var timeCodeFormat = "Seconds";
        if (TimeCodeFrames)
        {
            timeCodeFormat = "Frames";
        }
        else if (TimeCodeHhMmSsMs)
        {
            timeCodeFormat = "HH:MM:SS.FFF";
        }
        else if (TimeCodeMilliseconds)
        {
            timeCodeFormat = "Milliseconds";
        }
        Se.Settings.Waveform.ShotChangesImportTimeCodeFormat = timeCodeFormat;

        Se.SaveSettings();
    }

    private void TimerGenerateElapsed(object? sender, ElapsedEventArgs e)
    {
        if (_ffmpegProcess == null)
        {
            return;
        }

        if (_doAbort)
        {
            _timerGenerate.Stop();
#pragma warning disable CA1416
            _ffmpegProcess.Kill(true);
#pragma warning restore CA1416

            IsGenerating = false;
            _doAbort = false;
            return;
        }

        if (!_ffmpegProcess.HasExited)
        {
            return;
        }

        _timerGenerate.Stop();
        if (FfmpegLines.Count > 0)
        {
            Dispatcher.UIThread.Post(() => OkCommand.Execute(null));
            return;
        }

        // ffmpeg found nothing. Without clearing this the OK, Generate and sensitivity controls
        // stay disabled for good, and Cancel only sets _doAbort for a timer that no longer runs.
        Dispatcher.UIThread.Post(() =>
        {
            IsGenerating = false;
            ProgressValue = 0;
            ProgressText = string.Empty;
        });
    }

    [RelayCommand]
    private void GenerateShotChangesFfmpeg()
    {
        Dispatcher.UIThread.Invoke(() =>
        {
            FfmpegLines.Clear();
        });

        IsGenerating = true;

        // Tick snapping leaves float noise (0.30000000000000004); ffmpeg gets the two decimals the label shows.
        var threshold = Math.Round(Sensitivity, 2).ToString(CultureInfo.InvariantCulture);
        var argumentsFormat = Se.Settings.Video.ShowChangesFFmpegArguments;
        var arguments = string.Format(argumentsFormat, _videoFileName, threshold);

        // ffmpeg's "pts_time" counts from the file's start time, the player may not (#16966).
        _timelineOffsetSeconds = WaveFileExtractor.GetTimelineOffsetMilliseconds(_videoFileName) / 1000.0;

        // Detected-scene-change times only tick forward when a cut is found, so in long cut-less
        // stretches the progress bar used to freeze. Ask ffmpeg for machine-readable progress on
        // stdout instead and drive a smooth percentage from "out_time_us" vs. the video duration.
        _progressTracker = null;
        if (_duration is { TotalSeconds: > 0 })
        {
            _progressTracker = new FfmpegProgressTracker(_duration.TotalSeconds);
            arguments = FfmpegProgressTracker.ProgressArguments + " " + arguments;
        }

        ProgressValue = 0;
        ProgressText = Se.Language.General.StartingDotDotDot;
        var timestamps = new ShowInfoTimeParser();
        _ffmpegProcess = FfmpegGenerator.GetProcess(arguments, (_, line) => OutputHandler(timestamps, line));
#pragma warning disable CA1416 // Validate platform compatibility
        _ffmpegProcess.Start();
#pragma warning restore CA1416 // Validate platform compatibility
        _ffmpegProcess.BeginOutputReadLine();
        _ffmpegProcess.BeginErrorReadLine();

        _timerGenerate.Start();
    }

    private void OutputHandler(ShowInfoTimeParser timestamps, DataReceivedEventArgs outLine)
    {
        if (string.IsNullOrWhiteSpace(outLine.Data))
        {
            return;
        }

        var tracker = _progressTracker;
        if (tracker != null)
        {
            if (tracker.TryGetNewPercent(outLine.Data, out var percent))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (IsGenerating)
                    {
                        ProgressValue = percent;
                        ProgressText = $"{percent}%";
                    }
                });
                return;
            }

            if (FfmpegProgressTracker.IsProgressLine(outLine.Data))
            {
                return;
            }
        }

        Log.AppendLine(outLine.Data);
        if (timestamps.TryRead(outLine.Data, out var seconds) && seconds > 0.2)
        {
            lock (TimeCodesLock)
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var item = MakeItem((seconds + _timelineOffsetSeconds) / (_smpte ? SmpteTiming.Factor : 1));
                    FfmpegLines.Add(item);
                    FfmpegLinesGrid.ScrollIntoView(item);

                    // Fallback only: with the progress tracker active, "out_time_us" drives a
                    // smooth percentage; detected-cut times would make it jump around.
                    if (tracker == null && _duration != null)
                    {
                        var pct = seconds / _duration.TotalSeconds * 100;
                        ProgressValue = pct;
                        ProgressText = $"{pct:0}%";
                    }
                });
            }
            LastSeconds = seconds;
        }
    }

    [RelayCommand]
    private async Task ImportFromTextFile()
    {
        var fileName = await PickOpenFile();
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        await LoadTextFile(fileName);
    }

    [RelayCommand]
    private async Task Ok()
    {
        // Only frame numbers are relative to the first video frame. Explicit timestamps
        // already use the player timeline. A fast import can finish before ffmpeg probes it.
        var grid = _getGrid?.Invoke();
        if (TimeCodeFrames && !string.IsNullOrWhiteSpace(ImportText))
        {
            await _videoInfoReady;
            grid = _getGrid?.Invoke();
            if (!_closed && grid == null && Se.Settings.BeautifyTimeCodes.ExtractExactTimeCodes && _duration is { TotalSeconds: > 0 })
            {
                var times = await Task.Run(() => TimeCodesHelper.LoadUsable(_videoFileName, _duration.TotalSeconds));
                if (times.Count > 1)
                {
                    grid = new VariableFrameGrid(times, _timelineOffsetSeconds, _smpte, _duration.TotalSeconds);
                }
            }
        }

        if (_closed)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(ImportText))
        {
            FfmpegLines.Clear();
            var lines = ImportText.SplitToLines().Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            foreach (var line in lines)
            {
                var s = line;
                if (TimeCodeHhMmSsMs)
                {
                    var seconds = GetSecondsFromHhMmSsMs(s);
                    if (seconds != null)
                    {
                        FfmpegLines.Add(MakeItem((double)seconds, grid));
                    }
                    continue;
                }

                // Parse the comma-normalized copy, not the raw line: a list written with decimal
                // commas ("1,5") otherwise failed to parse and every line was silently dropped.
                s = s.Replace(",", ".");
                if (double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d))
                {
                    if (TimeCodeFrames)
                    {
                        FfmpegLines.Add(MakeItem(FrameToSeconds(d, _frameRate, _timelineOffsetSeconds, grid, _smpte), grid));
                    }
                    else if (TimeCodeSeconds)
                    {
                        FfmpegLines.Add(MakeItem(d, grid));
                    }
                    else if (TimeCodeMilliseconds)
                    {
                        FfmpegLines.Add(MakeItem(d / TimeCode.BaseUnit, grid));
                    }
                }
            }
        }

        SaveSettings();
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        if (IsGenerating)
        {
            _doAbort = true;
            return;
        }

        Window?.Close();
    }

    partial void OnIsGeneratingChanged(bool value) => _sleepInhibitor.SetActive(value);

    public void OnClosingCleanup()
    {
        _closed = true;
        _timerGenerate.StopAndDispose(TimerGenerateElapsed);
        _sleepInhibitor.Dispose();

        // Closed with X or Escape while generating: nothing is left to stop ffmpeg.
        try
        {
            if (_ffmpegProcess is { HasExited: false })
            {
#pragma warning disable CA1416
                _ffmpegProcess.Kill(true);
#pragma warning restore CA1416
            }
        }
        catch
        {
            // best effort - already gone
        }
    }

    /// <summary>
    /// Parse string (HH:MM:SS.ms) to seconds.
    /// </summary>
    private static double? GetSecondsFromHhMmSsMs(string line)
    {
        char[] splitChars = { ':', '.', ',' };

        string[] timeParts = line.Split(splitChars, StringSplitOptions.RemoveEmptyEntries);
        try
        {
            if (timeParts.Length == 2)
            {
                return new TimeSpan(0, 0, 0, Convert.ToInt32(timeParts[0]), Convert.ToInt32(timeParts[1])).TotalSeconds;
            }
            else if (timeParts.Length == 3)
            {
                return new TimeSpan(0, 0, Convert.ToInt32(timeParts[0]), Convert.ToInt32(timeParts[1]), Convert.ToInt32(timeParts[2])).TotalSeconds;
            }
            else if (timeParts.Length == 4)
            {
                return new TimeSpan(0, Convert.ToInt32(timeParts[0]), Convert.ToInt32(timeParts[1]), Convert.ToInt32(timeParts[2]), Convert.ToInt32(timeParts[3])).TotalSeconds;
            }
        }
        catch
        {
            // ignored
        }

        return null;
    }

    internal async Task LoadTextFile(string fileName)
    {
        try
        {
            var res = LoadFromMatroskaChapterFile(fileName);
            if (!string.IsNullOrEmpty(res))
            {
                ImportText = res;
                TimeCodeHhMmSsMs = true;
                return;
            }

            res = LoadFromEZTitlesShotchangesFile(fileName);
            if (!string.IsNullOrEmpty(res))
            {
                ImportText = res;
                TimeCodeFrames = true;
                return;
            }

            res = LoadFromJsonShotChangesFile(fileName);
            if (!string.IsNullOrEmpty(res))
            {
                ImportText = res;
                TimeCodeSeconds = true;
                return;
            }

            res = LoadFromJsonShotChangesFile2(fileName);
            if (!string.IsNullOrEmpty(res))
            {
                ImportText = res;
                TimeCodeSeconds = true;
                return;
            }

            var encoding = LanguageAutoDetect.GetEncodingFromFile(fileName);
            var s = (await System.IO.File.ReadAllTextAsync(fileName, encoding)).Trim();
            if (s.Contains('.'))
            {
                TimeCodeSeconds = true;
            }

            if (s.Contains('.') && s.Contains(':'))
            {
                TimeCodeHhMmSsMs = true;
            }

            if (!s.Contains(Environment.NewLine) && s.Contains(';'))
            {
                var sb = new StringBuilder();
                foreach (var line in s.Split(';'))
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        sb.AppendLine(line.Trim());
                    }
                }
                ImportText = sb.ToString();
            }
            else
            {
                ImportText = s;
            }
        }
        catch (Exception ex)
        {
            await MessageBox.Show(Window!, Se.Language.General.Error, ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string? LoadFromMatroskaChapterFile(string fileName)
    {
        try
        {
            var x = new XmlDocument();
            x.Load(fileName);
            var xmlNodeList = x.SelectNodes("//ChapterAtom");
            var sb = new StringBuilder();
            if (xmlNodeList != null)
            {
                foreach (XmlNode chapter in xmlNodeList)
                {
                    var start = chapter.SelectSingleNode("ChapterTimeStart");
                    string[] timeParts = start?.InnerText?.Split(SplitChars, StringSplitOptions.RemoveEmptyEntries) ?? [];
                    if (timeParts?.Length == 4)
                    {
                        if (timeParts[3].Length > 3)
                        {
                            timeParts[3] = timeParts[3].Substring(0, 3);
                        }

                        var ts = new TimeSpan(0, Convert.ToInt32(timeParts[0]), Convert.ToInt32(timeParts[1]), Convert.ToInt32(timeParts[2]), Convert.ToInt32(timeParts[3]));

                        // HH:MM:SS,FFF - the caller selects the "hours:minutes:seconds:milliseconds"
                        // parser, so the last field must be milliseconds. ToShortStringHHMMSSFF()
                        // wrote FRAMES there, and frame 12 was then read back as 12 ms.
                        sb.AppendLine(new TimeCode(ts).ToString());
                    }
                }
            }
            return sb.ToString();
        }
        catch
        {
            return null;
        }
    }

    private string? LoadFromEZTitlesShotchangesFile(string fileName)
    {
        try
        {
            var x = new XmlDocument();
            x.Load(fileName);
            var xmlNodeList = x.SelectNodes("/shotchanges/shotchanges_list/shotchange");
            var sb = new StringBuilder();
            if (xmlNodeList != null)
            {
                foreach (XmlNode shotChange in xmlNodeList)
                {
                    if (shotChange.Attributes != null)
                    {
                        sb.AppendLine(shotChange.Attributes["frame"]?.InnerText);
                    }
                }
            }

            return sb.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string? LoadFromJsonShotChangesFile(string fileName)
    {
        try
        {
            var text = FileUtil.ReadAllTextShared(fileName, Encoding.UTF8);
            var list = new List<double>();
            foreach (var line in text.Split(','))
            {
                var s = line.Trim() + "}";
                var start = Json.ReadTag(s, "frame_time");
                if (start != null)
                {
                    if (double.TryParse(start, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var startSeconds))
                    {
                        list.Add(startSeconds * 1000.0);
                    }
                }
            }

            // Plain seconds: the caller selects the "seconds" parser, which cannot read a
            // HH:MM:SS:FF string at all - every line was dropped and the import came back empty.
            var sb = new StringBuilder();
            foreach (var ms in list.OrderBy(p => p))
            {
                sb.AppendLine((ms / TimeCode.BaseUnit).ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string? LoadFromJsonShotChangesFile2(string fileName)
    {
        try
        {
            var text = FileUtil.ReadAllTextShared(fileName, Encoding.UTF8);
            var list = new List<double>();
            var parser = new SeJsonParser();
            var arr = parser.GetArrayElementsByName(text, "shotchanges");

            foreach (var line in arr)
            {
                if (double.TryParse(line, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var startSeconds))
                {
                    list.Add(startSeconds);
                }
            }

            var sb = new StringBuilder();
            foreach (var seconds in list.OrderBy(p => p))
            {
                sb.AppendLine(seconds.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }
        catch
        {
            return null;
        }
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/shot-changes");

    private TimeItem MakeItem(double seconds, VariableFrameGrid? grid = null)
    {
        var item = new TimeItem(seconds, FfmpegLines.Count);
        if (Se.Settings.General.UseFrameNumbers)
        {
            item.TimeText = FrameNumbers.Format(seconds * 1000, grid ?? _getGrid?.Invoke());
        }

        return item;
    }

    internal static double FrameToSeconds(double frame, double frameRate, double offsetSeconds, VariableFrameGrid? grid = null, bool smpte = false)
    {
        if (grid != null && frame >= 0 && frame < grid.Count && frame == Math.Truncate(frame))
        {
            return grid.At((int)frame);
        }

        // Keep milliseconds as a double. Long timelines can exceed Int32.MaxValue ms.
        var scale = smpte ? SmpteTiming.Factor : 1;
        var frameMs = TimeCode.BaseUnit / (SubtitleFormat.GetFrameForCalculation(frameRate) * scale);
        return Math.Round(frame * frameMs, MidpointRounding.AwayFromZero) / TimeCode.BaseUnit + offsetSeconds / scale;
    }

    internal void Initialize(string videoFileName, Func<VariableFrameGrid?>? getGrid = null, bool smpte = false)
    {
        _getGrid = getGrid;
        _smpte = smpte;
        _videoFileName = videoFileName;
        _videoInfoReady = string.IsNullOrEmpty(videoFileName) ? Task.CompletedTask : LoadVideoInfoAsync(videoFileName);
    }

    private async Task LoadVideoInfoAsync(string videoFileName)
    {
        try
        {
            var (info, offsetMs) = await Task.Run(() =>
                (FfmpegMediaInfo2.Parse(videoFileName), WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName)));
            _duration = info.Duration;
            _timelineOffsetSeconds = offsetMs / TimeCode.BaseUnit;
            if (info.FramesRate >= 1)
            {
                _frameRate = (double)info.FramesRate;
            }
        }
        catch (Win32Exception)
        {
            // ffmpeg could not start. Frame lists can still use the project rate.
        }
    }

    public async Task<string> PickOpenFile()
    {
        var topLevel = TopLevel.GetTopLevel(Window)!;

        var fileTypes = new List<FilePickerFileType>();
        fileTypes.Add(new FilePickerFileType(Se.Language.General.TextFiles)
        {
            Patterns = new List<string> { "*.txt", "*.shotchanges", "*.xml", "*.json", "*.dat" },
        });
        fileTypes.Add(new FilePickerFileType(Se.Language.General.AllFiles)
        {
            Patterns = new List<string> { "*.*" },
        });

        var files = await NativePickers.OpenFilePickerAsync(topLevel, new FilePickerOpenOptions
        {
            Title = Se.Language.Video.ShotChanges.OpenShotChangesFile,
            AllowMultiple = false,
            FileTypeFilter = fileTypes,
        });

        if (files.Count >= 1)
        {
            return files[0].Path.LocalPath;
        }

        return string.Empty;
    }
}