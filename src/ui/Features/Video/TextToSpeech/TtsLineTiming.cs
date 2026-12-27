using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.IO;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech;

/// <summary>How much time the speech of a line has before it must be sped up.</summary>
internal static class TtsLineTiming
{
    private const double MaxBorrowedMs = 1000;

    /// <summary>
    /// Milliseconds the speech may go on after the line has ended: up to the next line, or for the
    /// last line up to <paramref name="lastLineLimitMs"/>, but never more than a second.
    /// </summary>
    /// <param name="next">The line after it, or null for the last line.</param>
    /// <param name="lastLineLimitMs">See <see cref="GetLastLineLimitMsAsync"/>.</param>
    public static double GetBorrowedMs(Paragraph line, Paragraph? next, double? lastLineLimitMs)
    {
        var limit = next?.StartTime.TotalMilliseconds ?? lastLineLimitMs ?? double.MaxValue;
        return Math.Clamp(limit - line.EndTime.TotalMilliseconds, 0, MaxBorrowedMs);
    }

    /// <summary>
    /// When the speech of the last line must have ended: at <paramref name="followingLineStartMs"/>
    /// when only some lines of the subtitle are spoken, else at the end of the video. Null when
    /// there is no video or its length is unknown.
    /// </summary>
    public static async Task<double?> GetLastLineLimitMsAsync(string? videoFileName, double? followingLineStartMs)
    {
        if (followingLineStartMs != null || string.IsNullOrEmpty(videoFileName) || !File.Exists(videoFileName))
        {
            return followingLineStartMs;
        }

        return await Task.Run(() => FfmpegMediaInfo2.TryGetDurationSeconds(videoFileName)) * 1000.0;
    }
}
