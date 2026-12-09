using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Nikse.SubtitleEdit.Features.Video.BurnIn;

public partial class BurnInJobItem : ObservableObject
{
    [ObservableProperty] private string _inputVideoFileName;
    [ObservableProperty] private string _inputVideoFileNameShort;
    [ObservableProperty] private string _subtitleFileName;
    [ObservableProperty] private string _subtitleFileNameShort;

    public string OutputVideoFileName { get; set; }
    public string AssaSubtitleFileName { get; set; }
    public bool UseTargetFileSize { get; set; }
    public long TargetFileSize { get; set; }


    [ObservableProperty] private string _resolution;

    [ObservableProperty] private int _width;

    [ObservableProperty] private int _height;
    public long TotalFrames { get; set; }
    public double TotalSeconds { get; set; }
    public string VideoBitRate { get; set; }

    /// <summary>
    /// Input has audio but no video stream (e.g. karaoke from a .wav + .ass), so the
    /// subtitles are burned onto a generated black canvas at the chosen resolution.
    /// </summary>
    public bool InputIsAudioOnly { get; set; }

    /// <summary>
    /// The subtitle is a Blu-ray sup: burned in by overlaying its bitmaps rather than by rendering
    /// text, so <see cref="AssaSubtitleFileName"/> is the sup itself.
    /// </summary>
    public bool SubtitleIsImage { get; set; }

    /// <summary>
    /// ffmpeg codec name of the input's first audio track (e.g. "opus"), empty when unknown - so
    /// audio "copy" can fall back to AAC for a container that cannot play it (#16980).
    /// </summary>
    public string SourceAudioCodec { get; set; } = string.Empty;

    /// <summary>
    /// ffmpeg stream index of the audio track to keep ("-map 0:N"), or -1 to let ffmpeg pick one
    /// (#17525). Only set for a single video - batch files each have their own track layout.
    /// </summary>
    public int AudioStreamIndex { get; set; } = -1;

    [ObservableProperty] private string _size;

    [ObservableProperty] private string _status;

    public void AddSubtitleFileName(string subtitleFileName)
    {
        if (string.IsNullOrEmpty(subtitleFileName))
        {
            SubtitleFileName = string.Empty;
            SubtitleFileNameShort = string.Empty;
            return;
        }

        SubtitleFileName = subtitleFileName;
        SubtitleFileNameShort = Path.GetFileName(subtitleFileName);
    }

    public void AddInputVideoFileName(string inputVideoFileName)
    {
        InputVideoFileName = inputVideoFileName;
        if (inputVideoFileName.Length > 75)
        {
            InputVideoFileNameShort = Path.GetFileName(inputVideoFileName);
        }
        else
        {
            InputVideoFileNameShort = inputVideoFileName;
        }
    }

    public BurnInJobItem(string inputVideoFileName, int width, int height)
    {
        InputVideoFileName = string.Empty;
        InputVideoFileNameShort = string.Empty;
        SubtitleFileName = string.Empty;
        SubtitleFileNameShort = string.Empty;
        AddInputVideoFileName(inputVideoFileName);
        Width = width;
        Height = height;
        Resolution = $"{width}x{height}";
        Status = BurnInViewModel.StatusWaiting;

        OutputVideoFileName = string.Empty;
        SubtitleFileName = string.Empty;
        SubtitleFileNameShort = string.Empty;
        AssaSubtitleFileName = string.Empty;
        Size = string.Empty;
        VideoBitRate = string.Empty;
    }
}