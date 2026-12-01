using System;

namespace Nikse.SubtitleEdit.Features.Shared.Undocked;

/// <summary>
/// Which of the video player and waveform live in their own windows (#17218).
/// </summary>
public enum UndockMode
{
    None,
    Both,
    VideoOnly,
    WaveformOnly,
}

public static class UndockModeHelper
{
    public static bool IsVideoUndocked(UndockMode mode) => mode is UndockMode.Both or UndockMode.VideoOnly;

    public static bool IsWaveformUndocked(UndockMode mode) => mode is UndockMode.Both or UndockMode.WaveformOnly;

    /// <summary>
    /// The mode with the video and the waveform each undocked or not.
    /// </summary>
    public static UndockMode FromParts(bool videoUndocked, bool waveformUndocked)
    {
        if (videoUndocked)
        {
            return waveformUndocked ? UndockMode.Both : UndockMode.VideoOnly;
        }

        return waveformUndocked ? UndockMode.WaveformOnly : UndockMode.None;
    }

    /// <summary>
    /// Undocking or docking one of the two windows leaves the other as it is (#17329): undocking
    /// the waveform while only the video is undocked gives <see cref="UndockMode.Both"/>.
    /// </summary>
    public static UndockMode WithVideo(UndockMode mode, bool undocked) => FromParts(undocked, IsWaveformUndocked(mode));

    /// <inheritdoc cref="WithVideo"/>
    public static UndockMode WithWaveform(UndockMode mode, bool undocked) => FromParts(IsVideoUndocked(mode), undocked);

    /// <summary>
    /// The undock mode to restore on start-up. Settings from before #17218 only stored
    /// <c>UndockVideoControls</c>, which meant both windows, so an unknown or empty mode is
    /// treated as <see cref="UndockMode.Both"/>.
    /// </summary>
    public static UndockMode FromSettings(bool undocked, string? mode)
    {
        if (!undocked)
        {
            return UndockMode.None;
        }

        if (Enum.TryParse<UndockMode>(mode, ignoreCase: true, out var parsed) && parsed != UndockMode.None)
        {
            return parsed;
        }

        return UndockMode.Both;
    }
}
