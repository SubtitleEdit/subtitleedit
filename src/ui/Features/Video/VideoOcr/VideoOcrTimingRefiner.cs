using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.VideoOcr;

/// <summary>
/// Sharpens the subtitle boundaries after line building. The scan samples the video at a
/// few frames per second, so every start/end time snaps to that grid - 200ms bins at the
/// default 5 fps. For each boundary this re-extracts just the source frames around it
/// (see <see cref="GetSearchWindow"/>), computes the same brightness masks the grouper uses, and
/// finds the frame where the subtitle actually appears or disappears. No OCR is involved,
/// so the cost is two tiny ffmpeg calls per subtitle.
/// </summary>
public static class VideoOcrTimingRefiner
{
    // Used only when a frame's real timestamp could not be parsed from ffmpeg's showinfo.
    private const double FallbackStepMs = 20;

    // A frame this close below the similarity threshold probably shows the text too, with a
    // bright background moving behind it.
    private const int NearlySimilarMargin = 10;

    public sealed class Context
    {
        public string VideoFileName { get; init; } = string.Empty;

        /// <summary>Folder with the coarse scan frames ("img%06d.jpg"), used for reference masks.</summary>
        public string FramesFolder { get; init; } = string.Empty;

        public double CoarseFps { get; init; }

        /// <summary>Video time of the first coarse frame (the scanned range's start), so
        /// a line's video time maps back to its frame file in <see cref="FramesFolder"/>.</summary>
        public double OffsetMs { get; init; }

        /// <summary>How far the player's timeline (all times here) is ahead of ffmpeg's "-ss" (#16966).</summary>
        public double TimelineOffsetMs { get; init; }
        public int BrightnessMinimum { get; init; }
        public int ImageSimilarityPercent { get; init; }

        /// <summary>The crop/scale part of the extraction filter, identical to the scan's.</summary>
        public string CropAndScaleFilter { get; init; } = string.Empty;
    }

    public static async Task RefineAsync(
        List<VideoOcrLineBuilder.OcrLine> lines,
        Context context,
        Action<int, int>? progress,
        CancellationToken cancellationToken)
    {
        if (lines.Count == 0 || context.CoarseFps <= 0 || context.CoarseFps >= 25)
        {
            return; // the scan grid is already fine enough
        }

        var done = 0;
        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2),
        };

        await Parallel.ForEachAsync(lines, options, async (line, ct) =>
        {
            await RefineLineAsync(line, context, ct);
            progress?.Invoke(Interlocked.Increment(ref done), lines.Count);
        });

        // Refining both sides of a shared boundary independently can create a small
        // overlap; the earlier line's (usually better-anchored) end wins.
        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i].StartMs < lines[i - 1].EndMs)
            {
                lines[i].StartMs = lines[i - 1].EndMs;
            }
        }
    }

    private static async Task RefineLineAsync(VideoOcrLineBuilder.OcrLine line, Context context, CancellationToken cancellationToken)
    {
        var coarseStepMs = 1000.0 / context.CoarseFps;

        // Start: first seen on the coarse frame at StartMs. End: last seen on the coarse frame
        // before EndMs. GetSearchWindow tells how far the real change can be from those times.
        var startReference = LoadCoarseMask(context, (int)Math.Round((line.StartMs - context.OffsetMs) * context.CoarseFps / 1000.0));
        if (startReference != null)
        {
            var (windowStart, windowEnd) = GetSearchWindow(line.StartMs, coarseStepMs);
            var frames = await ExtractWindowAsync(context, windowStart, windowEnd, cancellationToken);
            var similarities = GetSimilarities(frames, startReference, context);
            line.StartMs = RefineStart(
                line.StartMs,
                line.EndMs,
                AtLeast(similarities, context.ImageSimilarityPercent),
                AtLeast(similarities, context.ImageSimilarityPercent - NearlySimilarMargin));
            CleanUp(frames);
        }

        var endReference = LoadCoarseMask(context, (int)Math.Round((line.EndMs - context.OffsetMs) * context.CoarseFps / 1000.0) - 1);
        if (endReference != null)
        {
            var (windowStart, windowEnd) = GetSearchWindow(line.EndMs, coarseStepMs);
            var frames = await ExtractWindowAsync(context, windowStart, windowEnd, cancellationToken);
            line.EndMs = RefineEnd(line.StartMs, line.EndMs, AtLeast(GetSimilarities(frames, endReference, context), context.ImageSimilarityPercent));
            CleanUp(frames);
        }
    }

    /// <summary>
    /// The part of the video that can hold the change behind a coarse time. The scan's ffmpeg
    /// "fps" filter rounds to the nearest output frame, so a coarse frame shows the video up to
    /// half a step after its own time: text appearing at 40.28 is already on the frame at 40.2.
    /// The change is therefore up to half a step before or after the coarse time. The full step
    /// before it costs little and still covers a coarse frame that missed the text.
    /// </summary>
    internal static (double StartMs, double EndMs) GetSearchWindow(double coarseMs, double coarseStepMs)
    {
        return (Math.Max(0, coarseMs - coarseStepMs), coarseMs + coarseStepMs / 2.0);
    }

    /// <summary>
    /// The start from the search window's frames, before or after the coarse start.
    /// <paramref name="nearlySimilar"/> holds the same frames with a lower threshold: when the
    /// frame before the found start is nearly similar the text was probably already there, so
    /// the start does not move later than the coarse one.
    /// </summary>
    internal static double RefineStart(
        double startMs,
        double endMs,
        IReadOnlyList<(double TimeMs, bool IsSimilar)> frames,
        IReadOnlyList<(double TimeMs, bool IsSimilar)> nearlySimilar)
    {
        var refined = PickTransition(frames, findStart: true, FallbackStepMs);
        if (!refined.HasValue || refined.Value >= endMs)
        {
            return startMs;
        }

        if (refined.Value > startMs)
        {
            for (var i = 1; i < frames.Count; i++)
            {
                if (frames[i].IsSimilar)
                {
                    return nearlySimilar[i - 1].IsSimilar ? startMs : refined.Value;
                }
            }
        }

        return refined.Value;
    }

    /// <summary>
    /// The end from the search window's frames, before or after the coarse end. Text still shown
    /// on the window's last frame has no visible end there (the scanned range or the video stops
    /// first), so that never moves the end later.
    /// </summary>
    internal static double RefineEnd(double startMs, double endMs, IReadOnlyList<(double TimeMs, bool IsSimilar)> frames)
    {
        var refined = PickTransition(frames, findStart: false, FallbackStepMs);
        if (!refined.HasValue || refined.Value <= startMs || (frames[^1].IsSimilar && refined.Value > endMs))
        {
            return endMs;
        }

        return refined.Value;
    }

    /// <summary>
    /// The pure decision: given the boundary window's frames flagged similar/not-similar to
    /// the in-subtitle reference, the subtitle starts at the first similar frame - and ends
    /// where the frame after the last similar one begins (that is the moment the text is
    /// gone; the fallback step covers a last similar frame at the window's edge). Null when
    /// no frame matches (a fade or borderline mask - the coarse time is kept).
    /// </summary>
    internal static double? PickTransition(IReadOnlyList<(double TimeMs, bool IsSimilar)> frames, bool findStart, double fallbackStepMs)
    {
        if (findStart)
        {
            foreach (var frame in frames)
            {
                if (frame.IsSimilar)
                {
                    return frame.TimeMs;
                }
            }

            return null;
        }

        for (var i = frames.Count - 1; i >= 0; i--)
        {
            if (frames[i].IsSimilar)
            {
                return i + 1 < frames.Count ? frames[i + 1].TimeMs : frames[i].TimeMs + fallbackStepMs;
            }
        }

        return null;
    }

    private static List<(double TimeMs, bool IsSimilar)> AtLeast(List<(double TimeMs, double Percent)> similarities, int thresholdPercent)
    {
        return similarities.Select(p => (p.TimeMs, p.Percent >= thresholdPercent)).ToList();
    }

    /// <summary>How much each frame looks like the reference; -1 for an unreadable or blank one.</summary>
    private static List<(double TimeMs, double Percent)> GetSimilarities(
        List<(string FileName, double TimeMs)> frames, byte[] reference, Context context)
    {
        var result = new List<(double, double)>(frames.Count);
        foreach (var frame in frames)
        {
            var percent = -1.0;
            var mask = VideoOcrFrameGrouper.MakeThumbnail(frame.FileName, context.BrightnessMinimum);
            if (mask != null && mask.Length == reference.Length)
            {
                if (context.BrightnessMinimum <= 0)
                {
                    percent = VideoOcrFrameGrouper.GetSimilarityPercent(reference, mask);
                }
                else if (!VideoOcrFrameGrouper.IsBlank(mask))
                {
                    percent = VideoOcrFrameGrouper.GetMaskSimilarityPercent(reference, mask);
                }
            }

            result.Add((frame.TimeMs, percent));
        }

        return result;
    }

    private static byte[]? LoadCoarseMask(Context context, int frameIndex)
    {
        if (frameIndex < 0)
        {
            return null;
        }

        var fileName = Path.Combine(context.FramesFolder, $"img{frameIndex:000000}.jpg");
        if (!File.Exists(fileName))
        {
            return null;
        }

        var mask = VideoOcrFrameGrouper.MakeThumbnail(fileName, context.BrightnessMinimum);
        if (mask == null || (context.BrightnessMinimum > 0 && VideoOcrFrameGrouper.IsBlank(mask)))
        {
            return null;
        }

        return mask;
    }

    /// <summary>
    /// Extracts every source frame in the window (no resampling) and pairs each with its real
    /// timestamp, parsed from ffmpeg's showinfo filter. Assuming a uniform grid instead put
    /// each label off by up to one source frame - the dominant part of the remaining error.
    /// </summary>
    private static async Task<List<(string FileName, double TimeMs)>> ExtractWindowAsync(
        Context context, double windowStartMs, double windowEndMs, CancellationToken cancellationToken)
    {
        // ffmpeg's "-t" can drop the last frame of the window (it rounds to the frame rate, which
        // matters for low ones), so ask for more and cut by the frames' real times below.
        const double extraMs = 150;
        var lengthMs = windowEndMs - windowStartMs + extraMs;

        var folder = Path.Combine(context.FramesFolder, "refine_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        // The seek is on ffmpeg's timeline; frame times come back relative to it.
        var seekMs = Math.Max(0, windowStartMs - context.TimelineOffsetMs);
        var baseMs = seekMs + context.TimelineOffsetMs;
        var arguments = "-nostdin -y " +
                        $"-ss {(seekMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture)} " +
                        $"-i \"{context.VideoFileName}\" " +
                        $"-t {(lengthMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture)} " +
                        $"-vf \"showinfo,{context.CropAndScaleFilter}\" " +
                        $"-q:v 2 \"{Path.Combine(folder, "f%03d.jpg")}\"";

        // showinfo logs one line per frame: "... n:  3 ... pts_time:0.125208 ..." - the
        // frame's timestamp relative to the seek point.
        var frameTimes = new Dictionary<int, double>();
        using var process = FfmpegGenerator.GetProcess(arguments, (_, e) =>
        {
            if (e.Data == null || !e.Data.Contains("pts_time:"))
            {
                return;
            }

            var match = ShowInfoRegex.Match(e.Data);
            if (match.Success &&
                int.TryParse(match.Groups[1].Value, out var frameNumber) &&
                double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ptsSeconds))
            {
                lock (frameTimes)
                {
                    frameTimes[frameNumber] = baseMs + Math.Max(0, ptsSeconds) * 1000.0;
                }
            }
        });
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(true);
                }
            }
            catch
            {
                // ignore
            }

            throw;
        }

        var files = Directory.GetFiles(folder, "*.jpg").OrderBy(p => p, StringComparer.Ordinal).ToList();
        if (files.Count == 0)
        {
            // CleanUp works off the first frame's path, so with no frames the folder was never
            // removed - one leaked "refine_<guid>" directory per boundary ffmpeg produced nothing for.
            try
            {
                Directory.Delete(folder, true);
            }
            catch
            {
                // ignore
            }

            return new List<(string, double)>();
        }

        var result = new List<(string, double)>(files.Count);
        for (var i = 0; i < files.Count; i++)
        {
            // Output file f001.jpg is showinfo frame n:0. Frames whose line got lost fall
            // back to a uniform grid - still within one coarse interval of the truth.
            double time;
            lock (frameTimes)
            {
                time = frameTimes.TryGetValue(i, out var t) ? t : windowStartMs + i * FallbackStepMs;
            }

            // The first frame always stays: CleanUp finds the folder by it.
            if (i > 0 && time > windowEndMs + 1)
            {
                break;
            }

            result.Add((files[i], time));
        }

        return result;
    }

    private static readonly System.Text.RegularExpressions.Regex ShowInfoRegex = new(
        @" n:\s*(\d+).*?\spts_time:([0-9.]+)",
        System.Text.RegularExpressions.RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));

    private static void CleanUp(List<(string FileName, double TimeMs)> frames)
    {
        if (frames.Count == 0)
        {
            return;
        }

        try
        {
            Directory.Delete(Path.GetDirectoryName(frames[0].FileName)!, true);
        }
        catch
        {
            // ignore
        }
    }
}
