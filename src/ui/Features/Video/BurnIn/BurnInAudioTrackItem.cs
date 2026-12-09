namespace Nikse.SubtitleEdit.Features.Video.BurnIn;

/// <summary>An audio track of the input video, for the Burn-In audio track picker (#17525).</summary>
public sealed class BurnInAudioTrackItem
{
    /// <summary>The ffmpeg stream index ("Stream #0:N"), as used in "-map 0:N".</summary>
    public int StreamIndex { get; init; }

    public string Display { get; init; } = string.Empty;

    public override string ToString() => Display;
}
