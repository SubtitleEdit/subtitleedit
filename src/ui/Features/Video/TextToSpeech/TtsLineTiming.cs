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
    /// last line up to the end of the video, but never more than a second.
    /// </summary>
    /// <param name="next">The line after it, or null for the last line.</param>
    /// <param name="videoDurationMs">Length of the video, or null when there is none or it is unknown.</param>
    public static double GetBorrowedMs(Paragraph line, Paragraph? next, double? videoDurationMs)
    {
        var limit = next?.StartTime.TotalMilliseconds ?? videoDurationMs ?? double.MaxValue;
        return Math.Clamp(limit - line.EndTime.TotalMilliseconds, 0, MaxBorrowedMs);
    }

    public static async Task<double?> GetVideoDurationMsAsync(string? videoFileName)
    {
        if (string.IsNullOrEmpty(videoFileName) || !File.Exists(videoFileName))
        {
            return null;
        }

        return await Task.Run(() => FfmpegMediaInfo2.TryGetDurationSeconds(videoFileName)) * 1000.0;
    }
}
