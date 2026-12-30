using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.EngineSettings;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

public partial class ImproveTimeCodesViewModel : ObservableObject, IDisposable
{
    [ObservableProperty] private ObservableCollection<ForcedAlignerOption> _aligners;
    [ObservableProperty] private ForcedAlignerOption? _selectedAligner;
    [ObservableProperty] private string _engineStatus;
    [ObservableProperty] private IBrush? _engineDotBrush;
    [ObservableProperty] private bool _isEngineInstalled;
    [ObservableProperty] private decimal _maxShiftSeconds;
    [ObservableProperty] private bool _adjustStart;
    [ObservableProperty] private bool _adjustEnd;
    [ObservableProperty] private bool _isolateSpeech;
    [ObservableProperty] private int _speechIsolationModelIndex;
    [ObservableProperty] private bool _checkWithSpeechToText;
    [ObservableProperty] private bool _snapToShotChanges;
    [ObservableProperty] private bool _hasShotChanges;
    [ObservableProperty] private string _snapToShotChangesHint;
    [ObservableProperty] private bool _canCheckWithSpeechToText;
    [ObservableProperty] private string _checkWithSpeechToTextHint;
    [ObservableProperty] private bool _hasHeard;
    [ObservableProperty] private bool _isProgressIndeterminate;
    [ObservableProperty] private bool _showSpeechOnly;
    [ObservableProperty] private bool _isSpeechOnlyAvailable;
    [ObservableProperty] private bool _isAligning;
    [ObservableProperty] private bool _isIdle;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _statusText;
    [ObservableProperty] private string _summaryLine;
    [ObservableProperty] private ObservableCollection<ImproveTimeCodesRow> _rows;
    [ObservableProperty] private ImproveTimeCodesRow? _selectedRow;
    [ObservableProperty] private string _changePositionLabel;
    [ObservableProperty] private bool _canGoPrevious;
    [ObservableProperty] private bool _canGoNext;
    [ObservableProperty] private bool _canGoPreviousToCheck;
    [ObservableProperty] private bool _canGoNextToCheck;
    [ObservableProperty] private bool _hasResult;
    [ObservableProperty] private AudioVisualizer? _audioVisualizerOriginal;
    [ObservableProperty] private AudioVisualizer? _audioVisualizerAligned;

    private static readonly (WhisperModel Model, string DisplayName)[] IsolationModels =
    {
        (SpeechIsolationModel.ToWhisperModel(), SpeechIsolationModel.DisplayName),
        (HtDemucsModel.ToWhisperModel(), HtDemucsModel.DisplayName),
        (InworldVoiceIsolatorModel.ToWhisperModel(), InworldVoiceIsolatorModel.DisplayName),
    };

    public static IReadOnlyList<string> SpeechIsolationModelNames { get; } =
        IsolationModels.Select(option => option.DisplayName).ToArray();

    private (WhisperModel Model, string DisplayName) SelectedIsolationModel =>
        IsolationModels[Math.Clamp(SpeechIsolationModelIndex, 0, IsolationModels.Length - 1)];

    public Window? Window { get; set; }
    public VideoPlayerControl? VideoPlayer { get; set; }
    public bool OkPressed { get; private set; }

    /// <summary>Asks the view to bring a row into view; the grid is the view's to scroll.</summary>
    public Action<ImproveTimeCodesRow>? ScrollRowIntoView { get; set; }

    private readonly IWindowService _windowService;
    private readonly CrispAsrParakeet _engine = new();
    private readonly List<SubtitleLineViewModel> _originalSubtitles = new();
    private readonly List<SubtitleLineViewModel> _alignedSubtitles = new();
    private string _videoFileName = string.Empty;
    private (string FileName, double OffsetSeconds)? _frameOffset;
    private int _audioTrackNumber = -1;
    private string? _languageCode;
    private bool _isSpeechToTextLanguage;
    private List<double> _shotChanges = new();
    private CancellationTokenSource? _cancellation;
    private UiTickPump? _positionTimer;

    /// <summary>Where "play this line" stops again; null while playing freely.</summary>
    private double? _playUntilSeconds;
    private long _playLineStartedTicks;
    private bool _centerOnSelection = true;

    // Both sets of peaks for the same audio: as it is, and with music and effects removed.
    private WavePeakData2? _normalPeaks;
    private WavePeakData2? _speechPeaks;
    private readonly IsolatedSpeechCache _isolatedSpeech = new();
    private string _speechPeakFileName = string.Empty;
    private bool _disposed;

    public ImproveTimeCodesViewModel(IWindowService windowService)
    {
        _windowService = windowService;
        _aligners = new ObservableCollection<ForcedAlignerOption>();
        _rows = new ObservableCollection<ImproveTimeCodesRow>();
        _engineStatus = string.Empty;
        _statusText = Se.Language.Tools.ImproveTimeCodes.Intro;
        _summaryLine = string.Empty;
        _changePositionLabel = string.Empty;
        _checkWithSpeechToTextHint = string.Empty;
        _snapToShotChangesHint = string.Empty;
        _isIdle = true;

        var settings = Se.Settings.Tools.ImproveTimeCodes;
        _maxShiftSeconds = (decimal)Math.Clamp(settings.MaxShiftSeconds, 0.1, 10.0);
        _adjustStart = settings.AdjustStart;
        _adjustEnd = settings.AdjustEnd;
        _isolateSpeech = settings.IsolateSpeech;
        _speechIsolationModelIndex = Math.Max(0, Array.FindIndex(IsolationModels,
            option => option.Model.Name == settings.SpeechIsolationModelFileName));
        _checkWithSpeechToText = settings.CheckWithSpeechToText;
        _snapToShotChanges = settings.SnapToShotChanges;
    }

    /// <param name="subtitles">The lines to re-time, sorted by start time.</param>
    /// <param name="audioTrackNumber">The ffmpeg stream index of the audio track in use, or -1 for ffmpeg's own pick.</param>
    public void Initialize(
        List<SubtitleLineViewModel> subtitles,
        AudioVisualizer? audioVisualizer,
        string videoFileName,
        int audioTrackNumber,
        string? languageCode)
    {
        _videoFileName = videoFileName;
        _audioTrackNumber = audioTrackNumber;
        _languageCode = languageCode;

        var l = Se.Language.Tools.ImproveTimeCodes;
        _isSpeechToTextLanguage = ImproveTimeCodesAligners.CanCheckWithSpeechToText(languageCode);
        CanCheckWithSpeechToText = _isSpeechToTextLanguage;
        CheckWithSpeechToTextHint = _isSpeechToTextLanguage
            ? l.CheckWithSpeechToTextHint
            : string.Format(l.CheckWithSpeechToTextNotAvailableX, languageCode);

        // With no waveform in the main window's layout, the video's cached shot changes are used.
        _shotChanges = audioVisualizer != null
            ? new List<double>(audioVisualizer.ShotChanges ?? new List<double>())
            : ShotChangesHelper.FromDisk(videoFileName, audioTrackNumber);
        HasShotChanges = _shotChanges.Count > 0;
        SnapToShotChangesHint = HasShotChanges ? l.SnapToShotChangesHint : l.SnapToShotChangesNoneHint;

        _originalSubtitles.Clear();
        _originalSubtitles.AddRange(subtitles.Select(p => new SubtitleLineViewModel(p)));
        ResetAligned();

        Rows.Clear();
        for (var i = 0; i < _originalSubtitles.Count; i++)
        {
            Rows.Add(new ImproveTimeCodesRow(i, _originalSubtitles[i], OnRowApplyChanged));
        }

        RebuildAligned();

        foreach (var option in ImproveTimeCodesAligners.Rank(languageCode))
        {
            option.IsInstalled = File.Exists(_engine.GetModelForCmdLine(option.FileName));
            Aligners.Add(option);
        }

        RefreshAlignerDisplay();

        // The list is ranked for this subtitle's language, so its head is the right default -
        // unless the user already settled on something that is installed.
        var configured = Se.Settings.Tools.ImproveTimeCodes.Aligner;
        SelectedAligner = Aligners.FirstOrDefault(a => a.Choice == configured && a.IsInstalled)
                          ?? Aligners.FirstOrDefault();

        RefreshEngineStatus();

        Dispatcher.UIThread.Post(() =>
        {
            if (AudioVisualizerOriginal == null || AudioVisualizerAligned == null || _disposed)
            {
                return;
            }

            LoadPeaks(audioVisualizer);

            foreach (var av in new[] { AudioVisualizerOriginal, AudioVisualizerAligned })
            {
                // Only the aligned waveform ever shows the isolated speech: the original one stays
                // the audio as it is, so the two can be compared.
                av.WavePeaks = ReferenceEquals(av, AudioVisualizerAligned) && ShowSpeechOnly && _speechPeaks != null
                    ? _speechPeaks
                    : _normalPeaks;
                av.ShotChanges = new List<double>(_shotChanges);
                if (audioVisualizer != null)
                {
                    av.StartPositionSeconds = audioVisualizer.StartPositionSeconds;
                    av.ZoomFactor = audioVisualizer.ZoomFactor;
                    av.VerticalZoomFactor = audioVisualizer.VerticalZoomFactor;
                }

                av.UpdateTheme();
            }

            // A click moves the playhead and selects the line under it; a double click plays
            // that line with the time codes of the waveform it was clicked in.
            AudioVisualizerOriginal.OnVideoPositionChanged += (_, e) => SeekTo(e.PositionInSeconds);
            AudioVisualizerAligned.OnVideoPositionChanged += (_, e) => SeekTo(e.PositionInSeconds);
            // (A plain click only raises OnPrimarySingleClicked - and only while something
            // listens to OnVideoPositionChanged - so the seek has to happen there as well.)
            AudioVisualizerOriginal.OnPrimarySingleClicked += (_, e) => OnWaveformClicked(e.Seconds, _originalSubtitles);
            AudioVisualizerAligned.OnPrimarySingleClicked += (_, e) => OnWaveformClicked(e.Seconds, _alignedSubtitles);
            AudioVisualizerOriginal.OnPrimaryDoubleClicked += (_, e) => PlayLineAt(e.Seconds, _originalSubtitles);
            AudioVisualizerAligned.OnPrimaryDoubleClicked += (_, e) => PlayLineAt(e.Seconds, _alignedSubtitles);

            if (VideoPlayer != null && File.Exists(_videoFileName))
            {
                _ = OpenVideoPlayerAsync(VideoPlayer);
            }

            PushParagraphsToVisualizers();
            StartPositionTimer();
        });
    }

    private async Task OpenVideoPlayerAsync(VideoPlayerControl player)
    {
        await player.Open(_videoFileName);
        if (_audioTrackNumber < 0)
        {
            return;
        }

        // The track list is empty until the player has parsed the file, so switching right
        // after Open found no match and left the container's default track playing.
        await player.WaitForPlayersReadyAsync();

        if (_disposed || !ReferenceEquals(VideoPlayer, player) || _audioTrackNumber < 0)
        {
            return;
        }

        var audioTrack = player.VideoPlayer?.GetAudioTracks()
            .FirstOrDefault(track => track.FfIndex == _audioTrackNumber);
        if (audioTrack != null)
        {
            player.VideoPlayer?.SetAudioTrack(audioTrack.Id);
        }
    }

    /// <summary>
    /// The speech-only peaks are the ones the main window's "Show speech only" caches next to the
    /// normal peak file, so whichever of the two made them first, the other finds them.
    /// </summary>
    private void LoadPeaks(AudioVisualizer? mainVisualizer)
    {
        // The main waveform may be missing (layout without one) or hold only the silent
        // "empty waveform" placeholder.
        _normalPeaks = mainVisualizer?.WavePeaks is { IsPlaceholder: false } mainPeaks
            ? mainPeaks
            : WavePeakData2.TryFromCache(_videoFileName, _audioTrackNumber) ?? mainVisualizer?.WavePeaks;
        var mainShowsSpeechOnly = Se.Settings.Waveform.ShowSpeechOnly;

        try
        {
            var peakFileName = WavePeakGenerator2.GetPeakWaveFileName(_videoFileName, _audioTrackNumber);
            _speechPeakFileName = SpeechOnlyWaveform.GetPeakFileName(peakFileName);
            if (File.Exists(_speechPeakFileName))
            {
                _speechPeaks = WavePeakData2.FromDisk(_speechPeakFileName);
            }

            // When the main window is showing speech only, what it handed over is not the normal waveform.
            if (mainShowsSpeechOnly && _speechPeaks != null && File.Exists(peakFileName))
            {
                _normalPeaks = WavePeakData2.FromDisk(peakFileName);
            }
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Improve time codes: could not read cached waveform peaks");
        }

        IsSpeechOnlyAvailable = _speechPeaks != null;
        ShowSpeechOnly = IsSpeechOnlyAvailable && mainShowsSpeechOnly;
    }

    // Applied to the result as it stands - no need to align again.
    partial void OnSnapToShotChangesChanged(bool value)
    {
        if (HasShotChanges && Rows.Count > 0)
        {
            RebuildAligned();
        }
    }

    partial void OnIsIdleChanged(bool value) => CanCheckWithSpeechToText = value && _isSpeechToTextLanguage;

    partial void OnShowSpeechOnlyChanged(bool value)
    {
        var av = AudioVisualizerAligned;
        var peaks = value && _speechPeaks != null ? _speechPeaks : _normalPeaks;
        if (av != null && peaks != null && !ReferenceEquals(av.WavePeaks, peaks))
        {
            av.WavePeaks = peaks;
            av.InvalidateVisual();
        }
    }

    /// <summary>The video's first frame time - frames are snapped to a grid starting there (#17149).</summary>
    private double GetFrameOffsetSeconds()
    {
        if (string.IsNullOrEmpty(_videoFileName))
        {
            return 0;
        }

        if (_frameOffset is not { } cached || cached.FileName != _videoFileName)
        {
            cached = (_videoFileName, WaveFileExtractor.GetTimelineOffsetMilliseconds(_videoFileName) / 1000.0);
            _frameOffset = cached;
        }

        return cached.OffsetSeconds;
    }

    private void ResetAligned()
    {
        _alignedSubtitles.Clear();
        _alignedSubtitles.AddRange(_originalSubtitles.Select(p => new SubtitleLineViewModel(p)));
    }

    private void RefreshAlignerDisplay()
    {
        var l = Se.Language.Tools.ImproveTimeCodes;
        foreach (var option in Aligners)
        {
            option.Display = option.IsInstalled
                ? option.BaseDisplay
                : $"{option.BaseDisplay}  -  {string.Format(l.ModelWillBeDownloaded, option.Size)}";
        }
    }

    private void RefreshEngineStatus()
    {
        IsEngineInstalled = File.Exists(_engine.GetExecutable());
        var status = IsEngineInstalled ? DownloadDotStatus.UpToDate : DownloadDotStatus.NotInstalled;
        EngineDotBrush = StatusDots.BrushFor(status);
        EngineStatus = IsEngineInstalled
            ? $"Crisp ASR {CrispAsrVersion.TryGet(_engine.GetExecutable()) ?? string.Empty}".TrimEnd()
            : $"Crisp ASR - {StatusDots.StatusText(status)}";
    }

    [RelayCommand]
    private async Task ShowEngineSettings()
    {
        if (Window == null)
        {
            return;
        }

        if (!File.Exists(_engine.GetExecutable()))
        {
            await DownloadEngineAsync();
            return;
        }

        await _windowService.ShowDialogAsync<SpeechToTextEngineSettingsWindow, SpeechToTextEngineSettingsViewModel>(
            Window,
            vm => vm.Initialize(_engine, DownloadEngineAsync));

        RefreshEngineStatus();
    }

    private Task DownloadEngineAsync() => DownloadEngineAsync(null);

    private async Task DownloadEngineAsync(string? installedVariant)
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
            Window, viewModel =>
            {
                viewModel.Engine = _engine;
                if (installedVariant != null)
                {
                    viewModel.CrispAsrWindowsVariant = installedVariant;
                }

                viewModel.StartDownload();
            });

        RefreshEngineStatus();
    }

    private async Task<bool> EnsureInworldRuntimeAsync()
    {
        var minimumVersion = InworldVoiceIsolatorModel.MinimumRuntimeVersion;
        var installedVersion = CrispAsrVersion.TryGet(_engine.GetExecutable());
        if (CrispAsrVersion.IsAtLeast(installedVersion, minimumVersion))
        {
            return true;
        }

        var language = Se.Language.Video.AudioToText;
        var answer = await MessageBox.Show(
            Window!,
            string.Format(language.UpdateXTitle, _engine.Name),
            string.Format(language.XNeedsNewerCrispAsr, InworldVoiceIsolatorModel.DisplayName, minimumVersion, installedVersion),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return false;
        }

        var folder = _engine.GetAndCreateWhisperFolder();
        var installedVariant = OperatingSystem.IsLinux()
            ? DownloadHashManager.DetectCrispAsrLinuxVariant(folder) ?? "cpu"
            : OperatingSystem.IsMacOS() ? null : DownloadHashManager.DetectCrispAsrWindowsVariant(folder);
        await DownloadEngineAsync(installedVariant);
        var executable = _engine.GetExecutable();
        return File.Exists(executable) && CrispAsrVersion.IsAtLeast(CrispAsrVersion.TryGet(executable), minimumVersion);
    }

    /// <summary>
    /// Makes sure every model this run needs is on disk: the aligner model, plus the speech
    /// isolation and speech-to-text models when those options are on. All missing ones go in one
    /// prompt, then download one after the other - not a download that starts unasked followed by
    /// a second prompt for the next model. (#16598)
    /// </summary>
    /// <returns>False when the user declined or a download was cancelled or failed.</returns>
    private async Task<bool> EnsureModelsAsync(
        ForcedAlignerOption aligner,
        WhisperModel? speechToTextModel,
        (WhisperModel Model, string DisplayName)? isolation)
    {
        var missing = new List<(WhisperModel Model, string DisplayName)>();
        var alignerModel = aligner.ToWhisperModel();
        if (!File.Exists(_engine.GetModelForCmdLine(alignerModel.Name)))
        {
            missing.Add((alignerModel, aligner.BaseDisplay));
        }

        if (isolation is { } separator && !File.Exists(_engine.GetModelForCmdLine(separator.Model.Name)))
        {
            missing.Add(separator);
        }

        if (speechToTextModel != null && !File.Exists(_engine.GetModelForCmdLine(speechToTextModel.Name)))
        {
            missing.Add((speechToTextModel, speechToTextModel.Name));
        }

        if (missing.Count == 0)
        {
            return true;
        }

        var title = missing.Count == 1
            ? string.Format(Se.Language.General.DownloadXQuestion, missing[0].DisplayName)
            : string.Format(Se.Language.Video.TextToSpeech.DownloadXModelsQuestion, missing.Count);
        var list = string.Join(Environment.NewLine, missing.Select(m => $"\u2022 {m.DisplayName} ({m.Model.Size})"));
        var answer = await MessageBox.Show(
            Window!,
            title,
            list,
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return false;
        }

        foreach (var (model, displayName) in missing)
        {
            if (!await SpeechIsolationModelDownload.DownloadModelAsync(Window!, _windowService, _engine, model, displayName))
            {
                return false;
            }

            if (model.Name == alignerModel.Name)
            {
                OnAlignerModelDownloaded(aligner);
            }
        }

        return true;
    }

    private void OnAlignerModelDownloaded(ForcedAlignerOption aligner)
    {
        aligner.IsInstalled = true;
        RefreshAlignerDisplay();

        // Display is a plain property, so the combo only re-reads it when the item is replaced.
        var index = Aligners.IndexOf(aligner);
        if (index >= 0)
        {
            Aligners.RemoveAt(index);
            Aligners.Insert(index, aligner);
            SelectedAligner = aligner;
        }
    }

    /// <summary>
    /// Every word speech-to-text hears in the audio, or null when it failed - the alignment then
    /// goes ahead unchecked rather than not at all.
    /// </summary>
    private async Task<(List<SpeechToTextCheck.HeardWord>? Words, IReadOnlyList<double>? Restarts)> TranscribeAsync(
        string audioFileName, string modelPath, CancellationToken cancellationToken)
    {
        var l = Se.Language.Tools.ImproveTimeCodes;
        StatusText = l.TranscribingToCheck;
        ProgressValue = 0;
        var progress = new Progress<double>(percent =>
        {
            ProgressValue = percent;
            StatusText = $"{l.TranscribingToCheck} {percent:0}%";
        });

        var language = string.IsNullOrEmpty(_languageCode) ? "auto" : _languageCode;
        var transcriber = new CrispAsrWordTranscriber(
            _engine.GetExecutable(), _engine.BackendName, modelPath, CrispAsrWordTranscriber.FindVadModel(_engine, Se.Settings.Tools.AudioToText.CrispAsrVad));
        try
        {
            var words = await Task.Run(() => transcriber.TranscribeAsync(audioFileName, language, progress, cancellationToken), cancellationToken);
            var restarts = AdjustStart && words.Count > 0
                ? await Task.Run(() => transcriber.FindSpeechRestartsAsync(audioFileName, language, cancellationToken), cancellationToken)
                : null;
            return (words, restarts);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            Se.WriteToolsLog(exception is ForcedAlignerException e ? $"{e.Message}{Environment.NewLine}{e.Detail}" : exception.ToString(), true);
            return (null, null);
        }
    }

    /// <summary>
    /// Transcribes the short clip files of <see cref="SpeechStartRefiner"/> with the same model
    /// as the full pass; a failed run counts as the word not heard. No VAD: a clip is a few
    /// seconds, and with the silence round it cut away crispasr put the words 0.4 s late.
    /// </summary>
    private SpeechStartRefiner.ClipTranscriber CreateClipTranscriber(string modelPath, CrispAsrClipServer? server)
    {
        var language = string.IsNullOrEmpty(_languageCode) ? "auto" : _languageCode;
        var transcriber = new CrispAsrWordTranscriber(_engine.GetExecutable(), _engine.BackendName, modelPath, null);
        return async (waveFileName, cancellationToken) =>
        {
            try
            {
                if (server != null &&
                    await server.TryTranscribeAsync(waveFileName, cancellationToken).ConfigureAwait(false) is { } words)
                {
                    return words;
                }

                return await transcriber.TranscribeAsync(waveFileName, language, null, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Se.WriteToolsLog(exception is ForcedAlignerException e ? $"{e.Message}{Environment.NewLine}{e.Detail}" : exception.ToString(), true);
                return null;
            }
        };
    }

    [RelayCommand]
    private async Task Align()
    {
        if (Window == null || SelectedAligner == null || IsAligning)
        {
            return;
        }

        var l = Se.Language.Tools.ImproveTimeCodes;

        if (!File.Exists(_engine.GetExecutable()))
        {
            await DownloadEngineAsync();
            if (!File.Exists(_engine.GetExecutable()))
            {
                return;
            }
        }

        var aligner = SelectedAligner;
        var speechToTextModel = CheckWithSpeechToText && _isSpeechToTextLanguage
            ? ImproveTimeCodesAligners.PickSpeechToTextModel(_engine, _languageCode, m => File.Exists(_engine.GetModelForCmdLine(m.Name)))
            : null;
        (WhisperModel Model, string DisplayName)? isolation = IsolateSpeech ? SelectedIsolationModel : null;
        if (isolation is { } selected && selected.Model.Name == InworldVoiceIsolatorModel.FileName &&
            !await EnsureInworldRuntimeAsync())
        {
            return;
        }

        if (!await EnsureModelsAsync(aligner, speechToTextModel, isolation))
        {
            return;
        }

        var modelPath = _engine.GetModelForCmdLine(aligner.FileName);
        var speechToTextModelPath = speechToTextModel == null ? null : _engine.GetModelForCmdLine(speechToTextModel.Name);

        SaveSettings();

        var isolationFailed = false;
        var speechToTextFailed = false;
        IsAligning = true;
        IsIdle = false;
        HasResult = false;
        ProgressValue = 0;
        StatusText = l.ExtractingAudio;
        _cancellation = new CancellationTokenSource();
        var cancellationToken = _cancellation.Token;
        var workFolder = Path.Combine(Path.GetTempPath(), "se-improve-time-codes-" + Guid.NewGuid());

        try
        {
            Directory.CreateDirectory(workFolder);
            var input = isolation is { } selectedModel
                ? IsolatedSpeechCache.Input.Read(_videoFileName, _audioTrackNumber,
                    _engine.GetModelForCmdLine(selectedModel.Model.Name))
                : null;
            var cachedSpeech = isolation == null ? null : _isolatedSpeech.Find(input);
            var audioFileName = cachedSpeech ?? Path.Combine(workFolder, "audio.wav");
            if (cachedSpeech == null && !await ExtractAudioAsync(audioFileName, cancellationToken))
            {
                await MessageBox.Show(Window, Se.Language.General.Error, l.ExtractAudioFailed, MessageBoxButtons.OK, MessageBoxIcon.Error);
                StatusText = l.Intro;
                return;
            }

            if (isolation is { } separator)
            {
                if (cachedSpeech == null)
                {
                    // Indeterminate until the separator reports progress.
                    StatusText = l.IsolatingSpeech;
                    IsProgressIndeterminate = true;
                    var speechFileName = await IsolateSpeechAsync(separator.Model.Name, audioFileName, workFolder, cancellationToken);
                    IsProgressIndeterminate = false;
                    cancellationToken.ThrowIfCancellationRequested();
                    if (speechFileName != null)
                    {
                        audioFileName = _isolatedSpeech.Keep(input, speechFileName);
                    }
                    else
                    {
                        isolationFailed = true;
                        ShowSpeechOnly = false;
                    }
                }

                if (!isolationFailed && _speechPeaks != null)
                {
                    // Show what the aligner hears - that is what the new time codes were fitted to.
                    IsSpeechOnlyAvailable = true;
                    ShowSpeechOnly = true;
                }
            }

            // Transcribed from what the aligner hears too: with music and effects gone, fewer
            // words are misheard.
            List<SpeechToTextCheck.HeardWord>? heardWords = null;
            IReadOnlyList<double>? speechRestarts = null;
            if (speechToTextModelPath != null)
            {
                (heardWords, speechRestarts) = await TranscribeAsync(audioFileName, speechToTextModelPath, cancellationToken);
                speechToTextFailed = heardWords == null;
            }

            // We wrote this file ourselves: 16 kHz, mono, 16-bit, behind a 44 byte header.
            var totalSeconds = Math.Max(0, new FileInfo(audioFileName).Length - 44) / (16000.0 * 2);

            var general = Se.Settings.General;
            var options = new SubtitleRetimer.Options
            {
                MaxShiftSeconds = (double)MaxShiftSeconds,
                AdjustStart = AdjustStart,
                AdjustEnd = AdjustEnd,
                MinDurationSeconds = general.SubtitleMinimumDisplayMilliseconds / 1000.0,
                MaxDurationSeconds = general.SubtitleMaximumDisplayMilliseconds / 1000.0,
                ReadingCharsPerSecond = general.SubtitleOptimalCharactersPerSeconds,
                MaxCharsPerSecond = general.SubtitleMaximumCharactersPerSeconds,
                MinGapSeconds = MinGapSeconds,
                ParallelBatches = Math.Clamp(Environment.ProcessorCount / 3, 1, 3),
            };

            // An ASSA comment is not shown, let alone spoken: with no text it is left where it is.
            var lines = _originalSubtitles
                .Select(p => new SubtitleRetimer.Line(p.IsComment ? string.Empty : p.Text ?? string.Empty, p.StartTime.TotalSeconds, p.EndTime.TotalSeconds))
                .ToList();

            // Further out than the aligner may reach: the heard words bring it close enough first.
            // Within the max shift the aligner does better on its own, so nothing is changed then.
            var syncedLines = lines;
            RoughSync.Result? sync = null;
            if (heardWords != null)
            {
                sync = RoughSync.Measure(lines, heardWords);
                if (sync != null && sync.MaxAbsOffset > options.MaxShiftSeconds)
                {
                    syncedLines = RoughSync.Apply(lines, sync);
                }
                else
                {
                    sync = null;
                }
            }

            var progress = new Progress<SubtitleRetimer.Progress>(p =>
            {
                ProgressValue = p.Percent;
                StatusText = string.Format(l.AligningBatchXOfY, p.BatchIndex, p.BatchCount);
            });

            using var audio = new FfmpegWindowAudioSource(GetFfmpegPath(), audioFileName, totalSeconds, workFolder);
            var runner = new CrispAsrAlignOnlyRunner(_engine.GetExecutable(), modelPath, Se.WriteToolsLog);

            // Keeps the model loaded between the clips. Not for "auto", where the server and the
            // command line may detect the language differently.
            using var clipServer = heardWords != null && speechToTextModelPath != null &&
                                   !string.IsNullOrEmpty(_languageCode) && _languageCode != "auto"
                ? new CrispAsrClipServer(_engine.GetExecutable(), _engine.BackendName, speechToTextModelPath, _languageCode)
                : null;
            var startRefiner = heardWords != null && speechToTextModelPath != null
                ? new SpeechStartRefiner.Context(
                    audioFileName,
                    workFolder,
                    CreateClipTranscriber(speechToTextModelPath, clipServer),
                    Math.Clamp(Environment.ProcessorCount / 3, 1, 4),
                    new Progress<(int Done, int Total)>(p =>
                    {
                        ProgressValue = p.Total == 0 ? 100 : p.Done * 100.0 / p.Total;
                        StatusText = string.Format(l.FineTuningStartsXOfY, Math.Min(p.Done + 1, p.Total), p.Total);
                    }))
                {
                    OnClipsCompleted = () => clipServer?.Stop(),
                }
                : null;
            var results = (await Task.Run(
                () => new SubtitleRetimer(runner, audio, options).RetimeAsync(syncedLines, progress, cancellationToken, heardWords, startRefiner, speechRestarts),
                cancellationToken)).ToArray();
            if (sync != null)
            {
                RoughSync.Merge(lines, syncedLines, results);
            }

            ShowResults(results);
            if (sync != null)
            {
                SummaryLine = string.Format(l.SyncedFirstXY, FormatOffset(sync.Offsets[0]), FormatOffset(sync.Offsets[^1])) + "   ·   " + SummaryLine;
            }

            if (isolationFailed)
            {
                StatusText = l.IsolateSpeechFailed;
            }
            else if (speechToTextFailed)
            {
                StatusText = l.SpeechToTextFailed;
            }
        }
        catch (OperationCanceledException)
        {
            StatusText = l.Intro;
        }
        catch (ForcedAlignerException exception)
        {
            // Always kept: the engine's own output is what a bug report needs.
            Se.WriteToolsLog($"{exception.Message}{Environment.NewLine}{exception.Detail}", true);
            StatusText = exception.Message;
            await MessageBox.Show(Window, Se.Language.General.Error, exception.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Improve time codes failed");
            StatusText = exception.Message;
            await MessageBox.Show(Window, Se.Language.General.Error, exception.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            IsAligning = false;
            IsProgressIndeterminate = false;
            IsIdle = true;
            _cancellation?.Dispose();
            _cancellation = null;
            TryDeleteFolder(workFolder);
            if (_disposed)
            {
                _isolatedSpeech.Clear();
            }
        }
    }

    private static string FormatOffset(double seconds)
        => (seconds >= 0 ? "+" : "−") + Math.Abs(seconds).ToString("0.0", CultureInfo.InvariantCulture);

    private void ShowResults(IReadOnlyList<SubtitleRetimer.LineResult> results)
    {
        for (var i = 0; i < Rows.Count && i < results.Count; i++)
        {
            Rows[i].SetResult(results[i]);
        }

        RebuildAligned();

        var l = Se.Language.Tools.ImproveTimeCodes;
        var retimed = Rows.Where(r => r.IsChanged && r.Apply).ToList();
        var toCheck = Rows.Count(r => r.NeedsCheck);
        var noSpeech = Rows.Count(r => r.Status == SubtitleRetimer.LineStatus.NoSpeech);
        var meanShiftMs = retimed.Count == 0
            ? 0
            : retimed.Average(r => (Math.Abs(r.StartShiftMs) + Math.Abs(r.EndShiftMs)) / 2.0);

        SummaryLine = string.Format(l.SummaryXRetimedYKeptZSkipped, retimed.Count, Rows.Count - retimed.Count - toCheck - noSpeech, noSpeech) +
                      (toCheck > 0 ? "   ·   " + string.Format(l.ToCheckX, toCheck) : string.Empty) +
                      "   ·   " + string.Format(l.MeanShiftX, meanShiftMs.ToString("0", CultureInfo.InvariantCulture));
        var disputedAny = Rows.Any(r => r.Status == SubtitleRetimer.LineStatus.DisputedBySpeech);
        StatusText = toCheck > 0 ? string.Format(disputedAny ? l.LinesToCheckX : l.LargeMovesToCheckX, toCheck) : string.Empty;

        HasHeard = results.Any(r => r.HeardRatio != null);
        if (HasHeard)
        {
            var confirmed = Rows.Count(r => r.Status is SubtitleRetimer.LineStatus.ConfirmedBySpeech or SubtitleRetimer.LineStatus.PlacedBySpeech);
            var disputed = Rows.Count(r => r.Status == SubtitleRetimer.LineStatus.DisputedBySpeech);
            SummaryLine += "   ·   " + string.Format(l.SpeechToTextConfirmedXDisputedY, confirmed, disputed);

            // Weighted by words, so a run of one-word lines ("Yes.", "No!") does not decide it.
            var words = 0;
            var heardWords = 0.0;
            for (var i = 0; i < results.Count; i++)
            {
                if (results[i].HeardRatio is { } ratio)
                {
                    var count = SubtitleRetimer.GetSpokenText(_originalSubtitles[i].Text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                    words += count;
                    heardWords += ratio * count;
                }
            }

            var heardPercent = words == 0 ? 0 : heardWords / words * 100.0;
            if (heardPercent < 30)
            {
                StatusText = string.Format(l.HardlyHeardX, heardPercent.ToString("0", CultureInfo.InvariantCulture));
            }
        }

        ProgressValue = 100;
        HasResult = retimed.Count > 0;

        SelectedRow = Rows.FirstOrDefault(r => r.IsChanged);
        if (SelectedRow == null)
        {
            UpdateChangeNavigation();
            UpdateToCheckNavigation();
        }
    }

    /// <summary>Where each line was last put in the aligned waveform, so a drag can be told from it.</summary>
    private SubtitleRetimer.Placement[] _placed = Array.Empty<SubtitleRetimer.Placement>();

    private static double MinGapSeconds => Se.Settings.General.MinimumBetweenLines.GetMilliseconds() / 1000.0;

    /// <summary>
    /// The aligned list is the original with every ticked row's new times laid over it, and
    /// every other row where it stays (its old place, or its synced one). Ticking and unticking
    /// can bring a moved line next to one that was not, so the result is then made to keep clear
    /// of overlaps and the minimum gap - by changing only the ticked lines the aligner moved,
    /// never one that stays put or one the user placed by hand.
    /// </summary>
    private void RebuildAligned()
    {
        var count = Math.Min(Rows.Count, _alignedSubtitles.Count);
        var original = new List<SubtitleRetimer.Line>(count);
        var placements = new SubtitleRetimer.Placement[count];
        for (var i = 0; i < count; i++)
        {
            var row = Rows[i];
            var source = _originalSubtitles[i];
            original.Add(new SubtitleRetimer.Line(source.Text ?? string.Empty, source.StartTime.TotalSeconds, source.EndTime.TotalSeconds));
            placements[i] = row.IsChanged && row.Apply
                ? new SubtitleRetimer.Placement(row.NewStartSeconds, row.NewEndSeconds, !row.IsAdjustedByHand)
                : new SubtitleRetimer.Placement(row.FallbackStartSeconds, row.FallbackEndSeconds, false);
        }

        if (SnapToShotChanges)
        {
            SubtitleRetimer.SnapToShotChanges(original, placements, _shotChanges, MinGapSeconds);
        }

        SubtitleRetimer.Settle(original, placements, MinGapSeconds);
        if (Se.Settings.General.UseFrameMode)
        {
            SubtitleRetimer.SnapToFrames(original, placements, Se.Settings.General.CurrentFrameRate, MinGapSeconds, GetFrameOffsetSeconds());
        }

        _placed = placements;

        for (var i = 0; i < count; i++)
        {
            var target = _alignedSubtitles[i];
            target.SetTimes(
                TimeSpan.FromMilliseconds(Math.Round(placements[i].StartSeconds * 1000.0)),
                TimeSpan.FromMilliseconds(Math.Round(placements[i].EndSeconds * 1000.0)));
            target.UpdateDuration();

            var row = Rows[i];
            if (row.IsChanged && row.Apply)
            {
                row.ShowApplied(placements[i].StartSeconds, placements[i].EndSeconds);
            }
            else if (row.IsChanged)
            {
                row.ShowApplied(row.NewStartSeconds, row.NewEndSeconds);
            }
        }

        PushParagraphsToVisualizers();
    }

    /// <summary>Selects the row of a line grabbed in the aligned waveform, without scrolling the waveform away from under the pointer.</summary>
    internal void OnAlignedDragStarted(SubtitleLineViewModel? paragraph)
    {
        var index = paragraph == null ? -1 : _alignedSubtitles.FindIndex(p => ReferenceEquals(p, paragraph));
        if (index < 0 || index >= Rows.Count || ReferenceEquals(SelectedRow, Rows[index]))
        {
            return;
        }

        _centerOnSelection = false;
        try
        {
            SelectAndScroll(Rows[index]);
        }
        finally
        {
            _centerOnSelection = true;
        }
    }

    /// <summary>
    /// A drag in the aligned waveform moves the line's own view model; whatever line now differs
    /// from what the rows say it should be was moved or resized by hand.
    /// </summary>
    internal void OnAlignedDragEnded()
    {
        if (IsAligning)
        {
            RebuildAligned();
            return;
        }

        var changed = false;
        for (var i = 0; i < Rows.Count && i < _alignedSubtitles.Count && i < _placed.Length; i++)
        {
            var line = _alignedSubtitles[i];
            var start = line.StartTime.TotalSeconds;
            var end = line.EndTime.TotalSeconds;
            if (Math.Abs(start - _placed[i].StartSeconds) >= 0.0015 || Math.Abs(end - _placed[i].EndSeconds) >= 0.0015)
            {
                Rows[i].SetAdjustedByHand(start, end);
                changed = true;
            }
        }

        RebuildAligned();
        if (changed)
        {
            HasResult = Rows.Any(r => r.IsChanged && r.Apply);
            UpdateChangeNavigation();
        }
    }

    /// <summary>The row under a waveform position, selected - for the aligned waveform's context menu.</summary>
    internal ImproveTimeCodesRow? SelectRowAtAligned(double seconds)
    {
        SelectRowAt(seconds, _alignedSubtitles, centerOnRow: false);
        var index = _alignedSubtitles.FindIndex(p => p.StartTime.TotalSeconds <= seconds && seconds <= p.EndTime.TotalSeconds);
        return index >= 0 && index < Rows.Count ? Rows[index] : null;
    }

    [RelayCommand]
    private void PlayRow(ImproveTimeCodesRow? row) => PlayLine(row, _alignedSubtitles);

    [RelayCommand]
    private void UndoAdjustment(ImproveTimeCodesRow? row)
    {
        if (row == null || !row.IsAdjustedByHand)
        {
            return;
        }

        row.UndoAdjustment();
        RebuildAligned();
        HasResult = Rows.Any(r => r.IsChanged && r.Apply);
        UpdateChangeNavigation();
    }

    private void OnRowApplyChanged(ImproveTimeCodesRow row)
    {
        RebuildAligned();
        HasResult = Rows.Any(r => r.IsChanged && r.Apply);
    }

    partial void OnSelectedRowChanged(ImproveTimeCodesRow? value)
    {
        UpdateChangeNavigation();
        UpdateToCheckNavigation();
        if (value == null)
        {
            PushParagraphsToVisualizers();
            return;
        }

        if (_centerOnSelection)
        {
            var aligned = _alignedSubtitles[value.Index];
            var midSeconds = (aligned.StartTime.TotalSeconds + aligned.EndTime.TotalSeconds) / 2.0;
            CenterVisualizerOn(AudioVisualizerOriginal, midSeconds);
            CenterVisualizerOn(AudioVisualizerAligned, midSeconds);
        }

        PushParagraphsToVisualizers();
    }

    private void UpdateChangeNavigation()
    {
        var changed = Rows.Where(r => r.IsChanged).ToList();
        var index = SelectedRow == null ? -1 : SelectedRow.Index;
        CanGoPrevious = changed.Any(r => r.Index < index);
        CanGoNext = changed.Any(r => r.Index > index);

        // While sitting on a line flagged to check, the label shows the position in those lines,
        // the set Shift+F7/Shift+F8 steps through.
        if (SelectedRow is { NeedsCheck: true })
        {
            var toCheck = Rows.Where(r => r.NeedsCheck).ToList();
            ChangePositionLabel = string.Format(Se.Language.General.ToCheckXOfY, toCheck.IndexOf(SelectedRow) + 1, toCheck.Count);
            return;
        }

        var position = SelectedRow != null ? changed.IndexOf(SelectedRow) : -1;
        ChangePositionLabel = position >= 0
            ? string.Format(Se.Language.General.ChangeXOfY, position + 1, changed.Count)
            : string.Empty;
    }

    private void UpdateToCheckNavigation()
    {
        var toCheck = Rows.Where(r => r.NeedsCheck).ToList();
        var index = SelectedRow == null ? -1 : SelectedRow.Index;
        CanGoPreviousToCheck = toCheck.Any(r => r.Index < index);
        CanGoNextToCheck = toCheck.Any(r => r.Index > index);
    }

    [RelayCommand]
    private void PreviousChange()
    {
        var index = SelectedRow?.Index ?? Rows.Count;
        SelectAndScroll(Rows.LastOrDefault(r => r.IsChanged && r.Index < index));
    }

    [RelayCommand]
    private void NextChange()
    {
        var index = SelectedRow?.Index ?? -1;
        SelectAndScroll(Rows.FirstOrDefault(r => r.IsChanged && r.Index > index));
    }

    [RelayCommand]
    private void PreviousToCheck()
    {
        var index = SelectedRow?.Index ?? Rows.Count;
        SelectAndScroll(Rows.LastOrDefault(r => r.NeedsCheck && r.Index < index));
    }

    [RelayCommand]
    private void NextToCheck()
    {
        var index = SelectedRow?.Index ?? -1;
        SelectAndScroll(Rows.FirstOrDefault(r => r.NeedsCheck && r.Index > index));
    }

    private void SelectAndScroll(ImproveTimeCodesRow? row)
    {
        if (row == null)
        {
            return;
        }

        SelectedRow = row;
        ScrollRowIntoView?.Invoke(row);
    }

    /// <summary>
    /// A click in either waveform selects the line under it. The visualizer hands out clones
    /// of its paragraphs, so the line is found by time rather than by reference.
    /// </summary>
    private void SelectRowAt(double seconds, List<SubtitleLineViewModel> subtitles, bool centerOnRow = true)
    {
        var index = subtitles.FindIndex(p => p.StartTime.TotalSeconds <= seconds && seconds <= p.EndTime.TotalSeconds);
        if (index >= 0 && index < Rows.Count)
        {
            // The clicked cue is already in view; re-centring would slide it out from under the pointer.
            _centerOnSelection = centerOnRow;
            try
            {
                SelectAndScroll(Rows[index]);
            }
            finally
            {
                _centerOnSelection = true;
            }
        }
    }

    private void PushParagraphsToVisualizers()
    {
        var index = SelectedRow?.Index ?? -1;
        Push(AudioVisualizerOriginal, _originalSubtitles, index);
        Push(AudioVisualizerAligned, _alignedSubtitles, index);
    }

    // Same as PushParagraphsToVisualizers for one waveform. A visualizer only keeps the blocks
    // around the view it was last given, so the window calls this when that view moves -
    // scrolling or zooming past the selected line otherwise shows waveform with no blocks (#15102).
    public void ReloadWaveformParagraphs(AudioVisualizer av)
    {
        var index = SelectedRow?.Index ?? -1;
        if (ReferenceEquals(av, AudioVisualizerOriginal))
        {
            Push(av, _originalSubtitles, index);
        }
        else if (ReferenceEquals(av, AudioVisualizerAligned))
        {
            Push(av, _alignedSubtitles, index);
        }
    }

    private static void Push(AudioVisualizer? av, List<SubtitleLineViewModel> subtitles, int selectedIndex)
    {
        if (av == null)
        {
            return;
        }

        av.SetPosition(av.StartPositionSeconds, subtitles, av.CurrentVideoPositionSeconds, selectedIndex, new List<SubtitleLineViewModel>());
        av.InvalidateVisual();
    }

    private static void CenterVisualizerOn(AudioVisualizer? av, double seconds)
    {
        var peaks = av?.WavePeaks;
        if (av == null || peaks == null || av.Bounds.Width <= 0 || av.ZoomFactor <= 0)
        {
            return;
        }

        var visibleSeconds = av.Bounds.Width / (av.ZoomFactor * peaks.SampleRate);
        av.StartPositionSeconds = Math.Max(0, seconds - (visibleSeconds / 2.0));
    }

    private void StartPositionTimer()
    {
        _positionTimer = new UiTickPump(TimeSpan.FromMilliseconds(50));
        _positionTimer.Tick += (_, _) => OnPositionTick();
        _positionTimer.Start();
    }

    private void OnPositionTick()
    {
        var original = AudioVisualizerOriginal;
        var aligned = AudioVisualizerAligned;
        var player = VideoPlayer;
        if (original == null || aligned == null || player == null)
        {
            return;
        }

        var position = player.Position;
        var isPlaying = player.IsPlaying;

        // The player keeps reporting the old position for a moment after a seek, and that can
        // lie beyond the line's end - so the stop is not armed until the seek has had time to land.
        var seekLanded = Environment.TickCount64 - _playLineStartedTicks > 300;
        if (isPlaying && seekLanded && _playUntilSeconds is { } until && position >= until)
        {
            player.VideoPlayer.Pause();
            _playUntilSeconds = null;
            isPlaying = false;
        }

        // Keep the playhead on screen while playing; the other waveform follows by itself.
        if (isPlaying && !original.IsScrolling && !aligned.IsScrolling &&
            (position > original.EndPositionSeconds || position < original.StartPositionSeconds))
        {
            original.StartPositionSeconds = Math.Max(0, position - 0.25);
        }

        original.CurrentVideoPositionSeconds = position;
        aligned.CurrentVideoPositionSeconds = position;
        original.InvalidateVisual();
        aligned.InvalidateVisual();
    }

    private void OnWaveformClicked(double seconds, List<SubtitleLineViewModel> subtitles)
    {
        // Select first: selecting a row centres the waveforms on it, and the playhead
        // should end up where the click was, whatever the view does.
        SelectRowAt(seconds, subtitles, centerOnRow: false);
        SeekTo(seconds);
    }

    private void SeekTo(double seconds)
    {
        if (VideoPlayer == null)
        {
            return;
        }

        _playUntilSeconds = null;
        VideoPlayer.Position = Math.Max(0, seconds);
    }

    [RelayCommand]
    private void TogglePlayPause()
    {
        if (VideoPlayer == null)
        {
            return;
        }

        _playUntilSeconds = null;
        VideoPlayer.VideoPlayer.PlayOrPause();
    }

    /// <summary>Plays the selected line as it will sound after alignment.</summary>
    [RelayCommand]
    private void PlaySelectedAligned() => PlayLine(SelectedRow, _alignedSubtitles);

    /// <summary>Plays the selected line with the time codes it came in with, for comparison.</summary>
    [RelayCommand]
    private void PlaySelectedOriginal() => PlayLine(SelectedRow, _originalSubtitles);

    private void PlayLine(ImproveTimeCodesRow? row, List<SubtitleLineViewModel> subtitles)
    {
        if (row == null || VideoPlayer == null || row.Index >= subtitles.Count)
        {
            return;
        }

        var line = subtitles[row.Index];
        VideoPlayer.Position = line.StartTime.TotalSeconds;
        _playUntilSeconds = line.EndTime.TotalSeconds;
        _playLineStartedTicks = Environment.TickCount64;
        VideoPlayer.VideoPlayer.Play();
    }

    private void PlayLineAt(double seconds, List<SubtitleLineViewModel> subtitles)
    {
        var index = subtitles.FindIndex(p => p.StartTime.TotalSeconds <= seconds && seconds <= p.EndTime.TotalSeconds);
        if (index >= 0 && index < Rows.Count)
        {
            SelectAndScroll(Rows[index]);
            PlayLine(Rows[index], subtitles);
        }
    }

    private async Task<bool> ExtractAudioAsync(string audioFileName, CancellationToken cancellationToken)
    {
        // 16 kHz mono PCM - what every CTC aligner expects. "aresample=async=1:first_pts=0" keeps
        // gaps in the audio timestamps as silence, or the aligned times after a gap come out early (#15385).
        // The pad puts the audio on the player's timeline, where the subtitle times are (#16966).
        var map = SpeechToTextViewModel.BuildAudioMapParameter(_videoFileName, _audioTrackNumber, _videoFileName);
        var pad = WaveFileExtractor.GetTimelinePadFilter(_videoFileName);
        var arguments =
            $"-hide_banner -nostats -loglevel error -y -i \"{_videoFileName}\" -vn {map} -af \"aresample=async=1:first_pts=0{pad}\" -ar 16000 -ac 1 -acodec pcm_s16le \"{audioFileName}\"";

        var (exitCode, _) = await RunProcessAsync(GetFfmpegPath(), arguments, cancellationToken);
        return exitCode == 0 && File.Exists(audioFileName);
    }

    /// <summary>
    /// Splits the speech from music and sound effects with CrispASR's source separation, and
    /// hands back the speech as 16 kHz mono - or null when that did not work out, in which case
    /// the caller aligns against the audio it already has.
    /// </summary>
    private async Task<string?> IsolateSpeechAsync(
        string modelFileName, string audioFileName, string workFolder, CancellationToken cancellationToken)
    {
        var executable = _engine.GetExecutable();
        var isInworld = modelFileName == InworldVoiceIsolatorModel.FileName;
        var stem = isInworld ? InworldVoiceIsolatorModel.SpeechStem : SpeechIsolationModel.SpeechStem;
        var arguments = SpeechIsolationModel.BuildSeparateArguments(
            _engine.GetModelForCmdLine(modelFileName), audioFileName, workFolder, stem);
        if (isInworld)
        {
            // CrispASR 0.8.55 qualifies this backend on CPU.
            arguments += " --no-gpu";
        }

        Se.WriteToolsLog($"{executable} {arguments}");

        // The separator's per-chunk lines are its only progress (#15176); the audio's length
        // says how many chunks there will be.
        var chunkCount = modelFileName switch
        {
            InworldVoiceIsolatorModel.FileName => 0, // No per-chunk progress in the default output.
            HtDemucsModel.FileName => SpeechIsolationProgress.GetChunkCountFromWaveFile(
                audioFileName, HtDemucsModel.ChunkSamples, HtDemucsModel.StrideSamples),
            _ => SpeechIsolationProgress.GetChunkCountFromWaveFile(audioFileName),
        };
        var progress = new SpeechIsolationProgress(chunkCount);
        var (exitCode, output) = await RunProcessAsync(executable, arguments, cancellationToken, Path.GetDirectoryName(executable), line =>
        {
            if (progress.TryUpdate(line) && progress.Percent is { } percent)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    IsProgressIndeterminate = false;
                    ProgressValue = percent;
                    StatusText = $"{Se.Language.Tools.ImproveTimeCodes.IsolatingSpeech} {percent}%";
                });
            }
        });
        var stemFileName = SpeechIsolationModel.GetStemFileName(audioFileName, workFolder, stem);
        if (exitCode != 0 || !File.Exists(stemFileName))
        {
            Se.WriteToolsLog($"Speech isolation failed with exit code {exitCode}:{Environment.NewLine}{output}");
            return null;
        }

        // The waveform of what the aligner is about to hear, made while the stem is still here -
        // and cached where the main window's "Show speech only" looks for it.
        try
        {
            var speechPeakFileName = _speechPeakFileName;
            _speechPeaks = await Task.Run(
                () =>
                {
                    using var generator = new WavePeakGenerator2(stemFileName);
                    return generator.GeneratePeaks(0, speechPeakFileName);
                },
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Improve time codes: could not make the speech-only waveform");
        }

        var speechFileName = Path.Combine(workFolder, "speech.wav");
        // ffmpeg writes a .wav as 16-bit PCM unless told otherwise, which is what the aligner wants.
        var downmix = "-hide_banner -nostats -loglevel error " + SpeechIsolationModel.BuildDownmixArguments(stemFileName, speechFileName);
        (exitCode, output) = await RunProcessAsync(GetFfmpegPath(), downmix, cancellationToken);

        // The native-resolution stem can be large, so delete it as soon as the downmix finishes.
        try
        {
            File.Delete(stemFileName);
        }
        catch
        {
            // The work folder is removed afterwards anyway.
        }

        if (exitCode != 0 || !File.Exists(speechFileName))
        {
            Se.WriteToolsLog($"Speech isolation: ffmpeg could not convert the speech stem (exit code {exitCode}):{Environment.NewLine}{output}");
            return null;
        }

        return speechFileName;
    }

    /// <summary>Runs a process to the end and returns its exit code and output; -1 when it would not start.</summary>
    private static async Task<(int ExitCode, string Output)> RunProcessAsync(
        string fileName, string arguments, CancellationToken cancellationToken, string? workingDirectory = null, Action<string>? onOutputLine = null)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                StandardErrorEncoding = Encoding.UTF8,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                RedirectStandardOutput = true,
                WorkingDirectory = workingDirectory ?? string.Empty,
            },
        };

        var output = new System.Text.StringBuilder();
        DataReceivedEventHandler collect = (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                lock (output)
                {
                    output.AppendLine(e.Data);
                }

                onOutputLine?.Invoke(e.Data);
            }
        };
        process.OutputDataReceived += collect;
        process.ErrorDataReceived += collect;

        try
        {
            process.Start();
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Could not start " + fileName);
            return (-1, exception.Message);
        }

        // Drain both pipes, or a chatty process blocks on a full buffer and never exits.
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(true);
                }
            }
            catch
            {
                // It exited on its own in the meantime.
            }

            throw;
        }

        lock (output)
        {
            return (process.ExitCode, output.ToString());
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

    private void SaveSettings()
    {
        var settings = Se.Settings.Tools.ImproveTimeCodes;
        settings.Aligner = SelectedAligner?.Choice ?? string.Empty;
        settings.MaxShiftSeconds = (double)MaxShiftSeconds;
        settings.AdjustStart = AdjustStart;
        settings.AdjustEnd = AdjustEnd;
        settings.IsolateSpeech = IsolateSpeech;
        settings.SpeechIsolationModelFileName = SelectedIsolationModel.Model.Name;
        settings.CheckWithSpeechToText = CheckWithSpeechToText;
        settings.SnapToShotChanges = SnapToShotChanges;
    }

    /// <summary>The input lines, in input order, carrying the accepted new times.</summary>
    public List<SubtitleLineViewModel> GetAlignedSubtitles() => new(_alignedSubtitles);

    [RelayCommand]
    private void Ok()
    {
        if (IsAligning || !HasResult)
        {
            return;
        }

        SaveSettings();
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        if (IsAligning)
        {
            // First Cancel stops the run and leaves the window open on whatever it had.
            _cancellation?.Cancel();
            return;
        }

        Window?.Close();
    }

    internal void OnSpaceKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None && e.Source is not TextBox)
        {
            e.Handled = true;
            TogglePlayPause();
        }
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/improve-time-codes");
        }
        else if (e.Key == Key.F5)
        {
            e.Handled = true;
            if (e.KeyModifiers == KeyModifiers.Shift)
            {
                PlaySelectedOriginal();
            }
            else
            {
                PlaySelectedAligned();
            }
        }
        else if ((e.Key == Key.F8 && e.KeyModifiers == KeyModifiers.Shift) || (e.Key == Key.Down && e.KeyModifiers == (KeyModifiers.Alt | KeyModifiers.Shift)))
        {
            e.Handled = true;
            NextToCheck();
        }
        else if ((e.Key == Key.F7 && e.KeyModifiers == KeyModifiers.Shift) || (e.Key == Key.Up && e.KeyModifiers == (KeyModifiers.Alt | KeyModifiers.Shift)))
        {
            e.Handled = true;
            PreviousToCheck();
        }
        else if (e.Key == Key.F8 || (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.Alt))
        {
            e.Handled = true;
            NextChange();
        }
        else if (e.Key == Key.F7 || (e.Key == Key.Up && e.KeyModifiers == KeyModifiers.Alt))
        {
            e.Handled = true;
            PreviousChange();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (!IsAligning)
        {
            _isolatedSpeech.Clear();
        }

        _positionTimer?.Stop();
        _positionTimer = null;
        VideoPlayer?.CloseAndDisposePlayer();

        try
        {
            _cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The run finished between the null check and Cancel().
        }
    }
}
