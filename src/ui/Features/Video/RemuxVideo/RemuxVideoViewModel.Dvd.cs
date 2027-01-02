using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Media;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.RemuxVideo;

public partial class RemuxVideoViewModel
{
    internal const string DvdFormat = "DVD-Video";
    public ObservableCollection<string> DvdStandards { get; } = ["NTSC (29.97 fps)", "PAL (25 fps)"];
    public ObservableCollection<string> DvdAspects { get; } = ["16:9", "4:3"];
    public ObservableCollection<string> DvdSizes { get; } = ["DVD-5 (4.7 GB)", "DVD-9 (8.5 GB)"];

    [ObservableProperty] private bool _isAuthoringDvd;
    [ObservableProperty] private string _dvdFolder = string.Empty;
    [ObservableProperty] private string _dvdStandard = "NTSC (29.97 fps)";
    [ObservableProperty] private string _dvdAspect = "16:9";
    [ObservableProperty] private string _dvdSize = "DVD-5 (4.7 GB)";
    [ObservableProperty] private bool _dvdChapters = true;
    [ObservableProperty] private bool _dvdCopyVideo;
    [ObservableProperty] private string _dvdHelp = string.Empty;
    private CancellationTokenSource? _dvdCancellation;

    private bool DvdPal => DvdStandard == DvdStandards[1];

    partial void OnDvdFolderChanged(string value)
    {
        IsCompleted = false;
        UpdateCanRemux();
    }

    partial void OnDvdStandardChanged(string value)
    {
        IsCompleted = false;
        UpdateSubtitlesAsState();
    }

    partial void OnDvdAspectChanged(string value) => IsCompleted = false;
    partial void OnDvdSizeChanged(string value) => IsCompleted = false;
    partial void OnDvdCopyVideoChanged(bool value) => IsCompleted = false;
    partial void OnDvdChaptersChanged(bool value) => IsCompleted = false;

    private string? _suggestedDvdFolder;

    private void SuggestDvdFolder()
    {
        if (!string.IsNullOrWhiteSpace(VideoFileName) &&
            (string.IsNullOrWhiteSpace(DvdFolder) || DvdFolder == _suggestedDvdFolder))
        {
            _suggestedDvdFolder = Path.Combine(Path.GetDirectoryName(VideoFileName) ?? "", Path.GetFileNameWithoutExtension(VideoFileName) + "_DVD");
            DvdFolder = _suggestedDvdFolder;
        }
    }

    [RelayCommand]
    private async Task BrowseDvdFolder()
    {
        if (Window != null)
        {
            var folder = await _folderHelper.PickFolderAsync(Window, Se.Language.General.PickOutputFolder, DvdFolder);
            if (!string.IsNullOrWhiteSpace(folder))
            {
                DvdFolder = folder;
            }
        }
    }

    private async Task AuthorDvd()
    {
        if (Window == null || !CanRemux)
        {
            return;
        }

        var ffmpeg = FfmpegHelper.GetFfmpegLocation();
        var author = DvdAuthoring.FindTool(ffmpeg);
        if (author == null)
        {
            await MessageBox.Show(Window, DvdFormat, Se.Language.Video.DvdAuthorMissing, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _dvdCancellation = cancellation;
        IsCompleted = false;
        IsRemuxing = true;
        ProgressValue = 0;
        ProgressText = Se.Language.Video.CreateDvd;
        try
        {
            var audio = AudioFiles.Select(f => new DvdAudio(f.FileName, f.SelectedTrack?.Index ?? 0, f.VolumePercent)).ToArray();
            var project = new DvdProject(VideoFileName, DvdFolder, audio)
            {
                Pal = DvdPal,
                Wide = DvdAspect == DvdAspects[0],
                DualLayer = DvdSize == DvdSizes[1],
                Chapters = DvdChapters,
                CopyVideo = DvdCopyVideo,
                MixAudio = IsMixing,
                DurationSeconds = _videoDuration?.TotalSeconds ?? 0,
            };
            var files = SubtitleFiles.ToList();
            var offset = CaptionOffset;
            void Progress(int percent) => Dispatcher.UIThread.Post(() =>
            {
                if (_dvdCancellation == cancellation && !cancellation.IsCancellationRequested)
                {
                    ProgressValue = percent;
                    ProgressText = $"{Se.Language.Video.CreateDvd} {percent}%";
                }
            });

            await Task.Run(async () =>
            {
                var captions = files.Count == 0 ? null : GetClosedCaptionBytes(files, offset);
                await DvdAuthoring.CreateAsync(project with { Captions = captions }, ffmpeg, author, Progress, cancellation.Token);
            }, cancellation.Token);
            ProgressValue = 100;
            IsCompleted = true;
            ProgressText = Se.Language.Video.DvdCreated;
        }
        catch (Exception) when (cancellation.IsCancellationRequested)
        {
            ProgressText = Se.Language.General.Cancelled;
        }
        catch (Exception ex)
        {
            ProgressText = Se.Language.Video.RemuxVideoFailed;
            await MessageBox.Show(Window, DvdFormat, ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _dvdCancellation = null;
            IsRemuxing = false;
        }
    }
}
