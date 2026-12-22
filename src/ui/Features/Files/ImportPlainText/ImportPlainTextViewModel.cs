using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Files.ImportPlainText.ForcedAlignerSetup;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Timers;

namespace Nikse.SubtitleEdit.Features.Files.ImportPlainText;

public partial class ImportPlainTextViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private ObservableCollection<SubtitleLineViewModel> _subtitles;
    [ObservableProperty] private SubtitleLineViewModel? _selectedSubtitle;
    [ObservableProperty] private ObservableCollection<DisplayFile> _files;
    [ObservableProperty] private DisplayFile? _selectedFile;
    [ObservableProperty] private ObservableCollection<string> _splitAtOptions;
    [ObservableProperty] private string _selectedSplitAtOption;
    [ObservableProperty] private bool _isImportFilesVisible;
    [ObservableProperty] private int _minGapMs;
    [ObservableProperty] private bool _useFixedDuration;
    [ObservableProperty] private int _fixedDurationMs;
    [ObservableProperty] private string _plainText;
    [ObservableProperty] private bool _isAligning;
    [ObservableProperty] private string _alignProgress;
    [ObservableProperty] private double _alignPercent;
    [ObservableProperty] private bool _canAppendToCurrentSubtitle;
    [ObservableProperty] private bool _appendToCurrentSubtitle;

    public Window? Window { get; internal set; }
    public bool OkPressed { get; private set; }

    private string _videoFileName = string.Empty;
    private TimeSpan _appendStartTime;
    private readonly IFileHelper _fileHelper;
    private readonly IWindowService _windowService;
    private static readonly string[] TextFileExtensions = { ".txt", ".rtf" };

    // What Se.Settings.Tools.ImportTextSplitting stores - a stable token per SplitAtOptions entry,
    // in the same order, so the remembered choice does not depend on the UI language.
    private static readonly string[] SplitAtOptionKeys = { "auto", "blankLines", "oneLineIsOneSubtitle", "twoLinesAreOneSubtitle" };
    private static readonly List<string> TextFilePatterns = TextFileExtensions.Select(e => "*" + e).ToList();
    private bool _dirty;
    // Bumped on every change; a preview run only clears _dirty (and releases waiters) when no
    // change came in while it was computing, so that change is not lost.
    private int _dirtyVersion;
    private TaskCompletionSource? _previewFlushed;
    private readonly System.Threading.Lock _previewFlushLock = new();
    private readonly System.Timers.Timer _timerUpdatePreview;

    public ImportPlainTextViewModel(IFileHelper fileHelper, IWindowService windowService)
    {
        _fileHelper = fileHelper;
        _windowService = windowService;
        Subtitles = new ObservableCollection<SubtitleLineViewModel>();
        Files = new ObservableCollection<DisplayFile>();
        SplitAtOptions = new ObservableCollection<string>
        {
            Se.Language.General.Auto,
            Se.Language.General.BlankLines,
            Se.Language.File.Import.OneLineIsOneSubtitle,
            Se.Language.File.Import.TwoLinesAreOneSubtitle,
        };
        var splitIndex = Array.IndexOf(SplitAtOptionKeys, Se.Settings.Tools.ImportTextSplitting);
        SelectedSplitAtOption = SplitAtOptions[splitIndex > 0 && splitIndex < SplitAtOptions.Count ? splitIndex : 0];
        PlainText = string.Empty;
        MinGapMs = Se.Settings.General.MinimumBetweenLines.GetMilliseconds();
        AlignProgress = string.Empty;
        UseFixedDuration = !Se.Settings.Tools.ImportTextDurationAuto;
        FixedDurationMs = Se.Settings.Tools.ImportTextFixedDuration > 0
            ? Se.Settings.Tools.ImportTextFixedDuration
            : (int)Math.Round(Se.Settings.Tools.AdjustDurations.AdjustDurationFixed * 1000.0, MidpointRounding.AwayFromZero);

        _timerUpdatePreview = new Timer();
        _timerUpdatePreview.Interval = 250;
        _timerUpdatePreview.Elapsed += TimerUpdatePreviewElapsed;
        _timerUpdatePreview.Start();
    }

    // The preview (and what OK imports) is timed with these, so a change must rebuild it.
    partial void OnUseFixedDurationChanged(bool value) => MarkDirty();

    partial void OnFixedDurationMsChanged(int value) => MarkDirty();

    // Appending times the calculated lines after the existing ones, so the preview shows where they land.
    partial void OnAppendToCurrentSubtitleChanged(bool value) => MarkDirty();

    private void MarkDirty()
    {
        lock (_previewFlushLock)
        {
            _dirty = true;
            // Waiters keep waiting: a run that started before this change will not release
            // them (see TimerUpdatePreviewElapsed), only the run that includes it.
            _dirtyVersion++;
        }
    }

    private Task EnsurePreviewFlushedAsync()
    {
        lock (_previewFlushLock)
        {
            if (!_dirty)
            {
                return Task.CompletedTask;
            }

            _previewFlushed ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return _previewFlushed.Task;
        }
    }

    private void TimerUpdatePreviewElapsed(object? sender, ElapsedEventArgs e)
    {
        if (_dirty)
        {
            int version;
            lock (_previewFlushLock)
            {
                version = _dirtyVersion;
            }

            var subtitles = new List<SubtitleLineViewModel>();
            if (IsImportFilesVisible)
            {
                subtitles = UpdatePreviewFiles(Files.ToList());
            }
            else
            {
                subtitles = UpdatePreviewText(SelectedSplitAtOption, PlainText);
            }

            if (!HasTimeCodes(subtitles))
            {
                if (UseFixedDuration)
                {
                    subtitles = TimeCodeCalculator.CalculateFixedTimeCodes(subtitles, FixedDurationMs, MinGapMs);
                }
                else
                {
                    subtitles = TimeCodeCalculator.CalculateTimeCodes(
                        subtitles,
                        Se.Settings.General.SubtitleOptimalCharactersPerSeconds,
                        Se.Settings.General.SubtitleMaximumCharactersPerSeconds,
                        MinGapMs,
                        Se.Settings.General.SubtitleMinimumDisplayMilliseconds,
                        Se.Settings.General.SubtitleMaximumDisplayMilliseconds);
                }

                if (AppendToCurrentSubtitle)
                {
                    ShiftToStart(subtitles, _appendStartTime);
                }
            }

            Dispatcher.UIThread.Post(() =>
            {
                TaskCompletionSource? toSignal;
                lock (_previewFlushLock)
                {
                    // A change made while this run was computing keeps the preview dirty: the
                    // next tick rebuilds it, and OK / alignment wait for that one. The stale
                    // lines are dropped so they cannot overwrite a newer preview.
                    if (_dirtyVersion != version)
                    {
                        return;
                    }

                    _dirty = false;
                    toSignal = _previewFlushed;
                    _previewFlushed = null;
                }

                Subtitles.Clear();
                for (int i = 0; i < subtitles.Count; i++)
                {
                    var subtitle = subtitles[i];
                    subtitle.Number = i + 1;
                    Subtitles.Add(subtitle);
                }

                toSignal?.TrySetResult();
            });
        }
    }

    /// <summary>
    /// Moves calculated lines (timed from zero) so the first one starts at <paramref name="start"/>,
    /// for appending a transcript after the lines already done (#17333).
    /// </summary>
    internal static void ShiftToStart(List<SubtitleLineViewModel> subtitles, TimeSpan start)
    {
        if (subtitles.Count == 0)
        {
            return;
        }

        var offset = start - subtitles[0].StartTime;
        foreach (var subtitle in subtitles)
        {
            subtitle.EndTime += offset;
            subtitle.StartTime += offset;
        }
    }

    private static bool HasTimeCodes(List<SubtitleLineViewModel> subtitles)
    {
        return subtitles.Any(s => s.StartTime != TimeSpan.Zero || s.EndTime != TimeSpan.Zero);
    }

    private static List<SubtitleLineViewModel> UpdatePreviewFiles(List<DisplayFile> list)
    {
        var subtitles = new List<SubtitleLineViewModel>();

        foreach (var file in list)
        {
            try
            {
                var text = File.ReadAllText(file.FullPath);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    var (start, end) = file.GetTimeCodes();
                    subtitles.Add(new SubtitleLineViewModel
                    {
                        Text = text.Trim(),
                        StartTime = start,
                        EndTime = end,
                    });
                }
            }
            catch
            {
                // ignore
            }
        }

        return subtitles;
    }

    private static List<SubtitleLineViewModel> UpdatePreviewText(string splitAtOption, string plainText)
    {
        var subtitles = new List<SubtitleLineViewModel>();

        if (splitAtOption == Se.Language.General.Auto)
        {
            return PlainTextSplitter.AutomaticSplit(plainText, Se.Settings.General.MaxNumberOfLines, Se.Settings.General.SubtitleLineMaximumLength);
        }
        else if (splitAtOption == Se.Language.General.BlankLines)
        {
            var blocks = plainText.SplitToLines();
            var sb = new System.Text.StringBuilder();
            foreach (var block in blocks)
            {
                if (string.IsNullOrWhiteSpace(block))
                {
                    if (sb.Length > 0)
                    {
                        subtitles.Add(new SubtitleLineViewModel { Text = sb.ToString().TrimEnd() });
                        sb.Clear();
                    }
                }
                else
                {
                    sb.AppendLine(block.Trim());
                }
            }

            if (sb.Length > 0)
            {
                subtitles.Add(new SubtitleLineViewModel { Text = sb.ToString().TrimEnd() });
                sb.Clear();
            }
        }
        else if (splitAtOption == Se.Language.File.Import.OneLineIsOneSubtitle)
        {
            var lines = plainText.SplitToLines();
            foreach (var line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    subtitles.Add(new SubtitleLineViewModel { Text = line.Trim() });
                }
            }
        }
        else if (splitAtOption == Se.Language.File.Import.TwoLinesAreOneSubtitle)
        {
            var lines = plainText.SplitToLines().Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            for (int i = 0; i < lines.Count; i += 2)
            {
                var text = lines[i].Trim();
                if (i + 1 < lines.Count)
                {
                    text += Environment.NewLine + lines[i + 1].Trim();
                }
                if (!string.IsNullOrWhiteSpace(text))
                {
                    subtitles.Add(new SubtitleLineViewModel { Text = text });
                }
            }
        }

        return subtitles;
    }

    [RelayCommand]
    private async Task Ok()
    {
        if (IsAligning)
        {
            return;
        }

        // OK imports the preview lines. A setting changed just before (e.g. "Append to current
        // subtitle", which moves the lines after the existing ones) is only in them once the
        // preview timer has run - without this wait the lines came in timed from 0:00.
        await EnsurePreviewFlushedAsync();

        // Remember what was picked - reopening the dialog used to come back at "Auto" and the
        // global default duration every time, while Settings.json carried a dozen SE4-shaped
        // import keys that nothing read.
        var splitIndex = SplitAtOptions.IndexOf(SelectedSplitAtOption);
        Se.Settings.Tools.ImportTextSplitting = splitIndex >= 0 && splitIndex < SplitAtOptionKeys.Length
            ? SplitAtOptionKeys[splitIndex]
            : SplitAtOptionKeys[0];
        Se.Settings.Tools.ImportTextDurationAuto = !UseFixedDuration;
        Se.Settings.Tools.ImportTextFixedDuration = FixedDurationMs;
        Se.SaveSettings();

        OkPressed = true;
        Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        // Cancel stops a running alignment first - the lines keep the times they had.
        if (IsAligning)
        {
            _alignCancellation?.Cancel();
            return;
        }

        Close();
    }

    [RelayCommand]
    private async Task AlignScriptWithTimestampsFromWhisper()
    {
        if (Window == null)
        {
            return;
        }

        // Wait for any pending preview update to finish populating Subtitles. Deterministic
        // (no fixed Task.Delay) — the preview timer signals via _previewFlushed when done.
        await EnsurePreviewFlushedAsync();

        if (Subtitles.Count == 0)
        {
            return;
        }

        if (string.IsNullOrEmpty(_videoFileName) || !File.Exists(_videoFileName))
        {
            var picked = await _fileHelper.PickOpenVideoFile(Window, "Open video file for transcription", lastOpenedFilePath: _videoFileName);
            if (string.IsNullOrEmpty(picked))
            {
                return;
            }

            _videoFileName = picked;
        }

        var whisperVm = await _windowService.ShowDialogAsync<SpeechToTextWindow, SpeechToTextViewModel>(
            Window,
            viewModel => { viewModel.Initialize(_videoFileName, -1); });

        if (!whisperVm.OkPressed || whisperVm.TranscribedSubtitle.Paragraphs.Count == 0)
        {
            return;
        }

        var result = ScriptSyncService.SyncScript(Subtitles.ToList(), whisperVm.TranscribedSubtitle, MinGapMs);

        // If more than a quarter of the script couldn't be matched to the transcription,
        // it's likely the transcription is for the wrong audio / language / model. Tell
        // the user so they don't silently end up with bad time codes.
        if (result.TotalLines > 0 && result.UnmatchedLines > result.TotalLines / 4)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Warning,
                $"Alignment matched {result.MatchedLines} of {result.TotalLines} lines. "
                + $"{result.UnmatchedLines} line(s) had no match in the transcription and were timed by "
                + "interpolating between their neighbours, so their time codes are approximate. "
                + "If the audio language or content doesn't match the script, the transcription may be off.",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }


    /// <summary>
    /// Aligns the script against the video's audio with a CTC forced aligner instead of a
    /// transcription. The audio is aligned in bounded windows so length is not a limit -
    /// the aligner allocates its encoder activations up front and cannot take a two hour
    /// file in one pass.
    /// </summary>
    [RelayCommand]
    private async Task AlignScriptWithForcedAligner()
    {
        if (Window == null)
        {
            return;
        }

        await EnsurePreviewFlushedAsync();

        if (Subtitles.Count == 0)
        {
            return;
        }

        if (string.IsNullOrEmpty(_videoFileName) || !File.Exists(_videoFileName))
        {
            var picked = await _fileHelper.PickOpenVideoFile(Window, "Open video file to align against", lastOpenedFilePath: _videoFileName);
            if (string.IsNullOrEmpty(picked))
            {
                return;
            }

            _videoFileName = picked;
        }

        // Let the user pick the aligner (and install or update the engine) rather than
        // silently using whatever speech-to-text happens to be configured with.
        var setupVm = await _windowService.ShowDialogAsync<ForcedAlignerSetupWindow, ForcedAlignerSetupViewModel>(
            Window, viewModel => viewModel.Initialize());

        if (!setupVm.OkPressed)
        {
            return;
        }

        await RunForcedAlignerAsync(setupVm.ExecutablePath, setupVm.AlignerModelPath, setupVm.EndsFromIsolatedSpeech);
    }

    /// <summary>
    /// Separates the speech from the extracted audio and measures how loud it is over time, for
    /// the end times. Not having it is not an error - the alignment then ends lines by reading
    /// time, exactly as it does with the option off.
    /// </summary>
    private Process? _isolateSpeechProcess;
    private volatile bool _windowClosing;
    private System.Threading.CancellationTokenSource? _alignCancellation;

    private async Task<SpeechEnvelope?> IsolateSpeechEnvelopeAsync(string executable, string audioFileName, string workFolder, System.Threading.CancellationToken cancellationToken)
    {
        try
        {
            var modelFileName = new CrispAsrParakeet().GetModelForCmdLine(SpeechIsolationModel.FileName);
            var arguments = SpeechIsolationModel.BuildSeparateArguments(modelFileName, audioFileName, workFolder);
            Se.WriteToolsLog($"{executable} {arguments}");

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(executable, arguments)
                {
                    WorkingDirectory = Path.GetDirectoryName(executable) ?? string.Empty,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                }
            };

            // The separator's per-chunk lines are its only progress (#15176) - the GPU path
            // prints none, so the elapsed time stays as the one thing always shown.
            var progress = new SpeechIsolationProgress(SpeechIsolationProgress.GetChunkCountFromWaveFile(audioFileName));
            DataReceivedEventHandler onLine = (_, args) => progress.TryUpdate(args.Data);
            process.OutputDataReceived += onLine;
            process.ErrorDataReceived += onLine;

#pragma warning disable CA1416
            process.Start();
#pragma warning restore CA1416
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _isolateSpeechProcess = process;

            var stopwatch = Stopwatch.StartNew();
            while (!process.HasExited)
            {
                if (cancellationToken.IsCancellationRequested)
                {
#pragma warning disable CA1416
                    process.Kill(true);
#pragma warning restore CA1416
                    await process.WaitForExitAsync();
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var elapsed = new TimeCode(stopwatch.ElapsedMilliseconds).ToShortDisplayString();
                AlignProgress = string.Format(
                    Se.Language.File.Import.ForcedAlignerIsolatingSpeech,
                    progress.Percent is { } percent ? $"{elapsed} - {percent}%" : elapsed);
                await Task.Delay(250);
            }

            _isolateSpeechProcess = null;
            if (_windowClosing)
            {
                return null;
            }

            var stemFileName = SpeechIsolationModel.GetSpeechStemFileName(audioFileName, workFolder);
            if (process.ExitCode == 0 && File.Exists(stemFileName))
            {
                var envelope = await Task.Run(() => SpeechEnvelope.FromWaveFile(stemFileName));

                // Over a gigabyte for a feature film - not something to keep until the work
                // folder is removed at the end of the alignment.
                File.Delete(stemFileName);
                if (envelope != null)
                {
                    return envelope;
                }
            }

            Se.WriteToolsLog($"Forced aligner: speech isolation failed (exit code {process.ExitCode})", true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Forced aligner: speech isolation failed");
        }

        AlignProgress = Se.Language.File.Import.ForcedAlignerIsolatingSpeechFailed;
        await Task.Delay(1500);
        return null;
    }

    private async Task RunForcedAlignerAsync(string executable, string alignerPath, bool endsFromIsolatedSpeech)
    {
        var workFolder = Path.Combine(Path.GetTempPath(), "se-forced-align-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workFolder);
        var audioFileName = Path.Combine(workFolder, "audio.wav");
        _alignCancellation = new System.Threading.CancellationTokenSource();
        var cancellationToken = _alignCancellation.Token;

        try
        {
            IsAligning = true;
            AlignPercent = 0;
            AlignProgress = "Extracting audio...";

            if (!await ExtractAudioForAlignmentAsync(audioFileName, cancellationToken))
            {
                await MessageBox.Show(
                    Window!,
                    Se.Language.General.Error,
                    "Could not extract audio from the video file.",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            var totalSeconds = GetDurationInSeconds(audioFileName);
            if (totalSeconds <= 0)
            {
                await MessageBox.Show(
                    Window!,
                    Se.Language.General.Error,
                    "The extracted audio appears to be empty.",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            var lines = Subtitles.ToList();
            using var audio = new FfmpegWindowAudioSource(GetFfmpegPath(), audioFileName, totalSeconds, workFolder);
            var runner = new CrispAsrAlignOnlyRunner(executable, alignerPath, Se.WriteToolsLog);
            var speechEnvelope = endsFromIsolatedSpeech
                ? await IsolateSpeechEnvelopeAsync(executable, audioFileName, workFolder, cancellationToken)
                : null;
            var forcedAligner = new ForcedAligner(runner, audio, speechEnvelope: speechEnvelope, minGapMs: MinGapMs);

            var progress = new Progress<ForcedAligner.Progress>(p => Dispatcher.UIThread.Post(() =>
            {
                AlignProgress = string.Format(
                    Se.Language.File.Import.ForcedAlignerProgress,
                    p.WindowIndex, p.WindowCount, p.LinesAligned, p.LinesTotal);
                AlignPercent = p.Percent;
            }));

            var result = await forcedAligner.AlignAsync(lines, progress, cancellationToken);

            RefreshSubtitlesFrom(lines);

            if (result.EstimatedLines > 0)
            {
                await MessageBox.Show(
                    Window!,
                    Se.Language.General.Warning,
                    string.Format(Se.Language.File.Import.ForcedAlignerEstimatedXOfY, result.EstimatedLines, result.TotalLines),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user, or the window closed: the lines keep the times they had.
        }
        catch (ForcedAlignerException exception)
        {
            // Always kept: the engine's own output is what a bug report needs.
            Se.WriteToolsLog($"{exception.Message}{Environment.NewLine}{exception.Detail}", true);
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                exception.Message,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch (Exception exception)
        {
            // ffmpeg or the engine could not be started, a temp file could not be written...
            Se.LogError(exception, "Forced aligner failed");
            if (!_windowClosing)
            {
                await MessageBox.Show(
                    Window!,
                    Se.Language.General.Error,
                    exception.Message,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
        finally
        {
            IsAligning = false;
            _alignCancellation?.Dispose();
            _alignCancellation = null;
            AlignProgress = string.Empty;
            AlignPercent = 0;
            TryDeleteFolder(workFolder);
        }
    }

    private void RefreshSubtitlesFrom(List<SubtitleLineViewModel> lines)
    {
        // The aligner mutates the same view model instances the grid is bound to, but the
        // grid does not observe TimeSpan changes, so re-seat them to force a redraw.
        Subtitles.Clear();
        for (var i = 0; i < lines.Count; i++)
        {
            lines[i].Number = i + 1;
            Subtitles.Add(lines[i]);
        }
    }

    private async Task<bool> ExtractAudioForAlignmentAsync(string audioFileName, System.Threading.CancellationToken cancellationToken)
    {
        // 16 kHz mono PCM - what every CTC aligner expects. "aresample=async=1:first_pts=0" keeps
        // gaps in the audio timestamps as silence, or the aligned times after a gap come out early (#15385).
        // The pad puts the audio on the player's timeline, where the subtitle times are (#16966).
        var pad = Nikse.SubtitleEdit.Logic.Media.WaveFileExtractor.GetTimelinePadFilter(_videoFileName);
        var arguments =
            $"-hide_banner -nostats -loglevel error -y -i \"{_videoFileName}\" -vn -af \"aresample=async=1:first_pts=0{pad}\" -ar 16000 -ac 1 -acodec pcm_s16le \"{audioFileName}\"";

        using var process = new System.Diagnostics.Process
        {
            StartInfo = new System.Diagnostics.ProcessStartInfo(GetFfmpegPath(), arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            },
        };

        process.Start();

        // Read, not just redirected: a full pipe would stall ffmpeg and with it this dialog.
        var stdErr = process.StandardError.ReadToEndAsync();
        var stdOut = process.StandardOutput.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(true);
                await process.WaitForExitAsync();
            }
            catch
            {
                // already gone
            }

            throw;
        }

        await Task.WhenAll(stdErr, stdOut);
        return process.ExitCode == 0 && File.Exists(audioFileName);
    }

    private static double GetDurationInSeconds(string audioFileName)
    {
        try
        {
            var info = FfmpegMediaInfo2.Parse(audioFileName);
            if (info.Duration != null && info.Duration.TotalSeconds > 0)
            {
                return info.Duration.TotalSeconds;
            }
        }
        catch
        {
            // Fall through to the size-based estimate.
        }

        try
        {
            // We extracted this file ourselves as 16 kHz mono 16-bit PCM, so the byte
            // count gives the length directly if ffprobe could not be reached.
            const double bytesPerSecond = 16000 * 2;
            var dataBytes = new FileInfo(audioFileName).Length - 44;
            return dataBytes > 0 ? dataBytes / bytesPerSecond : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static string GetFfmpegPath()
    {
        var path = Se.Settings.General.FfmpegPath;
        return File.Exists(path) ? path : "ffmpeg";
    }

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch
        {
            // Temp cleanup is best effort.
        }
    }

    [RelayCommand]
    private async Task FileImport()
    {
        if (Window == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickOpenFile(Window, "Choose text file", Se.Language.General.TextFiles, ".txt", Se.Language.General.TextFiles, folderKey: "plain-text");
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var text = await File.ReadAllTextAsync(fileName);
        PlainText = text;
        MarkDirty();
    }

    [RelayCommand]
    private async Task FilesImport()
    {
        if (Window == null)
        {
            return;
        }

        var fileNames = await _fileHelper.PickOpenFiles(Window, "Choose text files", Se.Language.General.TextFiles, TextFilePatterns, string.Empty, new List<string>());
        if (fileNames.Length == 0)
        {
            return;
        }

        foreach (var fileName in fileNames.OrderBy(p => p))
        {
            var fileInfo = new FileInfo(fileName);
            var displayFile = new DisplayFile(fileName, fileInfo.Length);
            Files.Add(displayFile);
        }

        MarkDirty();
    }

    [RelayCommand]
    private void FilesClear()
    {
        Files.Clear();
        MarkDirty();
    }

    private void Close()
    {
        Dispatcher.UIThread.Post(() =>
        {
            Window?.Close();
        });
    }

    public void OnClosingCleanup()
    {
        _timerUpdatePreview.StopAndDispose(TimerUpdatePreviewElapsed);

        // The separation runs for minutes; nothing waits for it once the window is gone.
        _windowClosing = true;
        try
        {
            _alignCancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the alignment just finished
        }

        try
        {
            var process = _isolateSpeechProcess;
            if (process != null && !process.HasExited)
            {
#pragma warning disable CA1416
                process.Kill(true);
#pragma warning restore CA1416
            }
        }
        catch
        {
            // already gone or disposed
        }
    }

    internal void KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Cancel();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/import-plain-text");
        }
    }

    internal void FileGridOnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Copy; // show copy cursor
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    internal void FileGridOnDrop(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File))
        {
            return;
        }

        var files = e.DataTransfer.TryGetFiles();
        if (files != null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                foreach (var file in files)
                {
                    var path = file.Path?.LocalPath;
                    if (path != null && File.Exists(path))
                    {
                        var ext = Path.GetExtension(path).ToLowerInvariant();
                        if (!TextFileExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var fileInfo = new FileInfo(path);
                        var displayFile = new DisplayFile(path, fileInfo.Length);
                        Files.Add(displayFile);
                    }
                }
                MarkDirty();
            });
        }
    }

    internal void PlainTextChanged()
    {
        MarkDirty();
    }

    internal void SplitAtOptionChanged()
    {
        MarkDirty();
    }

    internal void CheckBoxImportFilesChanged()
    {
        MarkDirty();
    }

    internal void Initialize(Subtitle subtitle, string? videoFileName)
    {
        _videoFileName = videoFileName ?? string.Empty;
    }

    /// <summary>
    /// Offers "Append to current subtitle" when the main window already has lines; appended
    /// text starts at <paramref name="appendStart"/>.
    /// </summary>
    internal void InitializeAppend(bool hasLines, TimeSpan appendStart)
    {
        CanAppendToCurrentSubtitle = hasLines;
        _appendStartTime = appendStart < TimeSpan.Zero ? TimeSpan.Zero : appendStart;
        AppendToCurrentSubtitle = false;
    }

    /// <summary>
    /// Opens the dialog with the text of a file the main window could not parse as a subtitle
    /// (the "Import plain text" button on the unknown-format prompt, issue #14605).
    /// </summary>
    internal void Initialize(Subtitle subtitle, string? videoFileName, string plainTextFileName)
    {
        Initialize(subtitle, videoFileName);

        try
        {
            PlainText = FileUtil.ReadAllTextShared(plainTextFileName, LanguageAutoDetect.GetEncodingFromFile(plainTextFileName));
            MarkDirty();
        }
        catch
        {
            // unreadable file - the user can still pick another one from the dialog
        }
    }

    internal void GapChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        MarkDirty();
    }
}
