using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.VobSub;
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

    public ObservableCollection<string> DvdOutputs { get; } = ["VIDEO_TS", Se.Language.Video.DvdIsoImage, Se.Language.Video.DvdBoth];

    [ObservableProperty] private string _dvdOutputType = "VIDEO_TS";
    [ObservableProperty] private string _dvdIsoFileName = string.Empty;
    [ObservableProperty] private string _dvdVolumeLabel = string.Empty;
    [ObservableProperty] private bool _showDvdIso;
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

    partial void OnDvdOutputTypeChanged(string value)
    {
        ShowDvdIso = value != DvdOutputs[0];
        IsCompleted = false;
        UpdateCanRemux();
    }

    partial void OnDvdIsoFileNameChanged(string value)
    {
        IsCompleted = false;
        UpdateCanRemux();
    }

    partial void OnDvdVolumeLabelChanged(string value) => IsCompleted = false;

    private bool DvdIsoValid => !ShowDvdIso || DvdAuthoring.IsIsoFileName(DvdIsoFileName);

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
    private string? _suggestedIsoName;
    private string? _suggestedLabel;

    private void SuggestDvdFolder()
    {
        if (string.IsNullOrWhiteSpace(VideoFileName))
        {
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(VideoFileName);
        if (string.IsNullOrWhiteSpace(DvdIsoFileName) || DvdIsoFileName == _suggestedIsoName)
        {
            _suggestedIsoName = stem + ".iso";
            DvdIsoFileName = _suggestedIsoName;
        }

        if (string.IsNullOrWhiteSpace(DvdVolumeLabel) || DvdVolumeLabel == _suggestedLabel)
        {
            _suggestedLabel = DvdIsoWriter.VolumeLabel(stem);
            DvdVolumeLabel = _suggestedLabel;
        }

        if (string.IsNullOrWhiteSpace(DvdFolder) || DvdFolder == _suggestedDvdFolder)
        {
            _suggestedDvdFolder = Path.Combine(Path.GetDirectoryName(VideoFileName) ?? "", stem + "_DVD");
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

    internal static void ValidateDvdCopyVideo(FfmpegMediaInfo2 mediaInfo)
    {
        // Match the DVD writer's -map 0:v:0 even when other video tracks are present.
        var trackDetails = mediaInfo.Tracks.FirstOrDefault(t => t.TrackType == FfmpegTrackType.Video)?.TrackInfo;
        var codec = GetCodecName(trackDetails);
        if (codec != "mpeg2video")
        {
            throw new InvalidOperationException(string.Format(Se.Language.Video.DvdCopyVideoErrorX,
                codec.Length == 0 ? Se.Language.General.Unknown : codec));
        }
    }

    private async Task AuthorDvd()
    {
        if (Window == null || !CanRemux)
        {
            return;
        }

        var ffmpeg = FfmpegHelper.GetFfmpegLocation();
        using var cancellation = new CancellationTokenSource();
        _dvdCancellation = cancellation;
        IsCompleted = false;
        IsRemuxing = true;
        ProgressValue = 0;
        ProgressText = Se.Language.Video.CreateDvd;
        DvdResult result;
        DvdProject project;
        try
        {
            var audio = AudioFiles.Select(f => new DvdAudio(f.FileName, f.SelectedTrack?.Index ?? 0, f.VolumePercent)).ToArray();
            project = new DvdProject(VideoFileName, DvdFolder, audio)
            {
                Output = DvdOutputType == DvdOutputs[2] ? DvdOutput.Both : ShowDvdIso ? DvdOutput.Iso : DvdOutput.Folder,
                IsoFileName = DvdIsoFileName,
                VolumeLabel = DvdVolumeLabel,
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

            result = await Task.Run(async () =>
            {
                if (project.CopyVideo)
                {
                    ValidateDvdCopyVideo(FfmpegMediaInfo2.ParseOnce(project.Video));
                }

                var captions = files.Count == 0 ? null : GetClosedCaptionBytes(files, offset);
                return await DvdAuthoring.CreateAsync(project with { Captions = captions }, ffmpeg, Progress, cancellation.Token);
            }, cancellation.Token);
            ProgressValue = 100;
            IsCompleted = true;
            ProgressText = Se.Language.Video.DvdCreated;
        }
        catch (Exception) when (cancellation.IsCancellationRequested)
        {
            ProgressText = Se.Language.General.Cancelled;
            return;
        }
        catch (Exception ex)
        {
            ProgressText = Se.Language.Video.RemuxVideoFailed;
            await MessageBox.Show(Window, DvdFormat, ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        finally
        {
            _dvdCancellation = null;
            IsRemuxing = false;
        }

        if (Window.IsVisible)
        {
            await new DvdCreatedWindow(project, result, _folderHelper).ShowDialog(Window);
        }
    }
}
