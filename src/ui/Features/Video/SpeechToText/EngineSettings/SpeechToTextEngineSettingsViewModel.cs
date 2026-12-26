using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic;
using Nikse.SubtitleEdit.Logic;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.EngineSettings;

public partial class SpeechToTextEngineSettingsViewModel : ObservableObject
{
    private readonly IFolderHelper _folderHelper;

    private ISpeechToTextEngine? _engine;
    private Func<Task>? _redownloadAsync;

    [ObservableProperty] private string _windowTitle = Se.Language.Video.AudioToText.EngineSettings;
    [ObservableProperty] private string _titleText = string.Empty;
    [ObservableProperty] private string _subtitleText = string.Empty;
    [ObservableProperty] private string _backendLabel = string.Empty;
    [ObservableProperty] private string _statusLabel = string.Empty;
    [ObservableProperty] private IBrush _statusBrush = Brushes.Gray;
    private string _originalFolder = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RedownloadCommand))]
    private string _installFolder = string.Empty;
    [ObservableProperty] private bool _isInstallFolderReadOnly = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadButtonLabel))]
    private bool _isInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadButtonLabel))]
    private DownloadHashManager.UpdateStatus _engineUpdateStatus;

    // "Download" when not installed, "Update" when a newer engine release is available,
    // otherwise "Re-download".
    public string DownloadButtonLabel
    {
        get
        {
            if (!IsInstalled)
            {
                return Se.Language.General.Download;
            }

            return EngineUpdateStatus == DownloadHashManager.UpdateStatus.UpdateAvailable
                ? Se.Language.General.Update
                : Se.Language.General.Redownload;
        }
    }

    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }

    public SpeechToTextEngineSettingsViewModel(IFolderHelper folderHelper)
    {
        _folderHelper = folderHelper;
    }

    public void Initialize(ISpeechToTextEngine engine, Func<Task> redownloadAsync)
    {
        _engine = engine;
        IsInstallFolderReadOnly = engine is not ICrispAsrEngine;
        _redownloadAsync = redownloadAsync;

        TitleText = engine.Name;
        WindowTitle = engine is CrispAsrMadlad ? Se.Language.Translate.EngineSettings : Se.Language.Video.AudioToText.EngineSettings;
        SubtitleText = engine is CrispAsrMadlad ? Se.Language.Translate.EngineSettingsSubtitle : Se.Language.Video.AudioToText.EngineSettingsSubtitle;

        Refresh();
    }

    private void Refresh()
    {
        if (_engine == null)
        {
            return;
        }

        InstallFolder = _originalFolder = _engine.GetAndCreateWhisperFolder();
        IsInstalled = _engine.IsEngineInstalled();
        var backendLabel = IsInstalled ? DetectBackend(_engine, InstallFolder) : Se.Language.General.NotInstalled;
        BackendLabel = backendLabel;
        EngineUpdateStatus = IsInstalled ? ComputeStatus(_engine, InstallFolder) : DownloadHashManager.UpdateStatus.Unknown;
        ApplyStatus(EngineUpdateStatus, IsInstalled);

        // For CrispASR engines, append the installed runtime version once it's been probed.
        // The probe shells out to `crispasr --version` with a 5 s timeout, so do it off the
        // UI thread and patch BackendLabel via the dispatcher when the result lands. First
        // call is uncached (a few hundred ms typically); subsequent ones hit the cache and
        // return immediately, but we still go through Task.Run for consistency.
        if (IsInstalled && _engine is ICrispAsrEngine crispAsr)
        {
            var exe = crispAsr.GetExecutable();
            _ = Task.Run(() =>
            {
                try
                {
                    var version = CrispAsrVersion.TryGet(exe);
                    if (string.IsNullOrEmpty(version))
                    {
                        return;
                    }
                    var withVersion = $"{backendLabel}, v{version}";
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (BackendLabel == backendLabel)
                        {
                            BackendLabel = withVersion;
                        }
                    });
                }
                catch (Exception ex)
                {
                    Se.LogError(ex, "SpeechToTextEngineSettings: CrispASR version probe failed");
                }
            });
        }
    }

    private void ApplyStatus(DownloadHashManager.UpdateStatus status, bool installed)
    {
        if (!installed)
        {
            StatusLabel = Se.Language.General.NotInstalled;
            StatusBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0x43, 0x36));   // red
            return;
        }

        switch (status)
        {
            case DownloadHashManager.UpdateStatus.UpToDate:
                StatusLabel = Se.Language.General.UpToDate;
                StatusBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)); // green
                break;
            case DownloadHashManager.UpdateStatus.UpdateAvailable:
                StatusLabel = Se.Language.General.UpdateAvailable;
                StatusBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)); // amber
                break;
            default:
                // Installed, but nothing identifies the build: an install predating the
                // .installed.sha256 sidecar, a manual install, or a build older than the ones
                // SE has hashes for. It still works, so say "Installed" rather than something
                // that reads as a failed install (#14057).
                StatusLabel = Se.Language.General.Installed;
                StatusBrush = new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E)); // grey
                break;
        }
    }

    // Whisper.cpp variants live in their own folder per backend, so the choice is the backend.
    // CrispASR shares a single folder across variants — DownloadHashManager.Detect* reads the
    // sidecar / installed DLLs to figure out which backend is active.
    private static string DetectBackend(ISpeechToTextEngine engine, string folder)
    {
        if (engine is WhisperEngineCpp)
        {
            return Configuration.IsRunningOnLinux ? "Vulkan (Linux)"
                : Configuration.IsRunningOnMac ? "macOS native"
                : "BLAS (Windows CPU)";
        }
        if (engine is WhisperEngineCppCuBlas)
        {
            return "cuBLAS (CUDA)";
        }
        if (engine is WhisperEngineCppVulkan)
        {
            return "Vulkan";
        }

        if (engine is ICrispAsrEngine)
        {
            if (Configuration.IsRunningOnMac)
            {
                return "macOS universal";
            }

            if (Configuration.IsRunningOnLinux)
            {
                if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
                {
                    return "Linux ARM64 (CPU)";
                }
                var linuxVariant = DownloadHashManager.DetectCrispAsrLinuxVariant(folder);
                return linuxVariant switch
                {
                    "cuda" => "Linux x64 (CUDA)",
                    "cuda13" => "Linux x64 (CUDA 13)",
                    "vulkan" => "Linux x64 (Vulkan)",
                    "hip" => "Linux x64 (ROCm)",
                    _ => "Linux x64 (CPU)",
                };
            }

            var winVariant = DownloadHashManager.DetectCrispAsrWindowsVariant(folder);
            return winVariant switch
            {
                "cuda" => "Windows x64 (CUDA)",
                "cuda13" => "Windows x64 (CUDA 13)",
                "vulkan" => "Windows x64 (Vulkan)",
                "cpu-legacy" => "Windows x64 (CPU, legacy)",
                "cpu" => "Windows x64 (CPU)",
                _ => "Windows x64",
            };
        }

        // Qwen3 ASR CPP ships a CPU and (win64 / linux-x64) a Vulkan build into the same folder.
        var osArch = GetOsArchLabel();
        if (engine is Qwen3AsrCppEngine && Qwen3AsrCppDownloadService.IsVulkanBuildAvailable())
        {
            return DownloadHashManager.IsQwen3AsrCppVulkanInstall(folder)
                ? $"{osArch} (Vulkan)"
                : $"{osArch} (CPU)";
        }

        // Single-backend engines (CTranslate2 / ConstMe / Purfview / WhisperX): no variant to
        // disambiguate - just show the OS/arch the install is for so the row says something useful.
        return osArch;
    }

    private static string GetOsArchLabel()
    {
        if (Configuration.IsRunningOnMac)
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? "macOS ARM64"
                : "macOS x64";
        }
        if (Configuration.IsRunningOnLinux)
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? "Linux ARM64"
                : "Linux x64";
        }
        return "Windows x64";
    }

    private static DownloadHashManager.UpdateStatus ComputeStatus(ISpeechToTextEngine engine, string folder)
    {
        // WhisperX: sidecar only - every build that could install it also wrote one.
        var lookup = TryReadSidecarHash(folder)
                     ?? engine switch
                     {
                         ICrispAsrEngine => TryHashCrispAsrExecutable(engine, folder),
                         Qwen3AsrCppEngine => TryHashQwen3AsrCppExecutable(engine, folder),
                         WhisperEngineWhisperX => null,
                         _ => TryHashWhisperCppExecutable(engine),
                     };

        return lookup is var (key, hash)
            ? DownloadHashManager.GetStatus(key, hash)
            : DownloadHashManager.UpdateStatus.Unknown;
    }

    private static (string key, string hash)? TryReadSidecarHash(string folder)
    {
        var sidecar = Path.Combine(folder, ".installed.sha256");
        if (!File.Exists(sidecar))
        {
            return null;
        }
        try
        {
            var lines = File.ReadAllLines(sidecar);
            if (lines.Length < 2)
            {
                return null;
            }
            var key = lines[0].Trim();
            var hash = lines[1].Trim();
            return (key.Length == 0 || hash.Length == 0) ? null : (key, hash);
        }
        catch
        {
            return null;
        }
    }

    private static (string key, string hash)? TryHashWhisperCppExecutable(ISpeechToTextEngine engine)
    {
        try
        {
            var key = DownloadHashManager.ResolveWhisperCppExecutableKey(engine.Choice);
            if (key == null)
            {
                return null;
            }
            var hash = Sha256Util.ComputeSha256(engine.GetExecutable());
            return hash == null ? null : (key, hash);
        }
        catch
        {
            return null;
        }
    }

    // Same fallback as the Qwen3 update prompt in SpeechToTextViewModel: installs older than
    // the sidecar are recognized by the hash of the unpacked qwen3-asr-cli.
    private static (string key, string hash)? TryHashQwen3AsrCppExecutable(ISpeechToTextEngine engine, string folder)
    {
        try
        {
            var key = DownloadHashManager.ResolveQwen3AsrCppExecutableKey(DownloadHashManager.IsQwen3AsrCppVulkanInstall(folder));
            if (key == null)
            {
                return null;
            }
            var hash = Sha256Util.ComputeSha256(engine.GetExecutable());
            return hash == null ? null : (key, hash);
        }
        catch
        {
            return null;
        }
    }

    private static (string key, string hash)? TryHashCrispAsrExecutable(ISpeechToTextEngine engine, string folder)
    {
        try
        {
            string? variant = null;
            if (Configuration.IsRunningOnWindows)
            {
                variant = DownloadHashManager.DetectCrispAsrWindowsVariant(folder);
            }
            else if (Configuration.IsRunningOnLinux && RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
            {
                variant = DownloadHashManager.DetectCrispAsrLinuxVariant(folder);
            }
            var key = DownloadHashManager.ResolveCrispAsrExecutableKey(variant);
            if (key == null)
            {
                return null;
            }
            var hash = Sha256Util.ComputeSha256(engine.GetExecutable());
            return hash == null ? null : (key, hash);
        }
        catch
        {
            return null;
        }
    }

    // The displayed build and the download action refer to the confirmed folder.
    private bool CanRedownload() => InstallFolder == _originalFolder;

    [RelayCommand(CanExecute = nameof(CanRedownload))]
    private async Task Redownload()
    {
        if (_redownloadAsync == null || !CanRedownload())
        {
            return;
        }
        await _redownloadAsync();
        Refresh();
    }

    [RelayCommand]
    private async Task OpenFolder()
    {
        if (Window == null || !Directory.Exists(InstallFolder))
        {
            return;
        }
        try
        {
            await _folderHelper.OpenFolder(Window, InstallFolder);
        }
        catch
        {
            // best-effort
        }
    }

    private void SaveFolder()
    {
        var previous = Se.Settings.CrispAsrInstallFolder;
        var translate = Se.Settings.AutoTranslate;
        var exe = translate.CrispAsrExe;
        var model = translate.CrispAsrModel;
        try
        {
            Se.Settings.CrispAsrInstallFolder = Se.PrepareEngineFolder(InstallFolder, Se.DefaultCrispAsrFolder);
            translate.CrispAsrExe = new CrispAsrMadlad().GetExecutable();
            if (!string.IsNullOrEmpty(model))
            {
                translate.CrispAsrModel = Path.Combine(Se.CrispAsrFolder, "models", Path.GetFileName(model));
            }

            Se.SaveSettings();
        }
        catch
        {
            Se.Settings.CrispAsrInstallFolder = previous;
            translate.CrispAsrExe = exe;
            translate.CrispAsrModel = model;
            throw;
        }

        Configuration.Settings.Tools.AutoTranslateCrispAsrExe = translate.CrispAsrExe;
        Configuration.Settings.Tools.AutoTranslateCrispAsrModel = translate.CrispAsrModel;
    }

    [RelayCommand]
    private async Task Ok()
    {
        if (_engine is ICrispAsrEngine && InstallFolder != _originalFolder)
        {
            try
            {
                SaveFolder();
            }
            catch (Exception ex)
            {
                if (Window != null)
                {
                    await MessageBox.Show(Window, Se.Language.General.Error, ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return;
            }
        }

        OkPressed = true;
        Window?.Close();
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Window?.Close();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            if (_engine is CrispAsrMadlad)
            {
                UiUtil.ShowHelp("features/auto-translate", "crispasr-madlad-cpu-and-gpu-builds");
            }
            else
            {
                UiUtil.ShowHelp("features/speech-to-text", "se5-engine-notes");
            }
        }
    }
}
