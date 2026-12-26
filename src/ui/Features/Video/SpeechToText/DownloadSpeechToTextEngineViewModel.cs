using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Compression;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.SevenZipExtractor;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using Timer = System.Timers.Timer;
using Nikse.SubtitleEdit.UiLogic;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

public partial class DownloadSpeechToTextEngineViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private string _titleText;
    [ObservableProperty] private double _progressOpacity;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private string _error;

    /// <summary>
    /// The download/unpack flow runs on the System.Timers.Timer elapsed thread and
    /// sets bound properties (TitleText, ProgressValue, ...) directly from it, and
    /// its Progress callbacks fire on thread-pool threads. Avalonia bindings are not
    /// thread-safe, so marshal every change notification to the UI thread here
    /// instead of wrapping the ~20 individual property writes in Post.
    /// </summary>
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            base.OnPropertyChanged(e);
        }
        else
        {
            Dispatcher.UIThread.Post(() => base.OnPropertyChanged(e));
        }
    }

    public Window? Window { get; set; }
    public bool OkPressed { get; internal set; }
    public ISpeechToTextEngine? Engine { get; internal set; }

    /// <summary>
    /// CrispASR download variant. On Windows: "cpu", "cpu-legacy", "vulkan", "cuda" or "cuda13" (defaults to "vulkan").
    /// On Linux x86_64: "cuda", "cuda13", "vulkan", "hip", or null/empty for the default CPU build.
    /// Ignored on macOS / Linux ARM64.
    /// </summary>
    public string CrispAsrWindowsVariant { get; set; } = "vulkan";

    /// <summary>
    /// When true, download the Vulkan (GPU) build of Qwen3 ASR CPP instead of the CPU build.
    /// Only honoured on platforms that have a Vulkan build (win64, linux-x64).
    /// </summary>
    public bool Qwen3AsrUseVulkan { get; set; }

    /// <summary>The .7z being streamed to disk, so a cancel can remove the partial file.</summary>
    private string? _tempArchiveFileName;
    private readonly IWhisperDownloadService _whisperDownloadService;
    private readonly IQwen3AsrCppDownloadService _qwen3AsrCppDownloadService;
    private readonly ICrispAsrDownloadService _crispAsrDownloadService;
    private Task? _downloadTask;
    private readonly Timer _timer;
    private volatile bool _isClosing;
    private readonly CancellationTokenSource _cancellationTokenSource;
    private readonly MemoryStream _downloadStream;

    private readonly IZipUnpacker _zipUnpacker;

    private IndeterminateProgressHelper? _indeterminateProgressHelper;

    public DownloadSpeechToTextEngineViewModel(
        IWhisperDownloadService whisperDownloadService,
        IZipUnpacker zipUnpacker,
        IQwen3AsrCppDownloadService qwen3AsrCppDownloadService,
        ICrispAsrDownloadService crispAsrDownloadService)
    {
        _whisperDownloadService = whisperDownloadService;
        _zipUnpacker = zipUnpacker;
        _qwen3AsrCppDownloadService = qwen3AsrCppDownloadService;
        _crispAsrDownloadService = crispAsrDownloadService;

        _cancellationTokenSource = new CancellationTokenSource();

        _downloadStream = new MemoryStream();

        TitleText = Se.Language.Video.AudioToText.DownloadingSpeechToTextEngine;
        ProgressText = Se.Language.General.StartingDotDotDot;
        ProgressOpacity = 1.0;
        Error = string.Empty;

        _timer = new Timer(500);
        _timer.Elapsed += OnTimerOnElapsed;
        _timer.Start();
    }

    private readonly Lock _lockObj = new();

    private void StartIndeterminateProgress()
    {
        _indeterminateProgressHelper?.Dispose();
        _indeterminateProgressHelper = new IndeterminateProgressHelper(
            value => ProgressValue = value,
            opacity => ProgressOpacity = opacity,
            () => _cancellationTokenSource.IsCancellationRequested);
        _indeterminateProgressHelper.Start();
    }

    private void StopIndeterminateProgress()
    {
        _indeterminateProgressHelper?.Stop();
    }

    private void OnTimerOnElapsed(object? sender, ElapsedEventArgs args)
    {
        lock (_lockObj)
        {
            if (_isClosing)
            {
                return;
            }

            _timer.Stop();

            try
            {
                ProcessDownloadState();
            }
            catch (Exception exception)
            {
                // An exception thrown from a timer callback is swallowed silently, and the
                // timer was already stopped above - so without this catch the dialog would
                // hang forever with no error shown, e.g. when the 7-zip unpack fails on the
                // Flatpak build (#12127).
                StopIndeterminateProgress();
                Se.LogError(exception, "Speech-to-text engine download/unpack failed");
                ProgressText = Se.Language.General.UnpackingFailed;
                Error = exception.Message;
            }
        }
    }

    private void ProcessDownloadState()
    {
        // IsCompletedSuccessfully (not the broader IsCompleted, which is also true for
        // Faulted/Canceled tasks) so a download that threw - e.g. Faster-Whisper-XXL's
        // PlatformNotSupportedException on Linux ARM64 or macOS - falls through to the
        // IsFaulted branch below instead of unpacking a file that was never downloaded,
        // which left the dialog stuck on "Unpacking..." indefinitely.
        if (_downloadTask is { IsCompletedSuccessfully: true } && Engine != null)
        {
            if (Engine.Name == WhisperEnginePurfviewFasterWhisperXxl.StaticName)
            {
                var dir = Engine.GetAndCreateWhisperFolder();
                var tempFileName = Path.Combine(dir, Engine.Name + ".7z");

                TitleText = Se.Language.General.Unpacking7ZipArchiveDotDotDot;
                StartIndeterminateProgress();

                // Record the build before the archive is deleted below. This engine is streamed
                // to a file rather than to memory (the archive is ~1.5 GB), so it takes the
                // file overload. Without a sidecar nothing identifies the install and the
                // engine-settings dialog can only report it as an unrecognized build (#14057).
                DownloadHashManager.WriteSidecar(dir, DownloadHashManager.ResolvePurfviewFasterWhisperXxlKey(), tempFileName);

                Unpacker.Extract7Zip(tempFileName, dir, "Faster-Whisper-XXL", _cancellationTokenSource, text => ProgressText = text);
                StopIndeterminateProgress();

                try
                {
                    File.Delete(tempFileName);

                    var path = Engine.GetExecutable();
                    MakeExecutable(path);
                    ClearExecutableStack(dir);
                }
                catch
                {
                    // ignore
                }

                if (_cancellationTokenSource.IsCancellationRequested)
                {
                    Cancel();
                    return;
                }

                DownloadAndUnpackSileroVad(dir);

                OkPressed = true;
                Close();
            }
            else if (Engine.Name == WhisperEngineCTranslate2.StaticName)
            {
                var dir = Engine.GetAndCreateWhisperFolder();

                TitleText = string.Format(Se.Language.General.UnpackingX, Engine.Name);
                StartIndeterminateProgress();
                DownloadHashManager.WriteSidecar(dir, DownloadHashManager.ResolveWhisperCTranslate2Key(), _downloadStream);
                Unpack(dir, string.Empty);
                StopIndeterminateProgress();

                if (_cancellationTokenSource.IsCancellationRequested)
                {
                    Cancel();
                    return;
                }

                DownloadAndUnpackSileroVad(dir);

                OkPressed = true;
                Close();
            }
            else if (Engine.Name == WhisperEngineWhisperX.StaticName)
            {
                var dir = Engine.GetAndCreateWhisperFolder();
                var tempFileName = Path.Combine(dir, Engine.Name + ".7z");

                TitleText = string.Format(Se.Language.General.UnpackingX, Engine.Name);
                StartIndeterminateProgress();

                // Record the build before the archive is deleted below. Like Faster-Whisper-XXL
                // this engine is streamed to a file rather than to memory (the archive is
                // 216 MB-355 MB), so it takes the file overload. Without a sidecar nothing
                // identifies the install and the engine-settings dialog can only report it as
                // an unrecognized build (#14057).
                DownloadHashManager.WriteSidecar(dir, DownloadHashManager.ResolveWhisperXKey(), tempFileName);

                // Flat archive (no top-level folder), so no folder level to skip.
                Unpacker.Extract7Zip(tempFileName, dir, string.Empty, _cancellationTokenSource, text => ProgressText = text);
                StopIndeterminateProgress();

                try
                {
                    File.Delete(tempFileName);

                    MakeExecutable(Engine.GetExecutable());

                    // WhisperX bundles ctranslate2 from the same wheel family that hits the
                    // glibc 2.41 PT_GNU_STACK=RWE problem patched for Purfview Faster-Whisper-XXL.
                    ClearExecutableStack(dir);
                }
                catch
                {
                    // ignore
                }

                if (_cancellationTokenSource.IsCancellationRequested)
                {
                    Cancel();
                    return;
                }

                // WhisperX runs its own bundled voice activity detection - no Silero sidecar needed.
                OkPressed = true;
                Close();
            }
            else
            {
                if (_downloadStream.Length == 0)
                {
                    ProgressText = Se.Language.General.DownloadFailed;
                    Error = Se.Language.General.NoDataReceived;
                    return;
                }

                var folder = Engine.GetAndCreateWhisperFolder();
                var skipFolder = Engine is ICrispAsrEngine
                    ? OperatingSystem.IsLinux()
                        ? (RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                            ? "crispasr-linux-arm64"
                            : CrispAsrWindowsVariant switch
                            {
                                "cuda"   => "crispasr-linux-x86_64-cuda",
                                "cuda13" => "crispasr-linux-x86_64-cuda13",
                                "vulkan" => "crispasr-linux-x86_64-vulkan",
                                "hip"    => "crispasr-linux-x86_64-hip",
                                _        => "crispasr-linux-x86_64",
                            })
                        : OperatingSystem.IsMacOS()
                            ? CrispAsrDownloadService.MacUnpackFolder
                            : CrispAsrWindowsVariant switch
                            {
                                "cuda"       => "crispasr-windows-x86_64-cuda",
                                "cuda13"     => "crispasr-windows-x86_64-cuda13",
                                "cpu"        => "crispasr-windows-x86_64-cpu",
                                "cpu-legacy" => "crispasr-windows-x86_64-cpu-legacy",
                                "vulkan"     => "crispasr-windows-x86_64-vulkan",
                                _            => Engine.UnpackSkipFolder,
                            }
                    : Engine.UnpackSkipFolder;

                if (Engine is ICrispAsrEngine)
                {
                    WriteCrispAsrInstalledHash(folder);
                    RemoveStaleCrispAsrBinaries(folder);
                }
                else if (Engine is WhisperEngineCpp or WhisperEngineCppCuBlas or WhisperEngineCppVulkan)
                {
                    WriteWhisperCppInstalledHash(folder);
                }
                else if (Engine is WhisperEngineConstMe)
                {
                    DownloadHashManager.WriteSidecar(folder, DownloadHashManager.ResolveWhisperConstMeKey(), _downloadStream);
                }
                else if (Engine is Qwen3AsrCppEngine)
                {
                    // Sidecar powers the update prompt (issue #11375 - broken-JSON builds
                    // stayed installed forever because nothing recognized them as outdated).
                    DownloadHashManager.WriteSidecar(folder,
                        DownloadHashManager.ResolveQwen3AsrCppKey(Qwen3AsrUseVulkan), _downloadStream);
                }

                TitleText = Se.Language.Video.AudioToText.UnpackingSpeechToTextEngine;
                Unpack(folder, skipFolder);

                if (Engine is not Qwen3AsrCppEngine)
                {
                    DownloadAndUnpackSileroVad(folder);
                }

                OkPressed = true;
                Close();
            }

            return;
        }

        if (_downloadTask is { IsFaulted: true })
        {
            var ex = _downloadTask.Exception?.InnerException ?? _downloadTask.Exception;
            if (ex is OperationCanceledException)
            {
                ProgressText = Se.Language.General.DownloadCanceled;
                Close();
            }
            else
            {
                ProgressText = Se.Language.General.DownloadFailed;
                Error = ex?.Message ?? Se.Language.General.UnknownError;
            }

            return;
        }

        // Guard the restart: OnClosingCleanup may have disposed the timer while this
        // handler ran, and Start() on a disposed timer throws ObjectDisposedException,
        // crashing the app from a thread-pool thread. (#12739)
        if (!_isClosing)
        {
            _timer.Start();
        }
    }

    /// <summary>
    /// Clears the executable-stack flag on the shared libraries just unpacked. Purfview's
    /// Faster-Whisper-XXL bundles a libctranslate2 built with PT_GNU_STACK = RWE, and glibc 2.41
    /// stopped granting that at dlopen time, so on Fedora 42, Arch or Ubuntu 25.10 the engine dies
    /// the moment it loads with "cannot enable executable stack as shared object requires".
    /// </summary>
    private static void ClearExecutableStack(string folder)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var patched = ElfHelper.ClearExecutableStackInFolder(folder);
        if (patched > 0)
        {
            Se.WriteToolsLog($"Cleared the executable-stack flag on {patched} shared librar" +
                             (patched == 1 ? "y" : "ies") + $" in \"{folder}\"");
        }
    }

    private static void MakeExecutable(string path)
    {
        if (File.Exists(path))
        {
            if (OperatingSystem.IsMacOS())
            {
                MacHelper.MakeExecutable(path);
            }
            else if (OperatingSystem.IsLinux())
            {
                LinuxHelper.MakeExecutable(path);
            }
        }
    }

    /// <summary>
    /// Removes leftover binaries from a previous CrispASR install before extracting
    /// the new zip. Switching variants (e.g. Vulkan → CPU-legacy) leaves orphan DLLs
    /// in place because the CPU-legacy zip ships only EXEs — Windows then loads the
    /// stale ggml*.dll alongside the new statically-linked EXE, which trips
    /// `GGML_ASSERT(prev != ggml_uncaught_exception)` (a duplicate static-init).
    ///
    /// Only top-level executables and shared libraries are removed. Subfolders
    /// (models/, vibevoice/), the Silero VAD .bin, downloaded GGUFs and the
    /// .installed.sha256 sidecar are left in place.
    /// </summary>
    private static void RemoveStaleCrispAsrBinaries(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        try
        {
            var customFolder = !string.Equals(folder, Se.DefaultCrispAsrFolder,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.TopDirectoryOnly))
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                var name = Path.GetFileName(file);
                var isBinary = ext is ".exe" or ".dll" or ".so" or ".dylib"
                    || (!OperatingSystem.IsWindows()
                        && (name == "crispasr" || name == "crispasr-quantize"));
                if (!isBinary)
                {
                    continue;
                }

                // User-selected build directories can contain unrelated programs and libraries.
                // Only stale ggml backends need removing. Extraction replaces matching files.
                if (customFolder && !(ext is ".dll" or ".so" or ".dylib" &&
                    (name.StartsWith("ggml-", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("libggml-", StringComparison.OrdinalIgnoreCase))))
                {
                    continue;
                }

                try
                {
                    File.Delete(file);
                }
                catch
                {
                    // best-effort — a locked file (e.g. an in-flight server) will
                    // be overwritten by the unpack step that follows.
                }
            }
        }
        catch
        {
            // ignore — cleanup is best-effort
        }
    }

    private void WriteCrispAsrInstalledHash(string folder)
    {
        try
        {
            var key = DownloadHashManager.ResolveCrispAsrKey(CrispAsrWindowsVariant);
            if (string.IsNullOrEmpty(key) || _downloadStream.Length == 0)
            {
                return;
            }

            _downloadStream.Position = 0;
            var hash = Sha256Util.ComputeSha256(_downloadStream);

            var sidecar = Path.Combine(folder, ".installed.sha256");
            File.WriteAllText(sidecar, key + Environment.NewLine + hash);
        }
        catch
        {
            // ignore — hash side-car is best-effort
        }
    }

    private void WriteWhisperCppInstalledHash(string folder)
    {
        try
        {
            var key = DownloadHashManager.ResolveWhisperCppKey(Engine?.Choice);
            if (string.IsNullOrEmpty(key) || _downloadStream.Length == 0)
            {
                return;
            }

            _downloadStream.Position = 0;
            var hash = Sha256Util.ComputeSha256(_downloadStream);

            var sidecar = Path.Combine(folder, ".installed.sha256");
            File.WriteAllText(sidecar, key + Environment.NewLine + hash);
        }
        catch
        {
            // ignore — hash side-car is best-effort
        }
    }

    private void Unpack(string folder, string skipFolderLevel)
    {
        _downloadStream.Position = 0;
        _zipUnpacker.UnpackZipStream(_downloadStream, folder, skipFolderLevel, false, new List<string>(), null);
        _downloadStream.Dispose();

        if (Engine == null || (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()))
        {
            return;
        }

        var path = Path.Combine(folder, Engine.GetExecutableFileName());
        MakeExecutable(path);
    }

    private void DownloadAndUnpackSileroVad(string folder)
    {
        if (_cancellationTokenSource.IsCancellationRequested)
        {
            return;
        }

        var sileroFileName = "ggml-silero-vad.bin";
        if (File.Exists(Path.Combine(folder, sileroFileName)))
        {
            return;
        }

        TitleText = string.Format(Se.Language.General.DownloadingX, "Silero VAD");
        ProgressValue = 0;

        var downloadProgress = new Progress<float>(number =>
        {
            var percentage = (int)Math.Round(number * 100.0, MidpointRounding.AwayFromZero);
            ProgressValue = percentage;
            ProgressText = string.Format(Se.Language.General.DownloadingXPercent, percentage.ToString(CultureInfo.InvariantCulture));
        });

        using var sileroStream = new MemoryStream();
        _whisperDownloadService.DownloadSileroVad(sileroStream, downloadProgress, _cancellationTokenSource.Token)
            .GetAwaiter().GetResult();

        if (_cancellationTokenSource.IsCancellationRequested || sileroStream.Length == 0)
        {
            return;
        }

        TitleText = string.Format(Se.Language.General.UnpackingX, "Silero VAD");
        sileroStream.Position = 0;
        _zipUnpacker.UnpackZipStream(sileroStream, folder, string.Empty, false, new List<string>(), null);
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
        _isClosing = true;
        _timer.StopAndDispose(OnTimerOnElapsed);
    }

    [RelayCommand]
    private void CommandCancel()
    {
        Cancel();
    }

    private void Cancel()
    {
        _cancellationTokenSource?.Cancel();
        StopIndeterminateProgress();

        // The Faster-Whisper-XXL / WhisperX archives stream straight to disk (216 MB - 1.5 GB) and
        // were deleted only on the success path, so cancelling stranded the partial file in the
        // engine folder where nothing would ever clean it up or notice it.
        var partialArchive = _tempArchiveFileName;
        _tempArchiveFileName = null;
        if (!string.IsNullOrEmpty(partialArchive))
        {
            try
            {
                if (File.Exists(partialArchive))
                {
                    File.Delete(partialArchive);
                }
            }
            catch
            {
                // best-effort - it may still be open for writing
            }
        }

        Close();
    }

    public void StartDownload()
    {
        var displayName = Engine is ICrispAsrEngine
            ? OperatingSystem.IsWindows()
                ? "Crisp ASR " + CrispAsrWindowsVariant
                : OperatingSystem.IsLinux()
                  && RuntimeInformation.ProcessArchitecture != Architecture.Arm64
                  && CrispAsrWindowsVariant is "cuda" or "cuda13" or "vulkan" or "hip"
                    ? "Crisp ASR " + CrispAsrWindowsVariant
                    : "Crisp ASR"
            : Engine?.Name;
        TitleText = string.Format(Se.Language.General.DownloadingX, displayName);

        var downloadProgress = new Progress<float>(number =>
        {
            var percentage = (int)Math.Round(number * 100.0, MidpointRounding.AwayFromZero);
            var pctString = percentage.ToString(CultureInfo.InvariantCulture);
            ProgressValue = percentage;
            ProgressText = string.Format(Se.Language.General.DownloadingXPercent, pctString);
        });

        if (Engine is WhisperEngineCpp)
        {
            _downloadTask = _whisperDownloadService.DownloadWhisperCpp(_downloadStream, downloadProgress, _cancellationTokenSource.Token);
        }
        else if (Engine is WhisperEngineCppCuBlas)
        {
            _downloadTask = _whisperDownloadService.DownloadWhisperCppCuBlas(_downloadStream, downloadProgress, _cancellationTokenSource.Token);
        }
        else if (Engine is WhisperEngineCppVulkan)
        {
            _downloadTask = _whisperDownloadService.DownloadWhisperCppVulkan(_downloadStream, downloadProgress, _cancellationTokenSource.Token);
        }
        else if (Engine is WhisperEngineCTranslate2)
        {
            _downloadTask = _whisperDownloadService.DownloadWhisperCTranslate2(_downloadStream, downloadProgress, _cancellationTokenSource.Token);
        }
        else if (Engine is WhisperEngineWhisperX)
        {
            // A file download, not the shared _downloadStream MemoryStream: at 216 MB-355 MB,
            // buffering this in memory (with MemoryStream's doubling growth) would peak far
            // higher before unpacking even starts. Purfview Faster-Whisper-XXL is downloaded
            // the same way for the same reason.
            var whisperXDir = Engine.GetAndCreateWhisperFolder();
            var whisperXTempFileName = Path.Combine(whisperXDir, Engine.Name + ".7z");
            _tempArchiveFileName = whisperXTempFileName;
            _downloadTask = _whisperDownloadService.DownloadWhisperX(whisperXTempFileName, downloadProgress, _cancellationTokenSource.Token);
        }
        else if (Engine is WhisperEngineConstMe)
        {
            _downloadTask = _whisperDownloadService.DownloadWhisperConstMe(_downloadStream, downloadProgress, _cancellationTokenSource.Token);
        }
        else if (Engine is WhisperEnginePurfviewFasterWhisperXxl)
        {
            var dir = Engine.GetAndCreateWhisperFolder();
            var tempFileName = Path.Combine(dir, Engine.Name + ".7z");
            _tempArchiveFileName = tempFileName;
            _downloadTask = _whisperDownloadService.DownloadWhisperPurfviewFasterWhisperXxl(tempFileName, downloadProgress, _cancellationTokenSource.Token);
        }
        else if (Engine is Qwen3AsrCppEngine)
        {
            var dir = Engine.GetAndCreateWhisperFolder();
            _downloadTask = _qwen3AsrCppDownloadService.DownloadEngine(_downloadStream, downloadProgress, _cancellationTokenSource.Token, Qwen3AsrUseVulkan);
        }
        else if (Engine is ICrispAsrEngine)
        {
            if (OperatingSystem.IsWindows())
            {
                _downloadTask = CrispAsrWindowsVariant switch
                {
                    "cuda"       => _crispAsrDownloadService.DownloadEngineWindowsCuda(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                    "cuda13"     => _crispAsrDownloadService.DownloadEngineWindowsCuda13(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                    "cpu"        => _crispAsrDownloadService.DownloadEngineWindowsCpu(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                    "cpu-legacy" => _crispAsrDownloadService.DownloadEngineWindowsCpuLegacy(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                    _            => _crispAsrDownloadService.DownloadEngineWindowsVulkan(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                };
            }
            else if (OperatingSystem.IsLinux()
                     && RuntimeInformation.ProcessArchitecture != Architecture.Arm64
                     && CrispAsrWindowsVariant is "cuda" or "cuda13" or "vulkan" or "hip")
            {
                _downloadTask = CrispAsrWindowsVariant switch
                {
                    "cuda13" => _crispAsrDownloadService.DownloadEngineLinuxCuda13(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                    "vulkan" => _crispAsrDownloadService.DownloadEngineLinuxVulkan(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                    "hip"    => _crispAsrDownloadService.DownloadEngineLinuxHip(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                    _        => _crispAsrDownloadService.DownloadEngineLinuxCuda(_downloadStream, downloadProgress, _cancellationTokenSource.Token),
                };
            }
            else
            {
                _downloadTask = _crispAsrDownloadService.DownloadEngine(_downloadStream, downloadProgress, _cancellationTokenSource.Token);
            }
        }
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CommandCancel();
        }
    }
}