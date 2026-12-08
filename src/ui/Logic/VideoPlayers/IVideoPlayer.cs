using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic.VideoPlayers;

public interface IVideoPlayer
{
    string Name { get; }
    string FileName { get; }

    bool CanLoad();

    /// <summary>
    /// Loads a media file. Playback never starts by itself - the player comes up paused and
    /// only <see cref="Play"/> / <see cref="PlayOrPause"/> start it (issue #13329).
    /// </summary>
    /// <param name="startPositionSeconds">
    /// Where the first presented frame should be. Seeking after the file is up leaves the player
    /// showing 0:00 for a few hundred milliseconds and then visibly jumping, so callers that
    /// already know the wanted position (session restore, fullscreen, undock) pass it here.
    /// </param>
    Task LoadFile(string fileName, double startPositionSeconds = 0);
    void CloseFile();

    void Play();
    void PlayOrPause();
    void Pause();
    void Stop();
    AudioTrackInfo? ToggleAudioTrack();

    /// <summary>
    /// The audio tracks of the open file, or an empty list when the player cannot enumerate
    /// them. <see cref="AudioTrackInfo.Id"/> is the 1-based track number among the audio tracks
    /// (mpv's "aid"), which is what recent files remember; <see cref="AudioTrackInfo.FfIndex"/>
    /// is the stream index ffmpeg uses for waveform extraction.
    /// </summary>
    List<AudioTrackInfo> GetAudioTracks() => [];

    /// <summary>Switches playback to the audio track with the given <see cref="AudioTrackInfo.Id"/>.</summary>
    void SetAudioTrack(int trackId)
    {
    }

    /// <summary>True when <see cref="SetAudioDelay"/> moves the audio (mpv).</summary>
    bool SupportsAudioDelay => false;

    /// <summary>
    /// Plays the audio this many seconds later (negative = earlier) than the picture - the live
    /// preview of Video > Sync audio track.
    /// </summary>
    void SetAudioDelay(double seconds)
    {
    }

    bool IsPlaying { get; }
    bool IsPaused { get; }

    double Position { get; set; }
    double Duration { get; }

    /// <summary>
    /// Seeks to a subtitle's start so the subtitle's first frame is shown. <see cref="Position"/>
    /// reports <paramref name="seconds"/> afterwards, like any seek; only the frame the player
    /// picks may differ (mpv shows a frame up to 5 ms before an exact seek target, #17495).
    /// </summary>
    void SeekToSubtitleStart(double seconds)
    {
        Position = seconds;
    }

    int VolumeMaximum { get; }
    double Volume { get; set; }

    double Speed { get; set; }

    /// <summary>
    /// True when the player can report "the seek has landed" exactly (mpv's
    /// MPV_EVENT_PLAYBACK_RESTART) via <see cref="HasPlaybackRestartedSince"/>.
    /// </summary>
    bool SupportsPlaybackRestartEvents => false;

    /// <summary>
    /// Whether playback output has (re)started - a seek finished or a file started -
    /// since the given Stopwatch timestamp. Only meaningful when
    /// <see cref="SupportsPlaybackRestartEvents"/> is true.
    /// <para>
    /// While a seek issued through <see cref="Position"/> is still outstanding this answers for
    /// that seek: it stays false until the restart caused by the newest seek has been seen, so a
    /// restart from something else cannot be mistaken for "the seek has landed".
    /// </para>
    /// </summary>
    bool HasPlaybackRestartedSince(long stopwatchTimestamp) => false;

    /// <summary>
    /// Saves the decoded frame on screen (no subtitles or OSD) as a png when it is the frame at
    /// <paramref name="seconds"/>, so a preview can skip an ffmpeg seek and decode. False when
    /// the player cannot, or shows another frame (e.g. a seek is still landing).
    /// </summary>
    bool TrySaveCurrentFrame(string pngFileName, double seconds) => false;
}
