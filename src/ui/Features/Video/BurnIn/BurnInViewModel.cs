using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Skia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Files.ExportImageBased;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Features.Shared.PromptFilesSaved;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers;
using Nikse.SubtitleEdit.Logic.VideoPlayers.Ffmpeg;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Timers;
using Nikse.SubtitleEdit.UiLogic.Export;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace Nikse.SubtitleEdit.Features.Video.BurnIn;

public partial class BurnInViewModel : ObservableObject
{
    [ObservableProperty] private string _videoFileName;
    [ObservableProperty] private string _videoFileSize;
    [ObservableProperty] private ObservableCollection<BurnInAudioTrackItem> _audioTracks = new();
    [ObservableProperty] private BurnInAudioTrackItem? _selectedAudioTrack;
    [ObservableProperty] private bool _isAudioTrackPickerVisible;
    [ObservableProperty] private ObservableCollection<string> _fontNames;
    [ObservableProperty] private string _selectedFontName;
    [ObservableProperty] private double? _fontFactor;
    [ObservableProperty] private string _fontFactorText;
    [ObservableProperty] private bool _fontIsBold;
    [ObservableProperty] private decimal? _selectedFontOutline;
    [ObservableProperty] private string _fontOutlineText;
    [ObservableProperty] private decimal? _selectedFontShadowWidth;
    [ObservableProperty] private decimal? _selectedFontSpacing;
    [ObservableProperty] private string _fontShadowText;
    [ObservableProperty] private ObservableCollection<FontBoxItem> _fontBoxTypes;
    [ObservableProperty] private FontBoxItem _selectedFontBoxType;
    [ObservableProperty] private Color _fontTextColor;
    [ObservableProperty] private Color _fontBoxColor;
    [ObservableProperty] private Color _fontOutlineColor;
    [ObservableProperty] private Color _fontShadowColor;
    [ObservableProperty] private int? _fontMarginHorizontal;
    [ObservableProperty] private int? _fontMarginVertical;
    [ObservableProperty] private bool _fontFixRtl;
    [ObservableProperty] private ObservableCollection<AlignmentItem> _fontAlignments;
    [ObservableProperty] private AlignmentItem _selectedFontAlignment;
    [ObservableProperty] private string _fontAssaInfo;
    [ObservableProperty] private int? _videoWidth;
    [ObservableProperty] private int? _videoHeight;
    [ObservableProperty] private ObservableCollection<VideoEncodingItem> _videoEncodings;
    [ObservableProperty] private VideoEncodingItem _selectedVideoEncoding;
    [ObservableProperty] private ObservableCollection<PixelFormatItem> _videoPixelFormats;
    [ObservableProperty] private PixelFormatItem? _selectedVideoPixelFormat;
    [ObservableProperty] private ObservableCollection<string> _videoExtensions;
    [ObservableProperty] private string _selectedVideoExtension;
    [ObservableProperty] private ObservableCollection<string> _videoPresets;
    [ObservableProperty] private string? _selectedVideoPreset;
    [ObservableProperty] private string _videoPresetText;
    [ObservableProperty] private ObservableCollection<string> _videoTunes;
    [ObservableProperty] private string? _selectedVideoTune;
    [ObservableProperty] private bool _isVideoTuneVisible;
    [ObservableProperty] private ObservableCollection<string> _videoCrf;
    [ObservableProperty] private string? _selectedVideoCrf;
    [ObservableProperty] private string _videoCrfText;
    [ObservableProperty] private string _videoCrfHint;
    [ObservableProperty] private ObservableCollection<string> _audioEncodings;
    [ObservableProperty] private string _selectedAudioEncoding;
    [ObservableProperty] private bool _audioIsStereo;
    [ObservableProperty] private ObservableCollection<string> _audioSampleRates;
    [ObservableProperty] private string _selectedAudioSampleRate;
    [ObservableProperty] private ObservableCollection<string> _audioBitRates;
    [ObservableProperty] private string _selectedAudioBitRate;
    [ObservableProperty] private string _outputFolder;
    [ObservableProperty] private bool _useOutputFolderVisible;
    [ObservableProperty] private bool _useSourceFolderVisible;
    [ObservableProperty] private bool _isSingleModeVisible;
    [ObservableProperty] private bool _isCutActive;
    [ObservableProperty] private TimeSpan _cutFrom;
    [ObservableProperty] private TimeSpan _cutTo;
    [ObservableProperty] private bool _useTargetFileSize;
    [ObservableProperty] private int? _targetFileSize;
    [ObservableProperty] private bool _matchSourceVideoSize;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private ObservableCollection<BurnInJobItem> _jobItems;
    [ObservableProperty] private BurnInJobItem? _selectedJobItem;
    [ObservableProperty] private bool _isGenerating;
    [ObservableProperty] private bool _isBatchMode;
    [ObservableProperty] private Bitmap? _imagePreview;
    [ObservableProperty] private bool _useSourceResolution;
    [ObservableProperty] private ObservableCollection<Export3DModeDisplay> _modes3D;
    [ObservableProperty] private Export3DModeDisplay _selectedMode3D;
    [ObservableProperty] private int? _depth3D;
    [ObservableProperty] private bool _isDepth3DEnabled;
    [ObservableProperty] private bool _showAssaOnlyBox;
    [ObservableProperty] private string _targetVideoBitRateInfo;
    [ObservableProperty] private string _displayEffect;
    [ObservableProperty] private string _logoInfo;
    [ObservableProperty] private bool _promptForFfmpegParameters;

    /// <summary>
    /// The subtitle is a Blu-ray sup (from the image-based editor) burned in as it is: the text
    /// settings do not apply, so the window hides them, and the preview shows the sup itself.
    /// </summary>
    [ObservableProperty] private bool _isImageSubtitle;

    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }
    public TableView? BatchGrid { get; internal set; }
    public BurnInLogo BurnInLogo { get; set; }

    private Subtitle _subtitle = new();
    private bool _loading = true;
    private readonly StringBuilder _log;
    private readonly TempSubtitleFiles _tempSubtitleFiles = new();
    private long _startTicks;
    private long _runStartTicks;
    private long _processedFrames;
    private Process? _ffmpegProcess;
    private readonly Timer _timerAnalyze;
    private readonly Timer _timerGenerate;
    private bool _doAbort;
    private bool _isClosing;
    // Held while generating, so a long (batch) encode is not cut short by the machine idling into
    // sleep (#15552). Driven by IsGenerating, which EndRun resets however a run ends.
    private readonly SleepInhibitorScope _sleepInhibitor = new(Se.Language.Video.BurnIn.Title);
    private bool _ffmpegWritesOutputFile; // false for the two-pass analyze pass, which writes to the null device
    private string _passLogFilePrefix = string.Empty;
    private readonly Dictionary<string, int> _audioSizeInMbCache = new();
    private int _jobItemIndex = -1;
    private FfmpegMediaInfo2? _mediaInfo;
    private SubtitleFormat? _subtitleFormat;
    private string _inputVideoFileName;
    private string _imageSubtitleFileName = string.Empty;
    private int _preferredAudioStreamIndex = -1; // the main window's audio track (#17525)
    private const string StatusSkipped = "Skipped";
    internal const string StatusWaiting = "Waiting";
    private List<BurnInEffectItem> _selectedEffects;

    public VideoPlayerControl? VideoPlayerControl { get; set; }
    private IVideoPlayer? _previewPlayer; // mpv gets the preview ASSA as a file, ffmpeg as an overlay (#17537)
    private VideoPlayerControl? _fullScreenVideoPlayerControl;
    private DispatcherTimer? _previewTimer;
    private string _oldPreviewAssa = string.Empty;
    private bool _previewDirty = true; // true = preview ASSA must be regenerated on the next timer tick
    private readonly string _tempPreviewAssaFileName;
    private bool _isPreviewSubtitleLoaded;

    private readonly IWindowService _windowService;
    private readonly IFolderHelper _folderHelper;
    private readonly IFileHelper _fileHelper;

    public BurnInViewModel(IFolderHelper folderHelper, IFileHelper fileHelper, IWindowService windowService)
    {
        _folderHelper = folderHelper;
        _fileHelper = fileHelper;
        _windowService = windowService;

        _tempPreviewAssaFileName = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ass");

        FontNames = new ObservableCollection<string>(FontHelper.GetLibAssaFonts());
        SelectedFontName = FontNames.FirstOrDefault(p => p == Se.Settings.Video.BurnIn.FontName) ?? FontNames[0];

        // font factors between 0-1
        FontFactor = 0.4;
        FontFactorText = string.Empty;

        VideoPresets = new ObservableCollection<string>();
        VideoTunes = new ObservableCollection<string>();

        FontBoxTypes = new ObservableCollection<FontBoxItem>
        {
            new(FontBoxType.None, Se.Language.General.None),
            new(FontBoxType.OneBox, Se.Language.Video.BurnIn.OneBox),
            new(FontBoxType.BoxPerLine, Se.Language.General.BoxPerLine),
        };
        SelectedFontBoxType = FontBoxTypes[0];

        FontMarginHorizontal = 10;
        FontMarginVertical = 10;

        FontAlignments = new ObservableCollection<AlignmentItem>(AlignmentItem.Alignments);
        SelectedFontAlignment = AlignmentItem.Alignments[7];

        FontAssaInfo = string.Empty;

        VideoWidth = 1920;
        VideoHeight = 1080;

        Modes3D = new ObservableCollection<Export3DModeDisplay>(Export3DModeDisplay.GetItems());
        SelectedMode3D = Modes3D[0];
        Depth3D = 0;

        AudioEncodings = new ObservableCollection<string>(OutputContainer.GetAudioEncodings(OutputContainer.DefaultExtension));
        SelectedAudioEncoding = OutputContainer.AudioEncodingCopy;

        AudioSampleRates = new ObservableCollection<string>
        {
            "44100 Hz",
            "48000 Hz",
            "88200 Hz",
            "96000 Hz",
            "192000 Hz",
        };
        SelectedAudioSampleRate = AudioSampleRates[1];

        AudioBitRates = new ObservableCollection<string>
        {
            "64k",
            "96k",
            "128k",
            "160k",
            "192k",
            "256k",
            "320k",
        };
        SelectedAudioBitRate = AudioBitRates[2];

        VideoPixelFormats = new ObservableCollection<PixelFormatItem>(PixelFormatItem.GetPixelFormats(null));

        VideoEncodings = new ObservableCollection<VideoEncodingItem>(VideoEncodingItem.VideoEncodings);
        SelectedVideoEncoding = VideoEncodings[0];

        VideoCrf = new ObservableCollection<string>();

        VideoExtensions = new ObservableCollection<string>(OutputContainer.GetExtensions(SelectedVideoEncoding.Codec));
        SelectedVideoExtension = VideoExtensions[0];

        JobItems = new ObservableCollection<BurnInJobItem>();

        VideoFileName = string.Empty;
        VideoFileSize = string.Empty;
        ProgressText = string.Empty;
        FontOutlineText = string.Empty;
        FontShadowText = string.Empty;
        VideoPresetText = string.Empty;
        VideoCrfText = string.Empty;
        VideoCrfHint = string.Empty;
        OutputFolder = string.Empty;
        TargetVideoBitRateInfo = string.Empty;
        DisplayEffect = string.Empty;
        LogoInfo = string.Empty;

        BurnInLogo = new BurnInLogo();
        _selectedEffects = new List<BurnInEffectItem>();
        _log = new StringBuilder();
        _loading = false;
        _previewDirty = true;
        _inputVideoFileName = string.Empty;

        _timerGenerate = new();
        _timerGenerate.Elapsed += TimerGenerateElapsed;
        _timerGenerate.Interval = 250;

        _timerAnalyze = new();
        // Change the event handler assignment for _timerAnalyze.Elapsed to use a synchronous wrapper
        _timerAnalyze.Elapsed += TimerAnalyzeElapsed;
        _timerAnalyze.Interval = 100;

        LoadSettings();
        BoxTypeChanged();
        VideoEncodingChanged();
        UpdateOutputProperties();
    }

    /// <param name="audioTrackFfIndex">
    /// ffmpeg stream index of the audio track picked in the main window, -1 for none - the audio
    /// track picker starts on it (#17525).
    /// </param>
    public void Initialize(string videoFileName, Subtitle subtitle, SubtitleFormat subtitleFormat, int audioTrackFfIndex = -1)
    {
        _preferredAudioStreamIndex = audioTrackFfIndex;
        _subtitle = SmpteTiming.CopyForVideo(subtitle);
        _subtitleFormat = subtitleFormat;
        _previewDirty = true;
        SetVideo(videoFileName);
    }

    /// <summary>
    /// Burns only the given lines, with "Cut" set to the span from the first start to the last
    /// end so a short clip comes out without typing the times (SE 4 "Generate video with
    /// burned-in subtitles for selected lines", issue #15012).
    /// </summary>
    public void InitializeSelectedLines(string videoFileName, Subtitle subtitle, SubtitleFormat subtitleFormat, int audioTrackFfIndex = -1)
    {
        Initialize(videoFileName, subtitle, subtitleFormat, audioTrackFfIndex);
        if (_subtitle.Paragraphs.Count == 0)
        {
            return;
        }

        CutFrom = TimeSpan.FromMilliseconds(Math.Max(0, _subtitle.Paragraphs.Min(p => p.StartTime.TotalMilliseconds)));
        CutTo = TimeSpan.FromMilliseconds(_subtitle.Paragraphs.Max(p => p.EndTime.TotalMilliseconds));
        IsCutActive = CutTo > CutFrom;
    }

    /// <summary>
    /// Burns a Blu-ray sup into the video instead of text - the bitmaps as they are, overlapping
    /// lines included (issue #14456). Batch mode takes sup files the same way, per job.
    /// </summary>
    public void InitializeImageSubtitle(string videoFileName, string bluRaySupFileName)
    {
        IsImageSubtitle = true;
        _imageSubtitleFileName = bluRaySupFileName;
        _subtitle = new Subtitle();
        _subtitleFormat = null;
        _previewDirty = true;
        SetVideo(videoFileName);
    }

    private void SetVideo(string videoFileName)
    {
        VideoFileName = videoFileName;
        _inputVideoFileName = videoFileName;

        var fileExists = !string.IsNullOrWhiteSpace(videoFileName) && File.Exists(videoFileName);
        if (fileExists)
        {
            SingleMode();
            VideoFileSize = Utilities.FormatBytesToDisplayFileSize(new FileInfo(videoFileName).Length);
            _ = Task.Run(() =>
            {
                _mediaInfo = FfmpegMediaInfo2.Parse(videoFileName);
                _previewDirty = true;
                Dispatcher.UIThread.Post(() =>
                {
                    // Audio-only files have no video stream (0x0) - keep the configured
                    // resolution instead of overwriting the fields with zeros (issue #11570).
                    if (_mediaInfo.Dimension.Width > 0 && _mediaInfo.Dimension.Height > 0)
                    {
                        VideoWidth = _mediaInfo.Dimension.Width;
                        VideoHeight = _mediaInfo.Dimension.Height;
                    }

                    LoadAudioTracks(_mediaInfo);
                    UseSourceResolution = false;
                });
            });
        }
        else
        {
            BatchMode();
        }
    }

    /// <summary>
    /// Fills the audio track picker, starting on the main window's track when it is one of them.
    /// Without a pick ffmpeg keeps the audio stream with the most channels, so a second track
    /// chosen in the main window never made it into the burned-in video (#17525).
    /// </summary>
    private void LoadAudioTracks(FfmpegMediaInfo2 mediaInfo)
    {
        AudioTracks.Clear();
        var audioNumber = 0;
        foreach (var track in mediaInfo.Tracks.Where(t => t.TrackType == FfmpegTrackType.Audio))
        {
            audioNumber++;
            if (track.StreamIndex < 0)
            {
                // Without ffmpeg's stream index there is nothing to "-map" - leave the pick to ffmpeg.
                AudioTracks.Clear();
                break;
            }

            var language = string.IsNullOrEmpty(track.Language) ? string.Empty : track.Language + " - ";
            AudioTracks.Add(new BurnInAudioTrackItem
            {
                StreamIndex = track.StreamIndex,
                Display = $"#{audioNumber}: {language}{track.TrackInfo}",
            });
        }

        SelectedAudioTrack = AudioTracks.FirstOrDefault(p => p.StreamIndex == _preferredAudioStreamIndex) ?? AudioTracks.FirstOrDefault();
        UpdateAudioTrackPickerVisible();
    }

    private void UpdateAudioTrackPickerVisible()
    {
        IsAudioTrackPickerVisible = !IsBatchMode && AudioTracks.Count > 1;
    }

    partial void OnSelectedAudioTrackChanged(BurnInAudioTrackItem? value)
    {
        CalculateTargetFileBitRate();
    }

    /// <summary>
    /// The audio stream to "-map" for the single video, or -1 to leave it to ffmpeg: in batch
    /// mode, and when there is only one audio track to begin with.
    /// </summary>
    private int GetSelectedAudioStreamIndex()
    {
        return !IsBatchMode && AudioTracks.Count > 1 && SelectedAudioTrack != null
            ? SelectedAudioTrack.StreamIndex
            : -1;
    }

    /// <summary>The track that ends up in the output: the picked one, else the first.</summary>
    private static FfmpegTrackInfo? GetAudioTrack(IEnumerable<FfmpegTrackInfo> tracks, int audioStreamIndex)
    {
        var audioTracks = tracks.Where(p => p.TrackType == FfmpegTrackType.Audio).ToList();
        return audioTracks.FirstOrDefault(p => audioStreamIndex >= 0 && p.StreamIndex == audioStreamIndex) ?? audioTracks.FirstOrDefault();
    }

    private void TimerAnalyzeElapsed(object? sender, ElapsedEventArgs e)
    {
        if (_ffmpegProcess == null || _isClosing)
        {
            return;
        }

        if (_doAbort)
        {
            _timerAnalyze.Stop();
            AbortRun();
            return;
        }

        if (!_ffmpegProcess.HasExited)
        {
            var percentage = (int)Math.Round((double)_processedFrames / JobItems[_jobItemIndex].TotalFrames * 100.0,
                MidpointRounding.AwayFromZero);
            // Cap at 99 while ffmpeg is still running: the frame total can be underestimated
            // (VFR sources), and "100%" that never finishes reads as a hang in bug reports.
            percentage = Math.Clamp(percentage, 0, 99);

            var durationMs = (DateTime.UtcNow.Ticks - _startTicks) / 10_000;
            var msPerFrame = (float)durationMs / _processedFrames;
            var estimatedTotalMs = msPerFrame * JobItems[_jobItemIndex].TotalFrames;
            var estimatedLeft = ProgressHelper.ToProgressTime(estimatedTotalMs - durationMs);

            if (JobItems.Count == 1)
            {
                ProgressText = string.Format(Se.Language.Video.AnalyzingVideoX, percentage, estimatedLeft);
            }
            else
            {
                ProgressText = string.Format(Se.Language.Video.AnalyzingVideoXofY, _jobItemIndex + 1, JobItems.Count, percentage, estimatedLeft);
            }

            return;
        }

        _timerAnalyze.Stop();

        // A failed analyze pass writes no statistics file, so pass 2 could only fail too - it used
        // to run anyway and report whatever was already at the output path.
        if (_ffmpegProcess.ExitCode != 0)
        {
            DeletePassLogFiles();
            ReportFfmpegFailure(JobItems[_jobItemIndex], "Two-pass analyze (pass 1) failed for", Se.Language.General.TwoPassAnalyzeFailedFor);
            return;
        }

        Dispatcher.UIThread.Invoke(async () =>
        {
            // The window may have been closed between pass 1 ending and this running - the
            // timers are disposed by then, and pass 2 would encode on with nothing to stop it.
            if (_isClosing)
            {
                return;
            }

            var jobItem = JobItems[_jobItemIndex];
            var process = await GetFfmpegProcess(jobItem, 2);
            if (process == null)
            {
                // Only a cancelled "ffmpeg parameters" prompt gets here: that ends the run.
                DeletePassLogFiles();
                jobItem.Status = _doAbort ? Se.Language.General.Cancelled : Se.Language.General.Error;
                EndRun();
                return;
            }

            _ffmpegProcess = process;
            StartFfmpegProcess(process, "two-pass encode (pass 2)", true);

            _timerGenerate.Start();
        });
    }

    /// <summary>
    /// Ends an aborted run. Called on the timer thread: ffmpeg is killed first (it keeps the
    /// output file open until it is gone), then the partial output is removed - left on disk it
    /// made the next batch run name its output "_2" - and the row no longer says "Generating".
    /// </summary>
    private void AbortRun()
    {
        if (KillFfmpegProcess() && _ffmpegWritesOutputFile)
        {
            DeletePartialOutputFile();
        }

        DeletePassLogFiles();

        if (_isClosing)
        {
            return;
        }

        // Not on this (timer) thread: the window's PropertyChanged handler for IsGenerating
        // changes MinHeight, which must happen on the UI thread.
        Dispatcher.UIThread.Post(() =>
        {
            if (_jobItemIndex >= 0 && _jobItemIndex < JobItems.Count)
            {
                JobItems[_jobItemIndex].Status = Se.Language.General.Cancelled;
            }

            ProgressText = string.Empty;
            EndRun();
        });
    }

    /// <summary>
    /// Resets the "generating" state when a run is over - done, failed or aborted. UI thread only.
    /// The one-shot "prompt for ffmpeg parameters" flag is reset here and not when Generate()
    /// returns, which is right after the first ffmpeg process was started: pass 2 and every
    /// batch file after the first were never prompted.
    /// </summary>
    partial void OnIsGeneratingChanged(bool value) => _sleepInhibitor.SetActive(value);

    private void EndRun()
    {
        IsGenerating = false;
        ProgressValue = 0;
        PromptForFfmpegParameters = false;
    }

    /// <summary>
    /// Kills a still running ffmpeg and waits briefly for it to go away (it keeps the output
    /// file open until then). Returns true when there was a running process to kill.
    /// </summary>
    private bool KillFfmpegProcess()
    {
        try
        {
            if (_ffmpegProcess == null || _ffmpegProcess.HasExited)
            {
                return false;
            }

#pragma warning disable CA1416
            _ffmpegProcess.Kill(true);
#pragma warning restore CA1416
            _ffmpegProcess.WaitForExit(3000);
            return true;
        }
        catch
        {
            // ignore - it may have exited in between
            return false;
        }
    }

    private void DeletePartialOutputFile()
    {
        if (_jobItemIndex < 0 || _jobItemIndex >= JobItems.Count)
        {
            return;
        }

        var outputFileName = JobItems[_jobItemIndex].OutputVideoFileName;
        if (string.IsNullOrWhiteSpace(outputFileName) || !File.Exists(outputFileName))
        {
            return;
        }

        try
        {
            File.Delete(outputFileName);
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>
    /// Removes the two-pass statistics files ("prefix-0.log", ".mbtree", ".cutree" ...) of the
    /// current job. Best effort - they are in the temp folder.
    /// </summary>
    private void DeletePassLogFiles()
    {
        var prefix = _passLogFilePrefix;
        _passLogFilePrefix = string.Empty;
        if (string.IsNullOrEmpty(prefix))
        {
            return;
        }

        try
        {
            var folder = Path.GetDirectoryName(prefix);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                return;
            }

            foreach (var fileName in Directory.GetFiles(folder, Path.GetFileName(prefix) + "*"))
            {
                try
                {
                    File.Delete(fileName);
                }
                catch
                {
                    // ignore
                }
            }
        }
        catch
        {
            // ignore
        }
    }

    private void TimerGenerateElapsed(object? sender, ElapsedEventArgs e)
    {
        if (_ffmpegProcess == null || _isClosing)
        {
            return;
        }

        if (_doAbort)
        {
            _timerGenerate.Stop();
            AbortRun();
            return;
        }

        if (!_ffmpegProcess.HasExited)
        {
            var percentage = (int)Math.Round((double)_processedFrames / JobItems[_jobItemIndex].TotalFrames * 100.0,
                MidpointRounding.AwayFromZero);
            // Cap at 99 while ffmpeg is still running: the frame total can be underestimated
            // (VFR sources), and "100%" that never finishes reads as a hang in bug reports.
            percentage = Math.Clamp(percentage, 0, 99);

            var durationMs = (DateTime.UtcNow.Ticks - _startTicks) / 10_000;
            var msPerFrame = (float)durationMs / _processedFrames;
            var estimatedTotalMs = msPerFrame * JobItems[_jobItemIndex].TotalFrames;
            var estimatedLeft = ProgressHelper.ToProgressTime(estimatedTotalMs - durationMs);

            if (JobItems.Count == 1)
            {
                ProgressText = string.Format(Se.Language.Video.ReEncodeGeneratingVideoX, percentage, estimatedLeft);
            }
            else
            {
                ProgressText = string.Format(Se.Language.Video.ReEncodeGeneratingVideoXofY, _jobItemIndex + 1, JobItems.Count, percentage, estimatedLeft);
            }

            return;
        }

        _timerGenerate.Stop();
        ProgressValue = 100;
        ProgressText = string.Empty;
        DeletePassLogFiles(); // pass 2 has read them - failed or not, they are of no more use

        var jobItem = JobItems[_jobItemIndex];
        Se.WriteToolsLog($"Burn-in ffmpeg finished with exit code {_ffmpegProcess.ExitCode} for \"{jobItem.OutputVideoFileName}\"");

        // The output file existing is not proof that this run produced it: with an old file at the
        // target path a refused or failed ffmpeg passed the check, and the job was reported as
        // "Done" while the stale file was left untouched (issue #14210).
        if (_ffmpegProcess.ExitCode != 0)
        {
            ReportFfmpegFailure(jobItem, "ffmpeg failed for", Se.Language.General.FfmpegFailedFor);
            return;
        }

        if (!File.Exists(jobItem.OutputVideoFileName))
        {
            ReportFfmpegFailure(jobItem, "Output video file not generated:", Se.Language.General.OutputVideoFileNotGenerated);
            return;
        }

        JobItems[_jobItemIndex].Status = UiUtil.RemoveAccessKey(Se.Language.General.Done);

        Dispatcher.UIThread.Invoke(async () =>
        {
            await ContinueWithNextJobItemOrFinish();
        });
    }

    /// <summary>
    /// Starts the next batch item, or ends the run with the "done" dialog. Called on the UI thread
    /// after an item finished - or was skipped before ffmpeg was ever started.
    /// </summary>
    private async Task ContinueWithNextJobItemOrFinish()
    {
        // Closing the window used to leave the batch running: the next job was started from
        // here, and the "done" dialog below was then shown on a closed window.
        if (_isClosing)
        {
            return;
        }

        ProgressValue = 0;

        if (_jobItemIndex < JobItems.Count - 1)
        {
            await InitAndStartJobItem(_jobItemIndex + 1).ConfigureAwait(false);
            return;
        }

        EndRun();

        var runTime = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - _runStartTicks);
        var elapsed = runTime.TotalHours >= 1
            ? $"{(int)runTime.TotalHours}:{runTime.Minutes:00}:{runTime.Seconds:00}"
            : $"{runTime.Minutes}:{runTime.Seconds:00}";
        var jobItem = JobItems[_jobItemIndex];
        if (JobItems.Count == 1 && jobItem.Status != StatusSkipped)
        {
            await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window!, vm =>
            {
                vm.Initialize(
                    Se.Language.General.VideoFileGenerated,
                    string.Format(Se.Language.General.VideoFileGeneratedX, jobItem.OutputVideoFileName),
                    jobItem.OutputVideoFileName,
                    true,
                    true,
                    elapsed);
            });
        }
        else
        {
            // Batch: one card per video with its own play / show in folder, instead of a plain
            // "file ==> status" message box with no way to reach the output.
            var files = JobItems
                .Select(p => new SavedFileItem(
                    p.OutputVideoFileName,
                    p.Status == UiUtil.RemoveAccessKey(Se.Language.General.Done) && File.Exists(p.OutputVideoFileName),
                    p.Status))
                .ToList();
            var doneCount = files.Count(p => p.IsSuccess);
            var headline = doneCount == files.Count
                ? string.Format(Se.Language.General.XVideosGenerated, doneCount)
                : string.Format(Se.Language.General.XOfYVideosGenerated, doneCount, files.Count);

            await _windowService.ShowDialogAsync<PromptFilesSavedWindow, PromptFilesSavedViewModel>(Window!, vm =>
            {
                vm.Initialize(Se.Language.General.VideoFilesGenerated, headline, files, elapsed);
            });
        }
    }

    /// <summary>
    /// Tells the user that an ffmpeg run failed, and writes the full command line, exit code and
    /// ffmpeg log to the tools log for bug reports.
    /// </summary>
    private void ReportFfmpegFailure(BurnInJobItem jobItem, string reason, string displayReason)
    {
        Se.WriteToolsLog(reason + " " + jobItem.OutputVideoFileName + Environment.NewLine +
                         "ffmpeg: " + _ffmpegProcess!.StartInfo.FileName + Environment.NewLine +
                         "Parameters: " + _ffmpegProcess.StartInfo.Arguments + Environment.NewLine +
                         "OS: " + Environment.OSVersion + Environment.NewLine +
                         "64-bit: " + Environment.Is64BitOperatingSystem + Environment.NewLine +
                         "ffmpeg exit code: " + _ffmpegProcess.ExitCode + Environment.NewLine +
                         "ffmpeg log: " + _log);

        jobItem.Status = Se.Language.General.Error;

        Dispatcher.UIThread.Invoke(async () =>
        {
            // An ffmpeg killed by closing the window "fails" too - there is no window left to
            // show the message on.
            if (_isClosing)
            {
                return;
            }

            await MessageBox.Show(Window!,
                Se.Language.General.UnableToGenerateVideo,
                displayReason + " " + jobItem.OutputVideoFileName + Environment.NewLine + string.Format(Se.Language.General.FfmpegExitCodeX, _ffmpegProcess.ExitCode) + Environment.NewLine + string.Format(Se.Language.General.ParametersX, _ffmpegProcess.StartInfo.Arguments),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);

            EndRun();
        });
    }

    private async Task InitAndStartJobItem(int index)
    {
        if (_isClosing)
        {
            return;
        }

        _startTicks = DateTime.UtcNow.Ticks;
        _jobItemIndex = index;
        var jobItem = JobItems[index];
        var mediaInfo = FfmpegMediaInfo.Parse(jobItem.InputVideoFileName);
        jobItem.TotalFrames = mediaInfo.GetTotalFrames();
        jobItem.TotalSeconds = mediaInfo.Duration.TotalSeconds;
        jobItem.SourceAudioCodec = OutputContainer.GetCodecName(
            GetAudioTrack(mediaInfo.Tracks, jobItem.AudioStreamIndex)?.TrackInfo);

        // With "Cut" on, only the cut range is encoded (-ss/-t below). Measuring the full
        // source made the target-file-size bit rate a fraction of what was asked for, and
        // left the progress bar creeping to a few percent before jumping to Done.
        if (IsCutActive && jobItem.TotalSeconds > 0)
        {
            var cutSeconds = (CutTo - CutFrom).TotalSeconds;
            if (cutSeconds > 0 && cutSeconds < jobItem.TotalSeconds)
            {
                jobItem.TotalFrames = (long)Math.Round(jobItem.TotalFrames * (cutSeconds / jobItem.TotalSeconds));
                jobItem.TotalSeconds = cutSeconds;
            }
        }

        // Batch rows are created with their source size (Add), and the block below only replaces
        // a size that is missing - so the resolution picked in the window never reached a batch
        // item: 4K files with 1280x720 chosen were still encoded with "scale=3840:2160". Set it
        // here, before MakeAssa, which writes PlayResX/Y and the font size from the job's size.
        // With "use source resolution" back on, the block below restores the source size.
        if (IsBatchMode && !UseSourceResolution && VideoWidth is > 0 && VideoHeight is > 0)
        {
            jobItem.Width = VideoWidth.Value;
            jobItem.Height = VideoHeight.Value;
        }

        // Only adopt the source resolution when the user asked for it. Unconditionally copying it
        // threw away an explicitly picked output resolution (e.g. 720p from a 4K source), so the
        // job still encoded at the source size.
        if (mediaInfo.Dimension.Width > 0 && mediaInfo.Dimension.Height > 0 &&
            (UseSourceResolution || jobItem.Width <= 0 || jobItem.Height <= 0))
        {
            jobItem.Width = mediaInfo.Dimension.Width;
            jobItem.Height = mediaInfo.Dimension.Height;
        }
        else if (mediaInfo.Dimension.Width <= 0 || mediaInfo.Dimension.Height <= 0)
        {
            // No video stream to read a resolution from - keep the resolution chosen in the
            // UI and burn the subtitles onto a generated black canvas (issue #11570).
            jobItem.InputIsAudioOnly = mediaInfo.Tracks.Any(p => p.TrackType == FfmpegTrackType.Audio) &&
                                       !mediaInfo.Tracks.Any(p => p.TrackType == FfmpegTrackType.Video);
            if (jobItem.InputIsAudioOnly)
            {
                // The black canvas is generated at 25 fps, so derive the frame count for progress.
                jobItem.TotalFrames = (long)Math.Round(jobItem.TotalSeconds * 25.0);
            }
        }
        // Batch job items survive between Generate clicks, and SetTargetBitRate stores its
        // computed rate here - stale, it would turn a later quality-based run into a silent
        // "-b:v <old rate>" encode with the quality flag dropped.
        jobItem.VideoBitRate = string.Empty;
        jobItem.UseTargetFileSize = UseTargetFileSize;
        // Resolve the per-file target (MB): "match source" derives it from each input file's own
        // size (so a batch of differently-sized videos keeps each output near its source), otherwise
        // the fixed value from the UI is used for every file.
        jobItem.TargetFileSize = UseTargetFileSize
            ? (MatchSourceVideoSize ? GetSourceFileSizeInMb(jobItem.InputVideoFileName) : TargetFileSize ?? 0)
            : 0;
        if (IsBatchMode)
        {
            jobItem.OutputVideoFileName = MakeOutputFileName(jobItem.InputVideoFileName);
        }

        jobItem.AssaSubtitleFileName = MakeAssa(jobItem, jobItem.SubtitleFileName);
        if (jobItem.Status == StatusSkipped)
        {
            // An unreadable subtitle file used to be marked "Skipped" and then encoded anyway,
            // with an empty "ass=" file name that ffmpeg rejects.
            Se.WriteToolsLog($"Burn-in: skipped \"{jobItem.InputVideoFileName}\" - subtitle file \"{jobItem.SubtitleFileName}\" could not be read");
            await ContinueWithNextJobItemOrFinish();
            return;
        }

        jobItem.Status = Se.Language.General.Generating;

        Dispatcher.UIThread.Post(() =>
        {
            if (BatchGrid == null || index >= JobItems.Count)
            {
                return;
            }

            BatchGrid.SelectedItem = jobItem;
            BatchGrid.ScrollIntoView(jobItem);
        });

        bool result;
        if (jobItem.UseTargetFileSize && !IsVideoToolboxEncoder(SelectedVideoEncoding?.Codec))
        {
            result = await RunTwoPassEncoding(jobItem);
            if (result)
            {
                _timerAnalyze.Start();
            }
        }
        else
        {
            // VideoToolbox accepts -pass but writes an empty stats file, so pass 1 only
            // doubles the encode time. Hit the target with single-pass average bit rate
            // instead (#13401).
            result = !jobItem.UseTargetFileSize || SetTargetBitRate(jobItem);

            if (result)
            {
                result = await RunOnePassEncoding(jobItem);
                if (result)
                {
                    _timerGenerate.Start();
                }
            }
        }

        if (!result)
        {
            // No process and no timer running: nothing would ever consume _doAbort or reset the
            // generating state, leaving the dialog stuck with a dead Cancel button. A cancelled
            // "ffmpeg parameters" prompt (_doAbort) ends the run the same way, also for a later
            // batch file.
            DeletePassLogFiles();
            jobItem.Status = _doAbort ? Se.Language.General.Cancelled : Se.Language.General.Error;
            EndRun();
        }
    }

    /// <summary>
    /// VideoToolbox has no working two-pass mode: ffmpeg accepts -pass but the encoder writes
    /// no statistics, so the analyze pass is pure wasted time. These encodes target a file size
    /// with a single-pass average bit rate instead (#13401).
    /// </summary>
    internal static bool IsVideoToolboxEncoder(string? codec)
    {
        return !string.IsNullOrEmpty(codec) && codec.EndsWith("_videotoolbox", StringComparison.Ordinal);
    }

    /// <summary>
    /// Computes the bit rate needed to hit the requested file size and stores it on the job.
    /// Returns false (and tells the user) when the target is too small to encode.
    /// </summary>
    private bool SetTargetBitRate(BurnInJobItem jobItem)
    {
        var bitRate = GetVideoBitRate(jobItem);
        jobItem.VideoBitRate = bitRate.ToString(CultureInfo.InvariantCulture) + "k";

        if (bitRate < 10)
        {
            _ = Dispatcher.UIThread.Invoke(async () =>
            {
                await MessageBox.Show(Window!,
                    Se.Language.General.UnableToGenerateVideo,
                    string.Format(Se.Language.General.BitRateTooLowX, bitRate),
                    MessageBoxButtons.OK);
            });
            return false;
        }

        return true;
    }

    private async Task<bool> RunTwoPassEncoding(BurnInJobItem jobItem)
    {
        if (!SetTargetBitRate(jobItem))
        {
            return false;
        }

        // One statistics file prefix per job, for both passes. Without "-passlogfile" ffmpeg
        // writes "ffmpeg2pass-0.log" (+ ".mbtree"/".cutree") to the process working directory:
        // possibly read-only ("ratecontrol_init: can't open stats file"), shared by two SE
        // instances encoding at the same time, and never cleaned up.
        DeletePassLogFiles();
        _passLogFilePrefix = Path.Combine(Path.GetTempPath(), "se-2pass-" + Guid.NewGuid());

        var process = await GetFfmpegProcess(jobItem, 1);
        if (process == null)
        {
            return false;
        }

        _ffmpegProcess = process;
        StartFfmpegProcess(process, "two-pass analyze (pass 1)", false);

        return true;
    }

    /// <summary>
    /// Adds "-passlogfile" right after the "-pass N" the generator wrote. It is an output option,
    /// so it cannot simply be put in front of the arguments. The search starts after the input
    /// file name, so a video called "my -pass 1 clip.mkv" is left alone.
    /// </summary>
    internal static string AddPassLogFile(string ffmpegParameters, string inputVideoFileName, string pass, string passLogFilePrefix)
    {
        if (string.IsNullOrEmpty(pass) || string.IsNullOrEmpty(passLogFilePrefix))
        {
            return ffmpegParameters;
        }

        var searchFrom = 0;
        var inputIndex = string.IsNullOrEmpty(inputVideoFileName) ? -1 : ffmpegParameters.IndexOf(inputVideoFileName, StringComparison.Ordinal);
        if (inputIndex >= 0)
        {
            searchFrom = inputIndex + inputVideoFileName.Length;
        }

        var passArgument = " -pass " + pass + " ";
        var index = ffmpegParameters.IndexOf(passArgument, searchFrom, StringComparison.Ordinal);
        if (index < 0)
        {
            return ffmpegParameters;
        }

        return ffmpegParameters.Insert(index + passArgument.Length, $"-passlogfile \"{passLogFilePrefix}\" ");
    }

    // Source file size in whole MB (>= 1), used when "match source video size" is enabled.
    private static long GetSourceFileSizeInMb(string videoFileName)
    {
        try
        {
            var bytes = new FileInfo(videoFileName).Length;
            return Math.Max(1, (long)Math.Round(bytes / (1024.0 * 1024.0)));
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Codec name of the loaded video's picked (else first) audio track, empty when unknown.</summary>
    private string GetSourceAudioCodec()
    {
        return _mediaInfo == null
            ? string.Empty
            : OutputContainer.GetCodecName(GetAudioTrack(_mediaInfo.Tracks, GetSelectedAudioStreamIndex())?.TrackInfo);
    }

    /// <summary>
    /// True when the audio is really stream-copied for this job - "copy" can be swapped for AAC
    /// when the output container cannot play the source codec (#16980).
    /// </summary>
    private bool IsAudioCopy(BurnInJobItem item)
    {
        return OutputContainer.GetAudioEncodingFor(
            Path.GetExtension(item.OutputVideoFileName),
            SelectedAudioEncoding,
            item.SourceAudioCodec) == OutputContainer.AudioEncodingCopy;
    }

    private bool IsAudioCopy()
    {
        return OutputContainer.GetAudioEncodingFor(
            SelectedVideoExtension,
            SelectedAudioEncoding,
            GetSourceAudioCodec()) == OutputContainer.AudioEncodingCopy;
    }

    private int GetVideoBitRate(BurnInJobItem item)
    {
        if (item.TargetFileSize < 1)
        {
            return 0;
        }

        // An unreadable duration is 0 seconds: the division below gave Infinity, and casting
        // that to int is undefined. 0 gets the caller's "bit rate too low" message instead.
        if (item.TotalSeconds <= 0)
        {
            return 0;
        }

        var audioMb = 0;
        var isAudioCopy = IsAudioCopy(item);
        if (isAudioCopy)
        {
            audioMb = GetAudioFileSizeInMb(item.InputVideoFileName, item.AudioStreamIndex);
        }

        // (MiB * 8192 [converts MiB to kBit]) / video seconds = kBit/s total bitrate
        var bitRate = (int)Math.Round(((double)item.TargetFileSize - audioMb) * 8192.0 / item.TotalSeconds);
        if (!isAudioCopy && !string.IsNullOrWhiteSpace(SelectedAudioBitRate))
        {
            var audioBitRate = int.Parse(SelectedAudioBitRate.RemoveChar('k').TrimEnd());
            bitRate -= audioBitRate;
        }

        return bitRate;
    }

    /// <summary>
    /// The "-ss" / "-t" arguments for the cut range, empty when "Cut" is off (or not a valid range).
    /// The range is on the player's timeline, "-ss" on ffmpeg's (#16966).
    /// </summary>
    private (string CutStart, string CutEnd) GetCutArguments(string videoFileName)
    {
        if (!IsCutActive || CutTo <= CutFrom)
        {
            return (string.Empty, string.Empty);
        }

        var offset = TimeSpan.FromMilliseconds(WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName));
        var playerStart = CutFrom > offset ? CutFrom : offset;
        if (CutTo <= playerStart)
        {
            return (string.Empty, string.Empty);
        }

        var start = playerStart - offset;
        var duration = CutTo - playerStart;
        return ($"-ss {(int)start.TotalHours:00}:{start.Minutes:00}:{start.Seconds:00}.{start.Milliseconds:000}",
                $"-t {(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}.{duration.Milliseconds:000}");
    }

    /// <summary>
    /// Size of the audio that "copy" takes along, measured by stream-copying it to a temp file.
    /// <para>
    /// The temp file is Matroska audio: the ".aac" (ADTS) used before only takes AAC, so AC3/DTS
    /// etc. gave a 0-byte file and the target size was overshot by the whole audio size. With
    /// "Cut" on only the cut range is measured, as only that is encoded - the full audio of a
    /// long movie against a 5-minute cut made the bit rate negative.
    /// </para>
    /// <para>
    /// This blocks while ffmpeg demuxes the file, and the target-size field asks again on every
    /// change, so the result is cached per file + cut range.
    /// </para>
    /// </summary>
    private int GetAudioFileSizeInMb(string videoFileName, int audioStreamIndex)
    {
        if (string.IsNullOrWhiteSpace(videoFileName) || !File.Exists(videoFileName))
        {
            return 0;
        }

        var (cutStart, cutEnd) = GetCutArguments(videoFileName);
        var cacheKey = videoFileName + "|" + cutStart + "|" + cutEnd + "|" + audioStreamIndex.ToString(CultureInfo.InvariantCulture);
        if (_audioSizeInMbCache.TryGetValue(cacheKey, out var cachedMb))
        {
            return cachedMb;
        }

        var ffmpegLocation = Configuration.Settings.General.FFmpegLocation;
        if (!Configuration.IsRunningOnWindows && (string.IsNullOrEmpty(ffmpegLocation) || !File.Exists(ffmpegLocation)))
        {
            ffmpegLocation = "ffmpeg";
        }

        var tempFileName = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".mka");
        try
        {
            // Same shape as the encode: "-ss" seeks the input, "-t" limits the output.
            var seek = string.IsNullOrEmpty(cutStart) ? string.Empty : cutStart + " ";
            var length = string.IsNullOrEmpty(cutEnd) ? string.Empty : cutEnd + " ";
            var map = audioStreamIndex >= 0 ? $"-map 0:{audioStreamIndex.ToString(CultureInfo.InvariantCulture)} " : string.Empty;
            using var process = new Process
            {
                StartInfo =
                {
                    FileName = ffmpegLocation,
                    Arguments = $"-nostdin -y {seek}-i \"{videoFileName}\" {map}{length}-vn -sn -dn -acodec copy \"{tempFileName}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            };

#pragma warning disable CA1416
            _ = process.Start();
#pragma warning restore CA1416
            process.WaitForExit();

            var audioMb = File.Exists(tempFileName)
                ? (int)Math.Round(new FileInfo(tempFileName).Length / 1024.0 / 1024)
                : 0;
            _audioSizeInMbCache[cacheKey] = audioMb;
            return audioMb;
        }
        catch
        {
            return 0;
        }
        finally
        {
            try
            {
                File.Delete(tempFileName);
            }
            catch
            {
                // ignore
            }
        }
    }

    private async Task<bool> RunOnePassEncoding(BurnInJobItem jobItem)
    {
        var process = await GetFfmpegProcess(jobItem);
        if (process == null)
        {
            return false;
        }

        _ffmpegProcess = process;
        StartFfmpegProcess(process, "encode", true);

        return true;
    }

    private async Task<Process?> GetFfmpegProcess(BurnInJobItem jobItem, int? passNumber = null, bool preview = false)
    {
        var pass = string.Empty;
        if (passNumber.HasValue)
        {
            pass = passNumber.Value.ToString(CultureInfo.InvariantCulture);
        }

        var cutStart = string.Empty;
        var cutEnd = string.Empty;
        if (!preview)
        {
            (cutStart, cutEnd) = GetCutArguments(jobItem.InputVideoFileName);
        }

        // The "save as" dialog can end up with another container than the one the audio encoder
        // list was built for, so pick an encoder the actual output file can hold.
        var audioEncoding = OutputContainer.GetAudioEncodingFor(
            Path.GetExtension(jobItem.OutputVideoFileName),
            SelectedAudioEncoding,
            jobItem.SourceAudioCodec);

        var ffmpegParameters = FfmpegGenerator.GenerateHardcodedVideoFile(
            jobItem.InputVideoFileName,
            jobItem.AssaSubtitleFileName,
            jobItem.OutputVideoFileName,
            jobItem.Width,
            jobItem.Height,
            SelectedVideoEncoding.Codec,
            SelectedVideoPreset ?? string.Empty,
            SelectedVideoPixelFormat?.Codec ?? string.Empty,
            SelectedVideoCrf ?? string.Empty,
            audioEncoding,
            AudioIsStereo,
            SelectedAudioSampleRate.Replace("Hz", string.Empty).Trim(),
            SelectedVideoTune ?? string.Empty,
            SelectedAudioBitRate,
            pass,
            jobItem.VideoBitRate,
            cutStart,
            cutEnd,
            jobItem.AudioStreamIndex,
            BurnInLogo,
            jobItem.InputIsAudioOnly,
            jobItem.SubtitleIsImage,
            SelectedMode3D?.Mode ?? Export3DMode.None,
            Math.Clamp(Depth3D ?? 0, Stereo3DImage.MinDepth, Stereo3DImage.MaxDepth));

        // Before the prompt, so the user sees (and can change) where the statistics go.
        ffmpegParameters = AddPassLogFile(ffmpegParameters, jobItem.InputVideoFileName, pass, _passLogFilePrefix);

        if (PromptForFfmpegParameters)
        {
            var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window!, vm =>
            {
                vm.Initialize("ffmpeg parameters", ffmpegParameters, 1000, 200);
            });

            if (!result.OkPressed || string.IsNullOrWhiteSpace(result.Text))
            {
                // The prompt now comes up for every ffmpeg run (pass 2, each batch file), and
                // cancelling any of them aborts the whole run - see the callers.
                _doAbort = true;
                return null;
            }

            ffmpegParameters = result.Text.Trim();
        }

        var workingDirectory = Path.GetDirectoryName(jobItem.AssaSubtitleFileName) ?? string.Empty;
        // Machine-readable progress on stdout ("frame=N" etc.) instead of scraping the
        // human-readable stderr stats, which drift between ffmpeg versions.
        ffmpegParameters = FfmpegProgressTracker.ProgressArguments + " " + ffmpegParameters;

        return FfmpegGenerator.GetProcess(ffmpegParameters, OutputHandler, workingDirectory);
    }

    /// <summary>
    /// Starts an ffmpeg pass with its full command line written to the tools log. Burn-in hangs
    /// and failures were undiagnosable from user reports: the command was only logged on the
    /// missing-output-file path, and a wedged ffmpeg logged nothing at all.
    /// </summary>
    private void StartFfmpegProcess(Process process, string stage, bool writesOutputFile)
    {
        Se.WriteToolsLog($"Burn-in {stage}: \"{process.StartInfo.FileName}\" {process.StartInfo.Arguments}");

        // Progress belongs to this process only: the start time was not reset for pass 2, so its
        // time estimate included all of pass 1, and the frame count of the previous pass / batch
        // file was shown until the first "frame=" line of the new one.
        _startTicks = DateTime.UtcNow.Ticks;
        _processedFrames = 0;
        _ffmpegWritesOutputFile = writesOutputFile;
#pragma warning disable CA1416 // Validate platform compatibility
        process.Start();
#pragma warning restore CA1416 // Validate platform compatibility
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    private void OutputHandler(object sendingProcess, DataReceivedEventArgs outLine)
    {
        if (string.IsNullOrWhiteSpace(outLine.Data))
        {
            return;
        }

        if (FfmpegProgressTracker.TryGetFrame(outLine.Data, out var frame))
        {
            _processedFrames = frame;
            ProgressValue = _processedFrames * 100.0 / JobItems[_jobItemIndex].TotalFrames;
            return;
        }

        // Keep the twice-a-second "-progress" key/value spam out of the user-facing log.
        if (FfmpegProgressTracker.IsProgressLine(outLine.Data))
        {
            return;
        }

        _log?.AppendLine(outLine.Data);
    }

    private ObservableCollection<BurnInJobItem> GetCurrentVideoAsJobItems(string outputVideoFileName)
    {
        var subtitle = new Subtitle(_subtitle);

        // Tracked so the file is swept when the window closes - and not GetTempFileName() plus an
        // extension, which leaked the empty tmpXXXX.tmp it creates on top of the file written
        // (#13332).
        var subtitleFileName = IsImageSubtitle
            ? _imageSubtitleFileName
            : _subtitleFormat is { Name: AdvancedSubStationAlpha.NameOfFormat }
                ? _tempSubtitleFiles.Write(subtitle, new AdvancedSubStationAlpha())
                : _tempSubtitleFiles.Write(subtitle, new SubRip());

        _mediaInfo = FfmpegMediaInfo2.Parse(VideoFileName);

        _previewDirty = true;
        if (_mediaInfo.Dimension.Width > 0 && _mediaInfo.Dimension.Height > 0 &&
            (UseSourceResolution || VideoWidth is null or <= 0 || VideoHeight is null or <= 0))
        {
            VideoWidth = _mediaInfo.Dimension.Width;
            VideoHeight = _mediaInfo.Dimension.Height;
        }

        var jobItem = new BurnInJobItem(VideoFileName, VideoWidth ?? 0, VideoHeight ?? 0)
        {
            InputVideoFileName = VideoFileName,
            OutputVideoFileName = outputVideoFileName,
            UseTargetFileSize = UseTargetFileSize,
            TargetFileSize = TargetFileSize ?? 0,
            SourceAudioCodec = GetSourceAudioCodec(),
            AudioStreamIndex = GetSelectedAudioStreamIndex(),
        };
        jobItem.AddSubtitleFileName(subtitleFileName);

        return new ObservableCollection<BurnInJobItem>(new[] { jobItem });
    }

    /// <summary>
    /// True when the file is a text subtitle without a single line: an empty .srt (what the
    /// current subtitle is written as when nothing is loaded) or a format that parses to no
    /// paragraphs. Unreadable files are not "empty" - they are skipped by <see cref="MakeAssa"/>.
    /// </summary>
    private static bool HasNoSubtitleLines(string subtitleFileName)
    {
        if (string.IsNullOrWhiteSpace(subtitleFileName) || !File.Exists(subtitleFileName) || FileUtil.IsBluRaySup(subtitleFileName))
        {
            return false;
        }

        try
        {
            if (string.IsNullOrWhiteSpace(File.ReadAllText(subtitleFileName)))
            {
                return true;
            }

            var subtitle = Subtitle.Parse(subtitleFileName);
            return subtitle != null && subtitle.Paragraphs.Count == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Converts the job's subtitle to the ASSA file ffmpeg burns in, marking the job "Skipped"
    /// when the subtitle cannot be read. Batch rows survive between Generate clicks, so the
    /// status is reset first: a row skipped in one run (missing subtitle) whose subtitle was
    /// picked afterwards must not be skipped again because of its stale status.
    /// </summary>
    internal string MakeAssa(BurnInJobItem jobItem, string subtitleFileName)
    {
        jobItem.Status = StatusWaiting;

        if (string.IsNullOrWhiteSpace(subtitleFileName) || !File.Exists(subtitleFileName))
        {
            jobItem.Status = StatusSkipped;
            return string.Empty;
        }

        jobItem.SubtitleIsImage = FileUtil.IsBluRaySup(subtitleFileName);
        if (jobItem.SubtitleIsImage)
        {
            // The bitmaps are overlaid as they are (see FfmpegGenerator): nothing to style or
            // convert, and a cut is applied by offsetting the input rather than rewriting the file.
            return subtitleFileName;
        }

        if (HasNoSubtitleLines(subtitleFileName))
        {
            // Nothing to burn in - the user confirmed this in Generate. An empty file name makes
            // FfmpegGenerator leave the "ass" filter out, so the video is only re-encoded (#14777).
            return string.Empty;
        }

        var isAssa = subtitleFileName.EndsWith(".ass", StringComparison.OrdinalIgnoreCase);

        var subtitle = Subtitle.Parse(subtitleFileName);
        if (subtitle == null)
        {
            // Not a subtitle format we know: Parse returns null, and everything below
            // dereferences it. TransparentSubtitlesViewModel skips the job the same way.
            jobItem.Status = StatusSkipped;
            return string.Empty;
        }

        subtitle = GetSubtitleBasedOnCut(subtitle, jobItem.InputVideoFileName);

        AssaCentisecondTiming.FloorToCentiseconds(subtitle); // first frame kept, issue #15520

        if (subtitle.OriginalFormat is NetflixImsc11Japanese || NetflixImsc11JapaneseToAss.HasJapaneseMarkup(subtitle))
        {
            // Furigana, bouten and vertical writing become extra positioned render lines - burning
            // in the raw tags would put them on screen as literal text (issue #13861). Lambda Cap
            // decodes to the same markup (issue #14165).
            var japaneseAssaFileName = _tempSubtitleFiles.GetFileName(".ass");
            File.WriteAllText(japaneseAssaFileName, NetflixImsc11JapaneseToAss.Convert(subtitle, jobItem.Width, jobItem.Height));
            return japaneseAssaFileName;
        }

        if (!isAssa)
        {
            foreach (var s in subtitle.Paragraphs)
            {
                foreach (var effect in _selectedEffects)
                {
                    var fontSize = CalculateFontSize(jobItem.Width, jobItem.Height, FontFactor ?? 0);
                    var durationMs = (int)(s.Duration.TotalMilliseconds);
                    // This job's dimensions, not the UI's: the effects emit absolute ASSA
                    // coordinates that are resolved against the PlayResX/Y written from
                    // jobItem below, so a batch item of another size placed text wrongly.
                    s.Text = effect.ApplyEffect(s.Text, jobItem.Width, jobItem.Height, fontSize, durationMs);
                }
            }

            SetStyleForNonAssa(subtitle, jobItem.Width, jobItem.Height);
        }

        return _tempSubtitleFiles.Write(subtitle, new AdvancedSubStationAlpha());
    }

    // The "-ss" input seek makes ffmpeg restart timestamps at zero, so the burned-in
    // subtitle must be limited to the cut window and shifted accordingly (same as
    // TransparentSubtitlesViewModel.GetSubtitleBasedOnCut). Without a cut the output starts at
    // ffmpeg's zero, which is the video's timeline offset on the player's timeline (#16966).
    private Subtitle GetSubtitleBasedOnCut(Subtitle inputSubtitle, string videoFileName)
    {
        var offsetMs = (double)WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName);
        if (!IsCutActive)
        {
            return offsetMs > 0 ? ShiftToOutput(inputSubtitle, offsetMs, double.MaxValue, offsetMs) : inputSubtitle;
        }

        return ShiftToOutput(inputSubtitle, CutFrom.TotalMilliseconds, CutTo.TotalMilliseconds, Math.Max(CutFrom.TotalMilliseconds, offsetMs));
    }

    /// <summary>The lines inside [fromMs, toMs], clipped to it, moved back by <paramref name="outputStartMs"/>.</summary>
    private static Subtitle ShiftToOutput(Subtitle inputSubtitle, double fromMs, double toMs, double outputStartMs)
    {
        var subtitle = new Subtitle
        {
            Header = inputSubtitle.Header, // keep ASSA styles + PlayRes
            Footer = inputSubtitle.Footer,
            OriginalFormat = inputSubtitle.OriginalFormat, // MakeAssa checks it (Netflix Japanese)
        };

        fromMs = Math.Max(fromMs, outputStartMs);
        foreach (var p in inputSubtitle.Paragraphs)
        {
            if (p.EndTime.TotalMilliseconds > fromMs &&
                p.StartTime.TotalMilliseconds < toMs)
            {
                var paragraph = new Paragraph(p);
                paragraph.StartTime.TotalMilliseconds = Math.Max(paragraph.StartTime.TotalMilliseconds, fromMs);
                paragraph.EndTime.TotalMilliseconds = Math.Min(paragraph.EndTime.TotalMilliseconds, toMs);
                subtitle.Paragraphs.Add(paragraph);
            }
        }

        subtitle.AddTimeToAllParagraphs(TimeSpan.FromMilliseconds(-outputStartMs));

        return subtitle;
    }

    private void SetStyleForNonAssa(Subtitle sub, int width, int height)
    {
        sub.Header = AdvancedSubStationAlpha.DefaultHeader;
        var style = AdvancedSubStationAlpha.GetSsaStyle("Default", sub.Header);
        style.FontSize = CalculateFontSize(width, height, FontFactor ?? 0);
        style.Bold = FontIsBold;
        style.FontName = SelectedFontName;
        style.Background = FontShadowColor.ToSKColor();
        style.Primary = FontTextColor.ToSKColor();
        style.Outline = FontOutlineColor.ToSKColor();
        style.OutlineWidth = SelectedFontOutline ?? 0;
        style.ShadowWidth = SelectedFontShadowWidth ?? 0;
        style.Spacing = SelectedFontSpacing ?? 0;
        style.Alignment = SelectedFontAlignment.Code;
        style.MarginLeft = FontMarginHorizontal ?? 0;
        style.MarginRight = FontMarginHorizontal ?? 0;
        style.MarginVertical = FontMarginVertical ?? 0;

        if (SelectedFontBoxType.BoxType == FontBoxType.None)
        {
            style.BorderStyle = "0"; // bo box
        }
        else if (SelectedFontBoxType.BoxType == FontBoxType.BoxPerLine)
        {
            style.BorderStyle = "3"; // box - per line
        }
        else
        {
            style.BorderStyle = "4"; // box - multi line
        }

        sub.Header =
            AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(sub.Header,
                new List<SsaStyle> { style });
        sub.Header = AdvancedSubStationAlpha.AddTagToHeader("PlayResX",
            "PlayResX: " + width.ToString(CultureInfo.InvariantCulture), "[Script Info]", sub.Header);
        sub.Header = AdvancedSubStationAlpha.AddTagToHeader("PlayResY",
            "PlayResY: " + height.ToString(CultureInfo.InvariantCulture), "[Script Info]", sub.Header);
    }

    private string MakeOutputFileName(string videoFileName)
    {
        var nameNoExt = Path.GetFileNameWithoutExtension(videoFileName);
        var ext = VideoExtensions.Contains(SelectedVideoExtension) ? SelectedVideoExtension : ".mkv";

        var suffix = Se.Settings.Video.BurnIn.BurnInSuffix;

        // Decide the folder once: the collision loop below did not check that the output folder
        // exists, unlike the first candidate - so with a missing folder the first name went to
        // the video's folder and "_2" to a folder that is not there, which ffmpeg cannot write to.
        var useOutputFolder = Se.Settings.Video.BurnIn.UseOutputFolder &&
                              !string.IsNullOrEmpty(Se.Settings.Video.BurnIn.OutputFolder) &&
                              Directory.Exists(Se.Settings.Video.BurnIn.OutputFolder);
        var outputFolder = useOutputFolder
            ? Se.Settings.Video.BurnIn.OutputFolder
            : Path.GetDirectoryName(videoFileName) ?? Path.GetTempPath();

        return MediaOutputPath.Available(outputFolder, nameNoExt, suffix, ext);
    }

    public static int CalculateFontSize(int videoWidth, int videoHeight, double factor, int minSize = 8, int maxSize = 2000)
    {
        factor = Math.Clamp(factor, 0, 1);

        // Calculate the diagonal resolution
        var diagonalResolution = Math.Sqrt(videoWidth * videoWidth + videoHeight * videoHeight);

        // Calculate base size (when factor is 0.5)
        var baseSize = diagonalResolution * 0.019; // around 2% of diagonal as base size

        // Apply logarithmic scaling
        var scaleFactor = Math.Pow(maxSize / baseSize, 2 * (factor - 0.5));
        var fontSize = (int)Math.Round(baseSize * scaleFactor);

        // Clamp the font size between minSize and maxSize
        return Math.Clamp(fontSize, minSize, maxSize);
    }

    [RelayCommand]
    private async Task ShowLogo()
    {
        if (Window == null || VideoWidth == null || VideoHeight == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BurnInLogoWindow, BurnInLogoViewModel>(Window!, vm =>
        {
            vm.BurnInLogo = BurnInLogo.Clone();
            vm.Initialize(VideoFileName, VideoWidth.Value, VideoHeight.Value);
        });

        if (result != null && result.OkPressed)
        {
            BurnInLogo = result.BurnInLogo;
            UpdateLogoInfo();
        }
    }

    private void UpdateLogoInfo()
    {
        if (string.IsNullOrEmpty(BurnInLogo.LogoFileName))
        {
            LogoInfo = string.Empty;
        }
        else
        {
            var fileName = Path.GetFileName(BurnInLogo.LogoFileName);
            LogoInfo = $"{fileName} @ ({BurnInLogo.X}, {BurnInLogo.Y})";
        }
    }

    [RelayCommand]
    private async Task PromptFfmpegParametersAndGenerate()
    {
        if (Window == null)
        {
            return;
        }

        var msg = GetValidationError();
        if (!string.IsNullOrEmpty(msg))
        {
            await MessageBox.Show(Window!, Se.Language.General.Error, msg, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // Generate() returns as soon as the first ffmpeg process is started, so resetting the flag
        // here meant only that one was prompted: with a target file size the edits went to pass 1
        // (which writes to the null device), and in batch mode to the first file only. The flag
        // now stays on until the run ends (EndRun) - here only when no run was started at all.
        PromptForFfmpegParameters = true;
        await Generate();
        if (!IsGenerating)
        {
            PromptForFfmpegParameters = false;
        }
    }

    [RelayCommand]
    private async Task Help()
    {
        var codec = SelectedVideoEncoding.Codec;

        if (codec == "libx265")
        {
            await Window!.Launcher.LaunchUriAsync(new Uri("http://trac.ffmpeg.org/wiki/Encode/H.265"));
        }
        else if (codec == "libvpx-vp9")
        {
            await Window!.Launcher.LaunchUriAsync(new Uri("http://trac.ffmpeg.org/wiki/Encode/VP9"));
        }
        else if (codec is "h264_nvenc" or "hevc_nvenc")
        {
            await Window!.Launcher.LaunchUriAsync(new Uri("https://trac.ffmpeg.org/wiki/HWAccelIntro"));
        }
        else if (codec == "prores_ks")
        {
            await Window!.Launcher.LaunchUriAsync(new Uri("https://ottverse.com/ffmpeg-convert-to-apple-prores-422-4444-hq"));
        }
        else if (codec.Contains("av1"))
        {
            await Window!.Launcher.LaunchUriAsync(new Uri("https://trac.ffmpeg.org/wiki/Encode/AV1"));
        }
        else
        {
            await Window!.Launcher.LaunchUriAsync(new Uri("http://trac.ffmpeg.org/wiki/Encode/H.264"));
        }
    }

    [RelayCommand]
    private async Task Add()
    {
        // The batch list must not change during a run: _jobItemIndex points into it, from the
        // timer and the ffmpeg reader threads too.
        if (IsGenerating)
        {
            return;
        }

        var fileNames = await _fileHelper.PickOpenVideoFiles(Window!, Se.Language.General.AddVideoFiles);
        if (fileNames == null || fileNames.Length == 0)
        {
            return;
        }

        await AddFiles(fileNames);
    }

    /// <summary>
    /// Adds video files to the batch list - from Add... and from files dropped on the list.
    /// </summary>
    internal async Task AddFiles(string[] fileNames)
    {
        if (IsGenerating)
        {
            return;
        }

        var error = false;

        foreach (var fileName in fileNames)
        {
            var mediaInfo = FfmpegMediaInfo.Parse(fileName);
            var fileInfo = new FileInfo(fileName);

            if (mediaInfo.Duration == null || mediaInfo.Dimension.Width == 0 || mediaInfo.Dimension.Height == 0)
            {
                error = true;
            }
            else
            {

                var jobItem = new BurnInJobItem(fileName, mediaInfo.Dimension.Width, mediaInfo.Dimension.Height)
                {
                    OutputVideoFileName = MakeOutputFileName(fileName),
                    TotalFrames = mediaInfo.GetTotalFrames(),
                    TotalSeconds = mediaInfo.Duration.TotalSeconds,
                    Width = mediaInfo.Dimension.Width,
                    Height = mediaInfo.Dimension.Height,
                    Size = Utilities.FormatBytesToDisplayFileSize(fileInfo.Length),
                    Resolution = mediaInfo.Dimension.ToString(),
                };
                jobItem.AddSubtitleFileName(TryGetSubtitleFileName(fileName));

                Dispatcher.UIThread.Invoke(() => { JobItems.Add(jobItem); });
            }
        }

        if (error)
        {
            await MessageBox.Show(Window!,
                    Se.Language.General.UnableToGetVideoInfo,
                    Se.Language.General.FileSkippedNoVideoInfo,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
        }
    }

    [RelayCommand]
    private async Task OpenOutputFolder()
    {
        await _folderHelper.OpenFolder(Window!, Se.Settings.Video.BurnIn.OutputFolder);
    }

    [RelayCommand]
    private void Remove()
    {
        // Removing a row during a run shifted the indexes: Done/Error landed on the wrong row and
        // the next job was skipped.
        if (IsGenerating)
        {
            return;
        }

        if (SelectedJobItem == null)
        {
            return;
        }

        var idx = JobItems.IndexOf(SelectedJobItem);
        JobItems.Remove(SelectedJobItem);

        // Keep a selection so repeated Remove clicks keep working down the list.
        SelectedJobItem = JobItems.Count > 0 ? JobItems[Math.Clamp(idx, 0, JobItems.Count - 1)] : null;
    }

    [RelayCommand]
    private void Clear()
    {
        // Clearing during a run made JobItems[_jobItemIndex] throw in OutputHandler, on the
        // process reader thread.
        if (IsGenerating)
        {
            return;
        }

        JobItems.Clear();
    }

    [RelayCommand]
    private async Task PickSubtitle()
    {
        if (SelectedJobItem == null || IsGenerating)
        {
            return;
        }

        // The text formats plus Blu-ray sup, whose bitmaps are burned in as they are.
        var patterns = FileHelper.GetOpenSubtitleExtensions(false).Select(p => "*" + p).Append("*.sup").ToList();
        var fileNames = await _fileHelper.PickOpenFiles(Window!, Se.Language.General.OpenSubtitleFileTitle, Se.Language.General.SubtitleFiles, patterns, Se.Language.General.AllFiles, ["*"], folderKey: LastOpenFolders.Subtitles);
        var fileName = fileNames.FirstOrDefault();
        if (!string.IsNullOrEmpty(fileName))
        {
            SelectedJobItem.SubtitleFileName = fileName;
            SelectedJobItem.SubtitleFileNameShort = Path.GetFileName(fileName);
        }
    }

    [RelayCommand]
    private async Task OutputProperties()
    {
        await _windowService.ShowDialogAsync<BurnInSettingsWindow, BurnInSettingsViewModel>(Window!);
        UpdateOutputProperties();
    }

    [RelayCommand]
    private async Task BrowseResolution()
    {
        var result = await _windowService.ShowDialogAsync<BurnInResolutionPickerWindow, BurnInResolutionPickerViewModel>(Window!);
        if (!result.OkPressed || result.SelectedResolution == null)
        {
            return;
        }

        if (result.SelectedResolution.ItemType == ResolutionItemType.PickResolution)
        {
            var videoFileName = await _fileHelper.PickOpenVideoFile(Window!, Se.Language.General.OpenVideoFileTitle, lastOpenedFilePath: string.IsNullOrEmpty(VideoFileName) ? _subtitle.FileName : VideoFileName);
            if (string.IsNullOrWhiteSpace(videoFileName))
            {
                return;
            }

            var mediaInfo = FfmpegMediaInfo2.Parse(videoFileName);
            VideoWidth = mediaInfo.Dimension.Width;
            VideoHeight = mediaInfo.Dimension.Height;
            UseSourceResolution = false;
        }
        else if (result.SelectedResolution.ItemType == ResolutionItemType.UseSource)
        {
            UseSourceResolution = true;
        }
        else if (result.SelectedResolution.ItemType == ResolutionItemType.Resolution)
        {
            UseSourceResolution = false;
            VideoWidth = result.SelectedResolution.Width;
            VideoHeight = result.SelectedResolution.Height;
        }

        SaveSettings();
    }

    [RelayCommand]
    private async Task BrowseCutFrom()
    {
        var result = await _windowService.ShowDialogAsync<SelectVideoPositionWindow, SelectVideoPositionViewModel>(Window!, vm =>
        {
            vm.Initialize(VideoFileName);
        });

        if (!result.OkPressed)
        {
            return;
        }

        CutFrom = TimeSpan.FromSeconds((long)Math.Round(result.PositionInSeconds, MidpointRounding.AwayFromZero));
    }

    [RelayCommand]
    private async Task BrowseCutTo()
    {
        var result = await _windowService.ShowDialogAsync<SelectVideoPositionWindow, SelectVideoPositionViewModel>(Window!, vm =>
        {
            vm.Initialize(VideoFileName);
        });

        if (!result.OkPressed)
        {
            return;
        }

        CutTo = TimeSpan.FromSeconds((long)Math.Round(result.PositionInSeconds, MidpointRounding.AwayFromZero));
    }

    [RelayCommand]
    private async Task Generate()
    {
        if (Window == null)
        {
            return;
        }

        var msg = GetValidationError();
        if (!string.IsNullOrEmpty(msg))
        {
            await MessageBox.Show(Window!, Se.Language.General.Error, msg, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (IsCutActive && CutFrom >= CutTo)
        {
            await MessageBox.Show(Window!,
                Se.Language.General.CutSettingsError,
                Se.Language.General.CutEndMustBeAfterCutStart,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);

            return;
        }

        if (!IsBatchMode)
        {
            var nameNoExt = Path.GetFileNameWithoutExtension(VideoFileName);
            var path = Path.GetDirectoryName(VideoFileName) ?? string.Empty;
            var ext = VideoExtensions.Contains(SelectedVideoExtension) ? SelectedVideoExtension : ".mkv";

            var suggestedFileName = MediaOutputPath.Available(path, nameNoExt, string.Empty, ext);

            // Offer all supported containers in the "Save as type" dropdown, with the selected one first (the default).
            var fileTypes = VideoExtensions
                .OrderByDescending(p => p == ext)
                .Select(p => (p.TrimStart('.'), p))
                .ToList();

            var outputVideoFileName = await _fileHelper.PickSaveFile(Window!, fileTypes, suggestedFileName, Se.Language.General.SaveVideoAsVideoTitle);
            if (string.IsNullOrEmpty(outputVideoFileName))
            {
                return;
            }

            if (VideoFileName.Equals(outputVideoFileName, StringComparison.OrdinalIgnoreCase))
            {
                await MessageBox.Show(Window!,
                    Se.Language.General.OutputFileError,
                    Se.Language.General.OutputVideoMustDifferFromInput,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            JobItems = GetCurrentVideoAsJobItems(outputVideoFileName);
        }

        if (IsBatchMode && JobItems.Count == 0)
        {
            await Add();

            if (IsBatchMode && JobItems.Count == 0)
            {
                return;
            }
        }

        if (JobItems.Count == 0)
        {
            return;
        }

        // check that all jobs have subtitles
        foreach (var jobItem in JobItems)
        {
            if (string.IsNullOrWhiteSpace(jobItem.SubtitleFileName))
            {
                await MessageBox.Show(Window!,
                    Se.Language.General.MissingSubtitle,
                    Se.Language.General.AddSubtitleToAllBatchItems,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);

                return;
            }
        }

        // A subtitle without lines is most likely a mistake (nothing loaded yet), but it can also
        // be a deliberate re-encode/cut with no text - so ask instead of failing in ffmpeg (#14777).
        var emptySubtitleCount = JobItems.Count(p => HasNoSubtitleLines(p.SubtitleFileName));
        if (emptySubtitleCount > 0)
        {
            var prompt = IsBatchMode
                ? string.Format(Se.Language.Video.BurnIn.NoSubtitlesInXItemsGenerateAnyway, emptySubtitleCount)
                : Se.Language.Video.BurnIn.NoSubtitlesGenerateAnyway;
            var answer = await MessageBox.Show(Window!, Se.Language.General.Warning, prompt, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        _doAbort = false;
        _log.Clear();
        IsGenerating = true;
        _processedFrames = 0;
        ProgressValue = 0;
        SaveSettings();

        _runStartTicks = DateTime.UtcNow.Ticks;
        await InitAndStartJobItem(0);
    }

    private void LoadSettings()
    {
        var settings = Se.Settings.Video.BurnIn;
        FontFactor = settings.FontFactor;
        FontIsBold = settings.FontBold;
        SelectedFontOutline = settings.OutlineWidth;
        SelectedFontShadowWidth = settings.ShadowWidth;
        SelectedFontSpacing = settings.NonAssaSpacing;
        // Guard the fallback the way the constructor does: assigning a font that is not
        // in FontNames nulls the ComboBox selection, and the TwoWay binding then writes
        // that null back over the saved font name.
        SelectedFontName = FontNames.FirstOrDefault(p => p == settings.FontName) ?? FontNames[0];
        FontTextColor = settings.NonAssaTextColor.FromHexToColor();
        FontOutlineColor = settings.NonAssaOutlineColor.FromHexToColor();
        FontBoxColor = settings.NonAssaBoxColor.FromHexToColor();
        FontShadowColor = settings.NonAssaShadowColor.FromHexToColor();
        FontFixRtl = settings.NonAssaFixRtlUnicode;
        SelectedFontAlignment = FontAlignments.First(p => p.Code == settings.NonAssaAlignment);
        OutputFolder = settings.OutputFolder;
        UseOutputFolderVisible = settings.UseOutputFolder;
        UseSourceFolderVisible = !settings.UseOutputFolder;
        UseSourceResolution = settings.UseSourceResolution;
        SelectedMode3D = Modes3D.FirstOrDefault(p => p.Mode == settings.Mode3D) ?? Modes3D[0];
        Depth3D = Math.Clamp(settings.Depth3D, Stereo3DImage.MinDepth, Stereo3DImage.MaxDepth);

        FontMarginHorizontal = (int)settings.NonAssaMarginHorizontal;
        FontMarginVertical = (int)settings.NonAssaMarginVertical;
        SelectedFontBoxType = FontBoxTypes.FirstOrDefault(p => (int)p.BoxType == settings.NonAssaBoxType) ?? FontBoxTypes[0];

        SelectedVideoEncoding = VideoEncodings.FirstOrDefault(p => p.Codec == settings.Encoding)
                                ?? VideoEncodings.FirstOrDefault(p => p.Codec == SeVideoBurnIn.DefaultEncoding)
                                ?? VideoEncodings[0];
        FillPixelFormats(SelectedVideoEncoding.Codec, settings.PixelFormat);
        FillPreset(SelectedVideoEncoding.Codec);
        FillTune(SelectedVideoEncoding.Codec);
        FillCrf(SelectedVideoEncoding.Codec);
        var preset = VideoPresetOptions.Migrate(SelectedVideoEncoding.Codec, settings.Preset);
        if (!string.IsNullOrEmpty(preset) && VideoPresets.Contains(preset))
        {
            SelectedVideoPreset = preset;
        }

        // A stored preset that was one of the removed aliases carries a tuning mode of its own
        // ("lossless" was not just a speed), and settings written before the tune list existed
        // have nothing to say about it - so the alias decides in that case.
        var tune = VideoPresetOptions.MigrateTune(SelectedVideoEncoding.Codec, settings.Preset);
        if (string.IsNullOrEmpty(tune))
        {
            tune = settings.Tune;
        }

        if (!string.IsNullOrEmpty(tune) && VideoTunes.Contains(tune))
        {
            SelectedVideoTune = tune;
        }

        // AMF qualities used to be stored as numbers ("0".."10"); the list now holds the names
        // ffmpeg accepts, so a stored number is mapped to the name that meant the same.
        var crf = VideoPresetOptions.MigrateAmfQuality(SelectedVideoEncoding.Codec, settings.Crf);
        if (!string.IsNullOrEmpty(crf) && VideoCrf.Contains(crf))
        {
            SelectedVideoCrf = crf;
        }

        // Extension first: it decides which audio encoders the container can take.
        FillVideoExtensions(SelectedVideoEncoding.Codec, settings.OutputExtension);
        FillAudioEncodings(SelectedVideoExtension, settings.AudioEncoding);

        AudioIsStereo = settings.AudioForceStereo;
        SelectedAudioSampleRate = AudioSampleRates.FirstOrDefault(p => p.Replace("Hz", string.Empty).Trim() == settings.AudioSampleRate) ?? AudioSampleRates[1];
        SelectedAudioBitRate = AudioBitRates.Contains(settings.AudioBitRate) ? settings.AudioBitRate : AudioBitRates[2];

        UseTargetFileSize = settings.TargetFileSize;
        TargetFileSize = settings.TargetFileSizeMb;
        MatchSourceVideoSize = settings.TargetFileSizeMatchSource;
        PromptForFfmpegParameters = false; // one-shot, never restored from settings

        var effectsAsStringArray = settings.Effects?.Split(',') ?? [];
        _selectedEffects = BurnInEffectItem.List().Where(p => effectsAsStringArray.Contains(p.Name)).ToList();
        _previewDirty = true;
        DisplayEffect = string.Join(", ", _selectedEffects.Select(p => p.Name));
    }

    private void SaveSettings()
    {
        var settings = Se.Settings.Video.BurnIn;
        settings.FontFactor = FontFactor ?? 0;
        settings.FontBold = FontIsBold;
        settings.OutlineWidth = SelectedFontOutline ?? 0;
        settings.ShadowWidth = SelectedFontShadowWidth ?? 0;
        settings.NonAssaSpacing = SelectedFontSpacing ?? 0;
        settings.FontName = SelectedFontName;
        settings.NonAssaTextColor = FontTextColor.FromColorToHex();
        settings.NonAssaOutlineColor = FontOutlineColor.FromColorToHex();
        settings.NonAssaBoxColor = FontBoxColor.FromColorToHex();
        settings.NonAssaShadowColor = FontShadowColor.FromColorToHex();
        settings.NonAssaFixRtlUnicode = FontFixRtl;
        settings.NonAssaAlignment = SelectedFontAlignment.Code;
        settings.UseSourceResolution = UseSourceResolution;
        settings.Mode3D = SelectedMode3D?.Mode ?? Export3DMode.None;
        settings.Depth3D = Depth3D ?? 0;
        settings.NonAssaMarginHorizontal = FontMarginHorizontal ?? 0;
        settings.NonAssaMarginVertical = FontMarginVertical ?? 0;
        settings.NonAssaBoxType = (int)SelectedFontBoxType.BoxType;

        settings.Encoding = SelectedVideoEncoding.Codec;
        settings.Preset = SelectedVideoPreset ?? string.Empty;
        settings.Tune = SelectedVideoTune ?? string.Empty;
        settings.Crf = SelectedVideoCrf ?? string.Empty;
        settings.PixelFormat = SelectedVideoPixelFormat?.Codec ?? string.Empty;

        settings.AudioEncoding = SelectedAudioEncoding;
        settings.AudioForceStereo = AudioIsStereo;
        settings.AudioSampleRate = SelectedAudioSampleRate.Replace("Hz", string.Empty).Trim();
        settings.AudioBitRate = SelectedAudioBitRate;

        settings.OutputExtension = SelectedVideoExtension;

        settings.TargetFileSize = UseTargetFileSize;
        settings.TargetFileSizeMb = TargetFileSize ?? 0;
        settings.TargetFileSizeMatchSource = MatchSourceVideoSize;
        // Deliberately not persisted: PromptForFfmpegParameters is a one-shot set by the
        // "Prompt for ffmpeg params and generate" menu item. Saving it made the plain
        // Generate button prompt forever, with no UI to turn it back off.

        settings.Effects = string.Join(",", _selectedEffects.Select(p => p.Name).Distinct());

        Se.SaveSettings();
    }

    /// <summary>The depth moves the two eyes' copies apart, so it needs a 3D mode.</summary>
    partial void OnSelectedMode3DChanged(Export3DModeDisplay value)
    {
        IsDepth3DEnabled = value?.Mode is not (null or Export3DMode.None);
    }

    [RelayCommand]
    private void SingleMode()
    {
        IsBatchMode = false;
        IsSingleModeVisible = false;
        UpdateAudioTrackPickerVisible();

        var isAssa = _subtitleFormat is { Name: AdvancedSubStationAlpha.NameOfFormat };
        ShowAssaOnlyBox = isAssa;
        UpdateNonAssaPreview();
    }

    [RelayCommand]
    private void BatchMode()
    {
        IsBatchMode = true;
        UpdateAudioTrackPickerVisible();

        // A batch starts out on "use source resolution", which is what it has always done: the
        // size in the window used to be ignored for batch items. Now that it is applied, the
        // size left over from the last single video must not be what every file of a batch is
        // scaled to - only a resolution picked while in batch mode is.
        UseSourceResolution = true;
        IsSingleModeVisible = !string.IsNullOrEmpty(_inputVideoFileName);
        ShowAssaOnlyBox = false;
        UpdateNonAssaPreview();
    }

    [RelayCommand]
    private void Ok()
    {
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

    [RelayCommand]
    private async Task ShowEffects()
    {
        var result = await _windowService.ShowDialogAsync<BurnInEffectWindow, BurnInEffectViewModel>(Window!, vm =>
        {
            vm.Initialize(VideoFileName, _selectedEffects);
        });

        if (!result.OkPressed)
        {
            return;
        }

        _selectedEffects = result.SelectedEffects.ToList();

        _previewDirty = true;
        DisplayEffect = string.Join(", ", _selectedEffects.Select(p => p.Name));
    }

    private string GetValidationError()
    {
        if (Window == null)
        {
            return "Window is null";
        }

        if (FontFactor == null)
        {
            return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Font factor");
        }

        if (FontFactor < 0.1)
        {
            return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Font factor");
        }

        if (SelectedFontOutline == null)
        {
            return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Font outline width");
        }


        if (SelectedFontShadowWidth == null)
        {
            return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Font shadow width");
        }

        if (FontMarginHorizontal == null)
        {
            return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Font margin horizontal");
        }

        if (FontMarginVertical == null)
        {
            return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Font margin vertical");
        }

        if (VideoWidth == null || VideoWidth <= 1)
        {
            return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Video width");
        }

        if (VideoHeight == null || VideoHeight <= 1)
        {
            return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Video height");
        }

        if (UseTargetFileSize)
        {
            if (TargetFileSize == null || TargetFileSize < 1)
            {
                return string.Format(Se.Language.General.PleaseEnterAValidValueForX, "Target file size");
            }
        }

        return string.Empty;
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            // Same as the Cancel button: while generating, Escape aborts the run instead of
            // closing the window on top of a running ffmpeg.
            e.Handled = true;
            Cancel();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/burn-in");
        }
    }

    private static string TryGetSubtitleFileName(string fileName)
    {
        var srt = Path.ChangeExtension(fileName, ".srt");
        if (File.Exists(srt))
        {
            return srt;
        }

        var assa = Path.ChangeExtension(fileName, ".ass");
        if (File.Exists(assa))
        {
            return assa;
        }

        var sup = Path.ChangeExtension(fileName, ".sup");
        if (File.Exists(sup))
        {
            return sup;
        }

        var dir = Path.GetDirectoryName(fileName);
        if (string.IsNullOrEmpty(dir))
        {
            return string.Empty;
        }

        var searchPath = Path.GetFileNameWithoutExtension(fileName);
        var files = Directory.GetFiles(dir, searchPath + "*");
        var subtitleExtensions = SubtitleFormat.AllSubtitleFormats.Select(p => p.Extension).Distinct();
        foreach (var ext in subtitleExtensions)
        {
            foreach (var file in files)
            {
                if (file.EndsWith(ext, StringComparison.InvariantCultureIgnoreCase))
                {
                    return file;
                }
            }
        }

        return string.Empty;
    }

    internal void VideoEncodingChanged(object? sender, SelectionChangedEventArgs e)
    {
        VideoEncodingChanged();
    }

    private void VideoEncodingChanged()
    {
        if (_loading)
        {
            return;
        }

        FillPixelFormats(SelectedVideoEncoding.Codec);
        FillPreset(SelectedVideoEncoding.Codec);
        FillTune(SelectedVideoEncoding.Codec);
        FillCrf(SelectedVideoEncoding.Codec);
        FillVideoExtensions(SelectedVideoEncoding.Codec);
    }

    internal void VideoExtensionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        FillAudioEncodings(SelectedVideoExtension);
    }

    /// <summary>
    /// Keeps the output extension list to the containers the chosen video codec can be muxed into
    /// (e.g. VP9 can go to WebM but not to MPEG-TS), and follows up with the audio encoders that
    /// the resulting container accepts.
    /// </summary>
    private void FillVideoExtensions(string videoCodec, string? preferredExtension = null)
    {
        var wanted = preferredExtension ?? SelectedVideoExtension;
        var items = OutputContainer.GetExtensions(videoCodec);

        VideoExtensions.Clear();
        VideoExtensions.AddRange(items);
        SelectedVideoExtension = !string.IsNullOrEmpty(wanted) && items.Contains(wanted) ? wanted : items[0];

        FillAudioEncodings(SelectedVideoExtension);
    }

    private void FillAudioEncodings(string extension, string? preferredAudioEncoding = null)
    {
        var wanted = OutputContainer.MigrateAudioEncoding(preferredAudioEncoding ?? SelectedAudioEncoding);
        var items = OutputContainer.GetAudioEncodings(extension);

        AudioEncodings.Clear();
        AudioEncodings.AddRange(items);
        SelectedAudioEncoding = !string.IsNullOrEmpty(wanted) && items.Contains(wanted) ? wanted : items[0];
    }

    /// <summary>
    /// Keeps the pixel format list to the formats the chosen encoder can actually take. ffmpeg
    /// does not fail on an unsupported "-pix_fmt", it auto-selects another one - so a 10-bit pick
    /// for nvenc used to write an 8-bit file without saying so.
    /// </summary>
    private void FillPixelFormats(string videoCodec, string? preferredPixelFormat = null)
    {
        var wanted = PixelFormatItem.Migrate(videoCodec, preferredPixelFormat ?? SelectedVideoPixelFormat?.Codec);
        var items = PixelFormatItem.GetPixelFormats(videoCodec);

        VideoPixelFormats.Clear();
        VideoPixelFormats.AddRange(items);
        SelectedVideoPixelFormat = items.FirstOrDefault(p => p.Codec == wanted) ?? items[0];
    }

    /// <summary>
    /// The nvenc tuning modes, empty for every other encoder. The row is hidden when there is
    /// nothing to pick, so the dialog does not grow a dead field for e.g. libx264.
    /// </summary>
    private void FillTune(string videoCodec)
    {
        var previousTune = SelectedVideoTune;
        SelectedVideoTune = null;

        var items = VideoPresetOptions.GetTunes(videoCodec);

        VideoTunes.Clear();
        VideoTunes.AddRange(items);
        IsVideoTuneVisible = items.Count > 1;
        SelectedVideoTune = previousTune != null && VideoTunes.Contains(previousTune) ? previousTune : items[0];
    }

    private void FillPreset(string videoCodec)
    {
        VideoPresetText = Se.Language.General.Preset;
        var previousPreset = SelectedVideoPreset;
        SelectedVideoPreset = null;

        var items = new List<string>
        {
            "ultrafast",
            "superfast",
            "veryfast",
            "faster",
            "fast",
            "medium",
            "slow",
            "slower",
            "veryslow",
        };

        var defaultItem = "medium";

        if (VideoPresetOptions.IsNvenc(videoCodec))
        {
            items = VideoPresetOptions.GetNvencPresets();
        }
        else if (videoCodec == "h264_qsv" || videoCodec == "hevc_qsv")
        {
            items = new List<string>
            {
                "veryfast",
                "faster",
                "fast",
                "medium",
                "slow",
                "slower",
                "veryslow",
            };
        }
        else if (videoCodec == "h264_amf")
        {
            items = new List<string> { string.Empty };
        }
        else if (videoCodec == "hevc_amf")
        {
            items = new List<string> { string.Empty };
        }
        else if (videoCodec == "libvpx-vp9")
        {
            items = new List<string> { string.Empty };
        }
        else if (videoCodec is "h264_videotoolbox" or "hevc_videotoolbox")
        {
            // VideoToolbox has no "preset" option at all - passing one only makes ffmpeg warn.
            items = new List<string> { string.Empty };
        }
        else if (videoCodec is "prores_ks" or "prores_videotoolbox")
        {
            items = new List<string>
            {
                "proxy",
                "lt",
                "standard",
                "hq",
                "4444",
                "4444xq",
            };

            defaultItem = "standard";

            VideoPresetText = Se.Language.General.Profile;
        }
        else if (videoCodec.Contains("av1"))
        {
            items = new List<string>
            {
                "",
                "1",
                "2",
                "3",
                "4",
                "5",
                "6",
                "7",
                "8",
                "9",
                "10",
                "11",
                "12",
                "13",
            };

            defaultItem = string.Empty;

            VideoPresetText = Se.Language.General.Preset;
        }

        VideoPresets.Clear();
        VideoPresets.AddRange(items);
        previousPreset = VideoPresetOptions.Migrate(videoCodec, previousPreset);
        if (!string.IsNullOrEmpty(previousPreset) && VideoPresets.Contains(previousPreset))
        {
            SelectedVideoPreset = previousPreset;
        }
        else if (VideoPresets.Contains(defaultItem))
        {
            SelectedVideoPreset = defaultItem;
        }
    }

    public void FillCrf(string videoCodec)
    {
        var previousCrf = SelectedVideoCrf;
        SelectedVideoCrf = null;
        VideoCrfText = Se.Language.Video.BurnIn.Crf;
        VideoCrfHint = string.Empty;

        var items = new List<string> { " " };

        if (videoCodec == "libx265")
        {
            for (var i = 0; i < 51; i++)
            {
                items.Add(i.ToString(CultureInfo.InvariantCulture));
            }

            VideoCrf.Clear();
            VideoCrf.AddRange(items);
            SelectedVideoCrf = "28";
        }
        else if (videoCodec == "libvpx-vp9")
        {
            for (var i = 4; i <= 63; i++)
            {
                items.Add(i.ToString(CultureInfo.InvariantCulture));
            }

            VideoCrf.Clear();
            VideoCrf.AddRange(items);
            SelectedVideoCrf = "10";
        }
        else if (videoCodec == "h264_nvenc" ||
                 videoCodec == "hevc_nvenc")
        {
            for (var i = 0; i <= 51; i++)
            {
                items.Add(i.ToString(CultureInfo.InvariantCulture));
            }

            VideoCrfText = "CQ";
            VideoCrfHint = "0=best quality, 51=best speed";
            VideoCrf.Clear();
            VideoCrf.AddRange(items);
            SelectedVideoCrf = null;
        }
        else if (VideoPresetOptions.IsAmf(videoCodec))
        {
            // Named values, not a number - see VideoPresetOptions.GetAmfQualities.
            VideoCrfText = Se.Language.General.Quality;
            VideoCrf.Clear();
            VideoCrf.AddRange(VideoPresetOptions.GetAmfQualities());
            SelectedVideoCrf = null;
        }
        else if (videoCodec is "h264_qsv" or "hevc_qsv")
        {
            // QSV has no "crf" option at all: ffmpeg took the value, logged "Codec AVOption crf
            // ... has not been used for any stream" and encoded with its default CQP, so the
            // quality picked here did nothing. The QSV knob is "-global_quality".
            for (var i = 1; i <= 51; i++)
            {
                items.Add(i.ToString(CultureInfo.InvariantCulture));
            }

            VideoCrfText = Se.Language.General.Quality;
            VideoCrfHint = "1=best quality, 51=best speed";
            VideoCrf.Clear();
            VideoCrf.AddRange(items);
            SelectedVideoCrf = "23";
        }
        else if (videoCodec is "h264_videotoolbox" or "hevc_videotoolbox")
        {
            // VideoToolbox knows no CRF; quality is "-q:v 1-100" and runs the other way round
            // (higher is better). It also requires Apple silicon - on Intel Macs ffmpeg errors
            // out with "qscale not available for encoder", so leave it unset by default and let
            // ffmpeg pick a bitrate.
            for (var i = 1; i <= 100; i++)
            {
                items.Add(i.ToString(CultureInfo.InvariantCulture));
            }

            VideoCrfText = Se.Language.General.Quality;
            VideoCrfHint = "1=lowest quality, 100=best quality (Apple silicon only)";
            VideoCrf.Clear();
            VideoCrf.AddRange(items);
            SelectedVideoCrf = null;
        }
        else if (videoCodec.Contains("av1"))
        {
            for (var i = 0; i <= 63; i++)
            {
                items.Add(i.ToString(CultureInfo.InvariantCulture));
            }
            VideoCrf.Clear();
            VideoCrf.AddRange(items);
            SelectedVideoCrf = "30";
        }
        else if (videoCodec is "prores_ks" or "prores_videotoolbox")
        {
            items = new List<string>();
            VideoCrf.Clear();
            VideoCrf.AddRange(items);
        }
        else
        {
            for (var i = 17; i <= 28; i++)
            {
                items.Add(i.ToString(CultureInfo.InvariantCulture));
            }

            VideoCrf.Clear();
            VideoCrf.AddRange(items);
            SelectedVideoCrf = "23";
        }

        previousCrf = VideoPresetOptions.MigrateAmfQuality(videoCodec, previousCrf);
        if (!string.IsNullOrWhiteSpace(previousCrf) && VideoCrf.Contains(previousCrf))
        {
            SelectedVideoCrf = previousCrf;
        }
    }

    private void UpdateOutputProperties()
    {
        if (Se.Settings.Video.BurnIn.UseOutputFolder &&
            string.IsNullOrWhiteSpace(Se.Settings.Video.BurnIn.OutputFolder))
        {
            // Output-folder mode is on but no folder is configured - fall back to the source folder.
            Se.Settings.Video.BurnIn.UseOutputFolder = false;
        }

        UseSourceFolderVisible = !Se.Settings.Video.BurnIn.UseOutputFolder;
        UseOutputFolderVisible = Se.Settings.Video.BurnIn.UseOutputFolder;
        OutputFolder = Se.Settings.Video.BurnIn.OutputFolder;
    }

    public void BoxTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        BoxTypeChanged();
    }

    private void BoxTypeChanged()
    {
        if (SelectedFontBoxType.BoxType == FontBoxType.None)
        {
            FontOutlineText = Se.Language.General.Outline;
            FontShadowText = Se.Language.General.Shadow;
        }

        if (SelectedFontBoxType.BoxType == FontBoxType.OneBox)
        {
            FontOutlineText = Se.Language.General.Outline;
            FontShadowText = Se.Language.General.Box;
        }

        if (SelectedFontBoxType.BoxType == FontBoxType.BoxPerLine)
        {
            FontOutlineText = Se.Language.General.Box;
            FontShadowText = Se.Language.General.Shadow;
        }

        UpdateNonAssaPreview();
    }

    private int _previewRequestId;

    private void UpdateNonAssaPreview()
    {
        if (_loading || IsImageSubtitle || !string.IsNullOrEmpty(GetValidationError()))
        {
            return;
        }

        if (_subtitleFormat is { Name: AdvancedSubStationAlpha.NameOfFormat } && !IsBatchMode)
        {
            ImagePreview = new SKBitmap(1, 1, true).ToAvaloniaBitmap();
            return;
        }

        // Render the preview with ffmpeg/libass (same engine as the generated video), debounced
        // as the numeric up/downs fire on every tick. Falls back to the Skia approximation if
        // ffmpeg is unavailable.
        var requestId = System.Threading.Interlocked.Increment(ref _previewRequestId);
        var width = VideoWidth ?? 0;
        var height = VideoHeight ?? 0;
        if (width < 16 || height < 16)
        {
            width = 1920;
            height = 1080;
        }

        Task.Run(async () =>
        {
            await Task.Delay(150);
            if (requestId != _previewRequestId)
            {
                return;
            }

            var previewSubtitle = new Subtitle();
            previewSubtitle.Paragraphs.Add(new Paragraph("This is a test", 0, 2000));
            SetStyleForNonAssa(previewSubtitle, width, height);

            SKBitmap? bitmap = null;
            try
            {
                bitmap = NonAssaPreviewRenderer.Render(previewSubtitle, width, height);
            }
            catch
            {
                // Fall back to the Skia preview below
            }

            if (requestId != _previewRequestId)
            {
                bitmap?.Dispose();
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (requestId != _previewRequestId)
                {
                    bitmap?.Dispose();
                    return;
                }

                if (bitmap != null)
                {
                    ImagePreview = bitmap.CropTransparentColors().ToAvaloniaBitmap();
                }
                else
                {
                    UpdateNonAssaPreviewSkia();
                }
            });
        });
    }

    private void UpdateNonAssaPreviewSkia()
    {
        var text = "This is a test";


        var fontSize = (float)CalculateFontSize(VideoWidth ?? 0, VideoHeight ?? 0, FontFactor ?? 0);
        SKBitmap bitmap;

        if (SelectedFontBoxType.BoxType == FontBoxType.BoxPerLine)
        {
            bitmap = TextToImageGenerator.GenerateImageWithPadding(
                text,
                SelectedFontName,
                fontSize,
                FontIsBold,
                FontTextColor.ToSKColor(),
                FontShadowColor.ToSKColor(),
                FontOutlineColor.ToSKColor(),
                FontOutlineColor.ToSKColor(),
                0,
                (float)(SelectedFontShadowWidth ?? 0));

            if (SelectedFontShadowWidth > 0)
            {
                bitmap = TextToImageGenerator.AddShadowToBitmap(bitmap, (int)Math.Round(SelectedFontShadowWidth ?? 0, MidpointRounding.AwayFromZero), FontShadowColor.ToSKColor());
            }
        }
        else if (SelectedFontBoxType.BoxType == FontBoxType.OneBox)
        {
            bitmap = TextToImageGenerator.GenerateImageWithPadding(
                text,
                SelectedFontName,
                fontSize,
                FontIsBold,
                FontTextColor.ToSKColor(),
                FontOutlineColor.ToSKColor(),
                FontShadowColor.ToSKColor(),
                FontShadowColor.ToSKColor(),
                (float)(SelectedFontOutline ?? 0),
                0,
                1.0f,
                (int)Math.Round(SelectedFontShadowWidth ?? 0));
        }
        else // FontBoxType.None
        {
            bitmap = TextToImageGenerator.GenerateImageWithPadding(
                text,
                SelectedFontName,
                fontSize,
                FontIsBold,
                FontTextColor.ToSKColor(),
                FontOutlineColor.ToSKColor(),
                FontShadowColor.ToSKColor(),
                SKColors.Transparent,
                (float)(SelectedFontOutline ?? 0),
                (float)(SelectedFontShadowWidth ?? 0));
        }

        ImagePreview = bitmap.CropTransparentColors().ToAvaloniaBitmap();
    }

    partial void OnFontTextColorChanged(Color value) => UpdateNonAssaPreview();
    partial void OnFontOutlineColorChanged(Color value) => UpdateNonAssaPreview();
    partial void OnFontShadowColorChanged(Color value) => UpdateNonAssaPreview();
    partial void OnSelectedFontBoxTypeChanged(FontBoxItem value) => BoxTypeChanged();

    internal void ComboBoxChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateNonAssaPreview();
    }

    internal void NumericUpDownChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        UpdateNonAssaPreview();
    }

    internal void ParameterChanged()
    {
        UpdateNonAssaPreview();
    }

    private int GetVideoBitRate()
    {
        // In "match source" mode the preview uses the loaded file's own size; otherwise the fixed MB.
        var targetMb = MatchSourceVideoSize ? GetSourceFileSizeInMb(VideoFileName) : TargetFileSize ?? 0;
        if (targetMb < 1)
        {
            return 0;
        }

        if (_mediaInfo == null || _mediaInfo.Duration == null || _mediaInfo.Duration.TotalSeconds <= 0)
        {
            return 0; // Avoid division by zero
        }

        // With "Cut" on only the cut range is encoded - same as InitAndStartJobItem, and what the
        // audio size below is measured for.
        var totalSeconds = _mediaInfo.Duration.TotalSeconds;
        if (IsCutActive)
        {
            var cutSeconds = (CutTo - CutFrom).TotalSeconds;
            if (cutSeconds > 0 && cutSeconds < totalSeconds)
            {
                totalSeconds = cutSeconds;
            }
        }

        var audioMb = 0;
        var isAudioCopy = IsAudioCopy();
        if (isAudioCopy)
        {
            audioMb = GetAudioFileSizeInMb(_inputVideoFileName, GetSelectedAudioStreamIndex());
        }

        // (MiB * 8192 [converts MiB to kBit]) / video seconds = kBit/s total bitrate
        var bitRate = (int)Math.Round(((double)targetMb - audioMb) * 8192.0 / totalSeconds);
        if (!isAudioCopy && !string.IsNullOrWhiteSpace(SelectedAudioBitRate))
        {
            var audioBitRate = int.Parse(SelectedAudioBitRate.RemoveChar('k').TrimEnd());
            bitRate -= audioBitRate;
        }

        return bitRate;
    }


    internal void CalculateTargetFileBitRate()
    {
        TargetVideoBitRateInfo = string.Empty;

        if (!UseTargetFileSize || _mediaInfo == null ||
            (!MatchSourceVideoSize && (TargetFileSize == null || TargetFileSize < 1)))
        {
            return;
        }

        var videoBitRate = GetVideoBitRate();
        if (videoBitRate <= 0)
        {
            return;
        }

        var isAudioCopy = IsAudioCopy();
        var separateAudio = !isAudioCopy && !string.IsNullOrWhiteSpace(SelectedAudioBitRate);
        var audioBitRate = 0;
        if (separateAudio)
        {
            audioBitRate = int.Parse(SelectedAudioBitRate.RemoveChar('k').TrimEnd());
        }

        if (isAudioCopy)
        {
            var audioTrack = GetAudioTrack(_mediaInfo.Tracks, GetSelectedAudioStreamIndex());
            if (audioTrack?.BitRate > 0)
            {
                audioBitRate = audioTrack.BitRate / 1024;
            }
            else
            {
                return;
            }
        }

        TargetVideoBitRateInfo = string.Format(Se.Language.Video.BurnIn.TotalBitRateX, $"{(videoBitRate + audioBitRate):#,###,##0}k");
        if (separateAudio)
        {
            TargetVideoBitRateInfo += $" ({videoBitRate:#,###,##0}k + {audioBitRate:#,###,##0}k)";
        }
    }

    internal void NumericUpDownTargetFileSizeChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        CalculateTargetFileBitRate();
    }

    internal void CheckBoxTargetFileChanged()
    {
        CalculateTargetFileBitRate();
    }

    partial void OnMatchSourceVideoSizeChanged(bool value)
    {
        CalculateTargetFileBitRate();
    }

    internal void Loaded()
    {
        Dispatcher.UIThread.Post(LoadVideoPreview);
        _ = Task.Run(RemoveUnsupportedVideoEncodings);
    }

    /// <summary>
    /// Hides the video encoders the running ffmpeg was not built with. The list in
    /// <see cref="VideoEncodingItem.VideoEncodings"/> is what the platform *could* have, not
    /// what this ffmpeg actually has: the Flatpak bundles an ffmpeg without x265, NVENC, AMF or
    /// QSV, and distro packages differ again, so picking one of those started a job that only
    /// failed at encode time with "Unknown encoder".
    /// <para>
    /// The probe launches ffmpeg, so it runs off the UI thread and applies its result afterwards;
    /// the window opens with the full list for the few milliseconds that takes. A probe that fails
    /// changes nothing (see <see cref="VideoEncodingItem.GetUnsupported"/>).
    /// </para>
    /// </summary>
    private void RemoveUnsupportedVideoEncodings()
    {
        var available = FfmpegHelper.GetAvailableEncoders();

        Dispatcher.UIThread.Post(() =>
        {
            var unsupported = VideoEncodingItem.GetUnsupported(VideoEncodings, available);
            if (unsupported.Count == 0)
            {
                return;
            }

            // Re-point the selection before removing anything: dropping the selected item from the
            // ComboBox's ItemsSource makes it null its SelectedItem, and the TwoWay binding writes
            // that null straight back into SelectedVideoEncoding.
            if (unsupported.Contains(SelectedVideoEncoding))
            {
                SelectedVideoEncoding = VideoEncodings.First(p => !unsupported.Contains(p));
                VideoEncodingChanged();
            }

            foreach (var item in unsupported)
            {
                VideoEncodings.Remove(item);
            }

            Se.WriteToolsLog("Burn-in: hid video encoders missing from ffmpeg: " +
                             string.Join(", ", unsupported.Select(p => p.Codec)));
        });
    }

    /// <summary>
    /// Builds the ASSA text for the live preview from the current style/effect settings.
    /// This mirrors <see cref="MakeAssa"/> but is independent of the burn-in job pipeline
    /// so it can run while the user is still tweaking settings.
    /// </summary>
    internal string? GeneratePreviewAssaText()
    {
        if (_subtitle.Paragraphs.Count == 0)
        {
            return null;
        }

        var width = VideoWidth ?? _mediaInfo?.Dimension.Width ?? 1920;
        var height = VideoHeight ?? _mediaInfo?.Dimension.Height ?? 1080;

        var subtitle = new Subtitle(_subtitle, false);
        if (_subtitleFormat is NetflixImsc11Japanese || NetflixImsc11JapaneseToAss.HasJapaneseMarkup(subtitle))
        {
            return NetflixImsc11JapaneseToAss.Convert(subtitle, width, height);
        }

        var isAssa = _subtitleFormat is { Name: AdvancedSubStationAlpha.NameOfFormat };
        if (!isAssa)
        {
            foreach (var s in subtitle.Paragraphs)
            {
                foreach (var effect in _selectedEffects)
                {
                    var fontSize = CalculateFontSize(width, height, FontFactor ?? 0);
                    var durationMs = (int)s.Duration.TotalMilliseconds;
                    s.Text = effect.ApplyEffect(s.Text, width, height, fontSize, durationMs);
                }
            }

            SetStyleForNonAssa(subtitle, width, height);
        }

        var assa = new AdvancedSubStationAlpha();
        return assa.ToText(subtitle, string.Empty);
    }

    private async void LoadVideoPreview()
    {
        if (VideoPlayerControl == null ||
            string.IsNullOrWhiteSpace(VideoFileName) ||
            !File.Exists(VideoFileName))
        {
            return;
        }

        try
        {
            await VideoPlayerControl.Open(VideoFileName);
            await VideoPlayerControl.WaitForPlayersReadyAsync();
            SetActivePreviewPlayer(VideoPlayerControl.VideoPlayer, alreadyHasSubtitle: false);

            if (IsImageSubtitle)
            {
                // mpv shows the sup as it is - there are no settings to restyle it with, so no
                // preview timer either.
                LoadImageSubtitlePreview(VideoPlayerControl);
                return;
            }

            // Seek to the first subtitle so the user immediately sees styled text.
            if (_subtitle.Paragraphs.Count > 0)
            {
                VideoPlayerControl.SetPosition(_subtitle.Paragraphs[0].StartTime.TotalSeconds + 0.05);
            }

            StartPreviewTimer();
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to start burn-in video preview");
        }
    }

    private void LoadImageSubtitlePreview(VideoPlayerControl control)
    {
        if (_previewPlayer is not LibMpvDynamicPlayer mpv || !File.Exists(_imageSubtitleFileName))
        {
            return;
        }

        mpv.SubAdd(_imageSubtitleFileName);
        _isPreviewSubtitleLoaded = true;

        // Seek to the first subtitle so the user immediately sees it, as the text preview does.
        var first = BluRaySupParser.ParseBluRaySup(_imageSubtitleFileName, new StringBuilder()).FirstOrDefault();
        if (first != null)
        {
            control.SetPosition(first.StartTimeCode.TotalSeconds + 0.05);
        }
    }

    private void StartPreviewTimer()
    {
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _previewTimer.Tick += (_, _) =>
        {
            var player = _previewPlayer;
            if (player is not (LibMpvDynamicPlayer or FfmpegPlayer) || _loading)
            {
                return;
            }

            if (!_previewDirty)
            {
                return;
            }

            _previewDirty = false;

            string? assaText;
            try
            {
                assaText = GeneratePreviewAssaText();
            }
            catch
            {
                _previewDirty = true;
                return; // ignore transient errors while the user is editing settings
            }

            if (string.IsNullOrEmpty(assaText) || assaText == _oldPreviewAssa)
            {
                return;
            }

            _oldPreviewAssa = assaText;
            if (player is FfmpegPlayer ffmpeg)
            {
                // The ffmpeg player has no subtitle renderer: it draws the lines itself, in the
                // style of the preview ASSA (font, size, colors, outline, alignment, margin).
                var previewSubtitle = new Subtitle();
                new AdvancedSubStationAlpha().LoadSubtitle(previewSubtitle, assaText.SplitToLines(), null);
                ffmpeg.PreviewSubtitle = FfmpegPreviewSubtitle.BuildStyled(previewSubtitle);
                return;
            }

            var mpv = (LibMpvDynamicPlayer)player;
            File.WriteAllText(_tempPreviewAssaFileName, assaText);
            if (!_isPreviewSubtitleLoaded)
            {
                _isPreviewSubtitleLoaded = true;
                mpv.SubAdd(_tempPreviewAssaFileName);
            }
            else
            {
                mpv.SubReload();
            }
        };
        _previewTimer.Start();
    }

    /// <summary>
    /// Points the live-preview timer at a specific player (the embedded one or the
    /// fullscreen one). Forces a refresh on the next tick so the styled subtitle is
    /// (re)applied to the now-active player.
    /// </summary>
    private void SetActivePreviewPlayer(IVideoPlayer? player, bool alreadyHasSubtitle)
    {
        _previewPlayer = player;
        _isPreviewSubtitleLoaded = alreadyHasSubtitle;
        _oldPreviewAssa = string.Empty;
        _previewDirty = true;
    }

    /// <summary>
    /// Any view-model property may feed the styled preview (font, colors, margins, effects,
    /// video size, subtitle format ...), so every change marks it dirty except the pure
    /// output/progress properties that the generate/analyze timers write themselves.
    /// </summary>
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (!PreviewNeutralProperties.Contains(e.PropertyName ?? string.Empty))
        {
            _previewDirty = true;
        }
    }

    private static readonly HashSet<string> PreviewNeutralProperties =
    [
        nameof(ProgressText),
        nameof(ProgressValue),
        nameof(IsGenerating),
        nameof(ImagePreview),
        nameof(SelectedJobItem),
        nameof(JobItems),
        nameof(VideoFileSize),
        nameof(TargetVideoBitRateInfo),
        nameof(VideoCrfHint),
    ];

    [RelayCommand]
    private void PreviewFullScreen()
    {
        var control = VideoPlayerControl;
        if (control == null || control.IsFullScreen ||
            string.IsNullOrWhiteSpace(VideoFileName) || !File.Exists(VideoFileName) ||
            _fullScreenVideoPlayerControl != null)
        {
            return;
        }

        control.VideoPlayer.Pause();
        var position = control.Position;
        var volume = control.Volume;

        // Mirror the main window: use a separate fullscreen player rather than
        // reparenting the embedded one (avoids airspace/reparent issues).
        _fullScreenVideoPlayerControl = InitVideoPlayer.MakeVideoPlayer();
        _fullScreenVideoPlayerControl.IsFullScreen = true;

        var fullScreenWindow = new FullScreenVideoWindow(
            _fullScreenVideoPlayerControl,
            VideoFileName,
            string.Empty,
            position,
            volume,
            () =>
            {
                var fs = _fullScreenVideoPlayerControl;
                _fullScreenVideoPlayerControl = null;
                if (fs != null)
                {
                    control.SetPosition(fs.Position);
                }

                // The embedded player kept its file + subtitle loaded, so reload (not re-add).
                SetActivePreviewPlayer(control.VideoPlayer, alreadyHasSubtitle: true);
            });
        fullScreenWindow.Show(Window!);

        // Once the fullscreen player has opened the file, route the preview to it so
        // style/effect changes keep updating live while fullscreen.
        var fsControl = _fullScreenVideoPlayerControl;
        Dispatcher.UIThread.Post(async () =>
        {
            await fsControl.WaitForPlayersReadyAsync();
            if (_fullScreenVideoPlayerControl == fsControl) // still fullscreen (not closed in the meantime)
            {
                SetActivePreviewPlayer(fsControl.VideoPlayer, alreadyHasSubtitle: false);
                if (IsImageSubtitle)
                {
                    LoadImageSubtitlePreview(fsControl);
                }
            }
        });
    }

    /// <summary>
    /// Closing while generating (title-bar X) never goes through Cancel, so ffmpeg was left
    /// encoding in the background, in batch mode the timer went on starting the remaining jobs
    /// with no window, and the final message box targeted a closed window. Stop the timers, kill
    /// ffmpeg and drop the partial output it leaves.
    /// </summary>
    internal void OnClosing()
    {
        _isClosing = true;
        _doAbort = true;
        _timerAnalyze.StopAndDispose(TimerAnalyzeElapsed);
        _timerGenerate.StopAndDispose(TimerGenerateElapsed);

        if (KillFfmpegProcess() && _ffmpegWritesOutputFile)
        {
            DeletePartialOutputFile();
        }

        DeletePassLogFiles();
        CleanupPreview();
        _sleepInhibitor.Dispose();
    }

    public void CleanupPreview()
    {
        // The subtitle files handed to ffmpeg live as long as the window does - nothing else
        // removes them, and they used to pile up in the temp folder run after run (#13332).
        _tempSubtitleFiles.Delete();

        _previewTimer?.Stop();
        _previewTimer = null;
        _previewPlayer = null;

        try
        {
            VideoPlayerControl?.CloseAndDisposePlayer();
        }
        catch
        {
            // ignore
        }

        try
        {
            if (File.Exists(_tempPreviewAssaFileName))
            {
                File.Delete(_tempPreviewAssaFileName);
            }
        }
        catch
        {
            // ignore
        }
    }
}