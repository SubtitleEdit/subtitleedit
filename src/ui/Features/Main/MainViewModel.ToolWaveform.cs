using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.IO;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Main;

// Tools that show the waveform (Beautify/Improve time codes) can be opened from a layout without
// a waveform, or before the waveform was generated (#17481). They then need the peaks generated
// first - with a progress window, since the main window may have no waveform to show progress in.
public partial class MainViewModel
{
    /// <summary>
    /// Makes sure the current video has wave peaks for a tool to show: when none are loaded or
    /// cached, they are generated (the normal extraction, so the main waveform gets them too) while
    /// a cancelable progress window is shown. Returns false when the tool should not be opened -
    /// the user cancelled or ffmpeg is missing and was not set up. A failed extraction returns true:
    /// the tool still works, only without a waveform.
    /// </summary>
    private async Task<bool> EnsureWavePeaksForToolAsync()
    {
        var videoFileName = _videoFileName;
        if (Window == null || string.IsNullOrEmpty(videoFileName))
        {
            return false;
        }

        if (AudioPeaks != null)
        {
            return true;
        }

        var trackNumber = _audioTrack?.FfIndex ?? -1;
        var peakWaveFileName = WavePeakGenerator2.GetPeakWaveFileName(videoFileName, trackNumber);
        if (File.Exists(peakWaveFileName) && !IsWaveformBeingGenerated(peakWaveFileName))
        {
            return true;
        }

        if (!await RequireFfmpegOk())
        {
            return false;
        }

        var pleaseWaitVm = _windowService.ShowWindow<PleaseWaitWindow, PleaseWaitViewModel>(Window, (_, vm) =>
        {
            vm.StatusText = Se.Language.Main.ExtractingWaveInfo;
            vm.CanCancel = true;
        });

        try
        {
            // A no-op when the extraction for this video already runs (auto-generate on open):
            // then this just waits for it.
            var spectrogramFileName = WavePeakGenerator2.SpectrogramDrawer.GetSpectrogramFileName(videoFileName, trackNumber);
            StartWaveformExtraction(videoFileName, trackNumber, peakWaveFileName, spectrogramFileName);

            while (IsWaveformBeingGenerated(peakWaveFileName))
            {
                if (pleaseWaitVm.IsCancelled)
                {
                    CancelWaveformExtraction();
                    return false;
                }

                // The extraction reports "Extracting wave info... NN%" and its later stages here.
                if (!string.IsNullOrEmpty(WaveformGeneratingText) && pleaseWaitVm.StatusText != WaveformGeneratingText)
                {
                    pleaseWaitVm.StatusText = WaveformGeneratingText;
                }

                await Task.Delay(100);
            }

            if (pleaseWaitVm.IsCancelled || _videoFileName != videoFileName)
            {
                return false;
            }

            // The extraction hands the new peaks to the main waveform with a background-priority
            // post; let it run so a tool reading them from there gets them.
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            return true;
        }
        finally
        {
            pleaseWaitVm.Close();
        }
    }

    private bool IsWaveformBeingGenerated(string peakWaveFileName)
    {
        lock (_waveformsBeingGeneratedLock)
        {
            return _waveformsBeingGenerated.Contains(peakWaveFileName);
        }
    }
}
