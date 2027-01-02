using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace Nikse.SubtitleEdit.Logic.Media;

public class FfmpegMediaInfo2
{
    public List<FfmpegTrackInfo> Tracks { get; set; }
    public Dimension Dimension { get; set; }

    /// <summary>
    /// The frame size as displayed: <see cref="Dimension"/> widened to the stream's display aspect
    /// ratio ("[SAR 64:45 DAR 16:9]"), so an anamorphic 720x576 PAL DVD gives 1024x576. Equal to
    /// <see cref="Dimension"/> for square pixels. This is the size ASSA LayoutResX/LayoutResY want.
    /// </summary>
    public Dimension DisplayDimension
    {
        get
        {
            var (w, h) = AdvancedSubStationAlpha.GetDisplayResolution(Dimension.Width, Dimension.Height, DisplayAspectRatio);
            return new Dimension(w, h);
        }
    }

    /// <summary>
    /// Display aspect ratio from ffmpeg's "DAR a:b" (after rotation), or 0 when not reported.
    /// </summary>
    public double DisplayAspectRatio { get; set; }
    public TimeCode? Duration { get; set; }
    public decimal FramesRate { get; set; }
    public decimal FramesRateNonNormalized { get; set; }

    private static readonly Regex ResolutionRegex = new Regex(@"\d\d+x\d\d+", RegexOptions.Compiled);
    private static readonly Regex DisplayAspectRatioRegex = new Regex(@"\bDAR (?<num>\d+):(?<den>\d+)", RegexOptions.Compiled);
    private static readonly Regex DurationRegex = new Regex(@"Duration: \d+[:\.,]\d+[:\.,]\d+[:\.,]\d+", RegexOptions.Compiled);
    private static readonly Regex StartRegex = new Regex(@"Duration: [^,\r\n]*, start: (?<start>-?\d+(?:\.\d+)?)", RegexOptions.Compiled);
    // "    timecode        : 10:00:00:00" (";" before the frames for drop-frame)
    private static readonly Regex TimeCodeTagRegex = new Regex(@"^\s*timecode\s*:\s*(?<tc>(?<h>\d{1,2}):(?<m>\d\d):(?<s>\d\d)[:;.,](?<f>\d{2,3}))\s*$", RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnoreCase);
    private static readonly Regex Fps1Regex = new Regex(@" \d+\.\d+ fps", RegexOptions.Compiled);
    private static readonly Regex Fps2Regex = new Regex(@" \d+ fps", RegexOptions.Compiled);
    // Match the language tag in the ffmpeg stream header prefix, e.g.
    //   "Stream #0:2(eng): Subtitle: ..."   or   "Stream #0:2[0x3](eng): ...".
    // Captures the 2-3 letter ISO code in group "lang".
    // "Stream #0:3..." - the stream index used in "-map 0:3"
    private static readonly Regex StreamIndexRegex = new Regex(@"^Stream #\d+:(?<index>\d+)", RegexOptions.Compiled);

    private static readonly Regex StreamLanguageRegex = new Regex(@"^Stream #\d+:\d+(?:\[[^\]]+\])?\((?<lang>[a-zA-Z]{2,3})\)", RegexOptions.Compiled);
    // Rotation side data ffmpeg prints under a video stream, e.g.
    //   "    Side data:"
    //   "      Display Matrix: rotation of -90.00 degrees" (ffmpeg 4.x prints "displaymatrix: rotation of ...").
    private static readonly Regex DisplayMatrixRotationRegex = new Regex(@"^(?:Display Matrix|displaymatrix): rotation of (?<deg>-?\d+(?:\.\d+)?) degrees", RegexOptions.Compiled);

    private FfmpegMediaInfo2()
    {
        Tracks = new List<FfmpegTrackInfo>();
    }

    // An input-only FFmpeg probe normally exits nonzero even when it reports all streams.
    internal static FfmpegMediaInfo2 ParseOnce(string videoFileName) =>
        ParseLog(RunFfmpegOnce(videoFileName, out _));

    public static FfmpegMediaInfo2 Parse(string videoFileName)
    {
        if (Configuration.IsRunningOnWindows)
        {
            if (string.IsNullOrEmpty(Se.Settings.General.FfmpegPath) ||
                !File.Exists(Se.Settings.General.FfmpegPath))
            {
                return new FfmpegMediaInfo2();
            }
        }

        var log = GetFfmpegLog(videoFileName);

        return ParseLog(log);
    }

    /// <summary>
    /// Returns the duration ffmpeg reports for the file, or null when ffmpeg is unavailable,
    /// prints no duration, or only guessed it from the bitrate. Runs ffmpeg once (no retry).
    /// </summary>
    public static double? TryGetDurationSeconds(string videoFileName)
    {
        if (Configuration.IsRunningOnWindows &&
            (string.IsNullOrEmpty(Se.Settings.General.FfmpegPath) || !File.Exists(Se.Settings.General.FfmpegPath)))
        {
            return null;
        }

        try
        {
            return ParseDurationSeconds(RunFfmpegOnce(videoFileName, out _));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Returns the start time ffmpeg reports for the file ("Duration: ..., start: 0.900000"), or
    /// null when ffmpeg is unavailable or prints none. Runs ffmpeg once (no retry).
    /// </summary>
    public static double? TryGetStartSeconds(string videoFileName)
    {
        if (Configuration.IsRunningOnWindows &&
            (string.IsNullOrEmpty(Se.Settings.General.FfmpegPath) || !File.Exists(Se.Settings.General.FfmpegPath)))
        {
            return null;
        }

        try
        {
            return ParseStartSeconds(RunFfmpegOnce(videoFileName, out _));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The start time code a professional export stores in its metadata (a QuickTime/MP4 "tmcd"
    /// track, an MXF material package time code), as ffmpeg prints it ("timecode : 10:00:00:00",
    /// ";" for drop-frame). Null when ffmpeg is unavailable or the file has none. Runs ffmpeg once.
    /// </summary>
    public static StartTimeCode? TryGetStartTimeCode(string videoFileName, double fallbackFrameRate)
    {
        if (Configuration.IsRunningOnWindows &&
            (string.IsNullOrEmpty(Se.Settings.General.FfmpegPath) || !File.Exists(Se.Settings.General.FfmpegPath)))
        {
            return null;
        }

        try
        {
            return ParseStartTimeCode(RunFfmpegOnce(videoFileName, out _), fallbackFrameRate);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the first "timecode : HH:MM:SS:FF" line of an ffmpeg log. The frames are converted
    /// with the video's frame rate (the fallback when the log has none) - the same way a typed
    /// "HH:MM:SS:FF" offset is - so 10:00:00:12 at 25 fps is 10 hours and 480 ms. Drop-frame labels
    /// count skipped numbers from the beginning of the timeline.
    /// </summary>
    internal static StartTimeCode? ParseStartTimeCode(string log, double fallbackFrameRate)
    {
        var match = TimeCodeTagRegex.Match(log);
        if (!match.Success)
        {
            return null;
        }

        var hours = int.Parse(match.Groups["h"].Value, CultureInfo.InvariantCulture);
        var minutes = int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture);
        var seconds = int.Parse(match.Groups["s"].Value, CultureInfo.InvariantCulture);
        var frames = int.Parse(match.Groups["f"].Value, CultureInfo.InvariantCulture);
        if (minutes >= 60 || seconds >= 60)
        {
            return null;
        }

        var frameRate = (double)ParseLog(log).FramesRateNonNormalized;
        if (frameRate <= 0)
        {
            frameRate = fallbackFrameRate > 0 ? fallbackFrameRate : 25;
        }

        if (frames >= Math.Ceiling(frameRate))
        {
            return null; // not a frame number at this rate - better nothing than a wrong offset
        }

        var label = match.Groups["tc"].Value;
        var nominal = DropFrameTimeCode.NominalRate(frameRate);
        if (nominal != 0 && label.Contains(';'))
        {
            var mediaMs = DropFrameTimeCode.ToMilliseconds(label, nominal, mediaTime: true);
            return new StartTimeCode(label, TimeSpan.FromMilliseconds(Math.Round(mediaMs, MidpointRounding.AwayFromZero)));
        }

        var ms = hours * 3_600_000L + minutes * 60_000L + seconds * 1000L +
                 (long)Math.Round(frames * 1000.0 / frameRate, MidpointRounding.AwayFromZero);
        return new StartTimeCode(match.Groups["tc"].Value, TimeSpan.FromMilliseconds(ms));
    }

    internal static double? ParseStartSeconds(string log)
    {
        var match = StartRegex.Match(log);
        if (!match.Success)
        {
            return null;
        }

        return double.TryParse(match.Groups["start"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var start)
            ? start
            : null;
    }

    internal static double? ParseDurationSeconds(string log)
    {
        // A bitrate-based estimate is the same kind of guess the player makes, so it is
        // no better than what we already have.
        if (log.Contains("Estimating duration from bitrate", StringComparison.Ordinal))
        {
            return null;
        }

        var match = DurationRegex.Match(log);
        if (!match.Success)
        {
            return null;
        }

        var ms = TimeCode.ParseToMilliseconds(match.Value.Split(' ')[1]);
        return ms > 0 ? ms / TimeCode.BaseUnit : null;
    }

    public long GetTotalFrames()
    {
        if (Duration == null)
        {
            return 0;
        }

        return (long)((double)FramesRateNonNormalized * Duration.TotalMilliseconds / TimeCode.BaseUnit);
    }

    public bool HasFrontCenterAudio(int trackNumber)
    {
        if (trackNumber < 0)
        {
            trackNumber = 0;
        }

        var audioTracks = Tracks.Where(track => track.TrackType == FfmpegTrackType.Audio).ToList();
        if (trackNumber >= audioTracks.Count)
        {
            return false;
        }

        var info = audioTracks[trackNumber].TrackInfo;
        return info.Contains("5.1", StringComparison.Ordinal) ||
               info.Contains("7.1", StringComparison.Ordinal) ||
               info.Contains("9.1", StringComparison.Ordinal);
    }

    internal static FfmpegMediaInfo2 ParseLog(string log)
    {
        var info = new FfmpegMediaInfo2();

        var fpsMatch = Fps1Regex.Match(log);
        if (!fpsMatch.Success)
        {
            fpsMatch = Fps2Regex.Match(log);
        }

        if (fpsMatch.Success)
        {
            var fps = fpsMatch.Value.Trim().Split(' ')[0];
            if (double.TryParse(fps, NumberStyles.Any, CultureInfo.InvariantCulture, out var f))
            {
                info.FramesRateNonNormalized = (decimal)f;
                info.FramesRate = NormalizeFrameRate(f);
            }
        }

        // `ffmpeg -i input` always exits non-zero (no output file), so GetFfmpegLog's
        // retry path runs every call and appends a second copy of the log. Without
        // deduping we'd report every Stream #N:M twice and downstream consumers (e.g.
        // the MP4 embedded-subtitles window) would show duplicate tracks.
        var seenStreamPrefixes = new HashSet<string>(StringComparer.Ordinal);

        // ffmpeg reports the STORED frame size on the "Stream #" line, which for phone
        // recordings is often landscape with a "Display Matrix: rotation of -90 degrees"
        // side-data entry that makes it portrait on playback. ffmpeg auto-rotates on
        // decode, so the frames every filter and encoder sees are the rotated ones.
        // Report those display dimensions here, otherwise callers such as burn-in size
        // the output (and the generated ASS PlayRes) to the unrotated frame and the
        // picture comes out stretched.
        var inDimensionStreamBlock = false;
        var rotationApplied = false;

        foreach (var line in log.SplitToLines())
        {
            var s = line.Trim();
            if (s.StartsWith("Stream #", StringComparison.Ordinal))
            {
                inDimensionStreamBlock = false;

                var resolutionMatch = ResolutionRegex.Match(s);
                if (resolutionMatch.Success)
                {
                    var parts = resolutionMatch.Value.Split('x');
                    if (info.Dimension.Width == 0 &&
                        parts.Length == 2 &&
                        int.TryParse(parts[0], out var w) &&
                        int.TryParse(parts[1], out var h))
                    {
                        info.Dimension = new Dimension(w, h);
                        inDimensionStreamBlock = true;

                        var darMatch = DisplayAspectRatioRegex.Match(s);
                        if (darMatch.Success &&
                            int.TryParse(darMatch.Groups["num"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var darNum) &&
                            int.TryParse(darMatch.Groups["den"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var darDen) &&
                            darNum > 0 && darDen > 0)
                        {
                            info.DisplayAspectRatio = (double)darNum / darDen;
                        }
                    }
                }

                var arr = s.Split(": ", 3, StringSplitOptions.None);
                if (arr.Length == 3)
                {
                    // arr[0] is the "Stream #N:M(LANG)" prefix — unique per stream. Skip
                    // any repeat caused by the retry path so we don't add the same track
                    // twice.
                    if (!seenStreamPrefixes.Add(arr[0]))
                    {
                        continue;
                    }

                    var streamIndexMatch = StreamIndexRegex.Match(arr[0]);
                    var streamIndex = streamIndexMatch.Success ? int.Parse(streamIndexMatch.Groups["index"].Value, CultureInfo.InvariantCulture) : -1;
                    var trackType = arr[1].Trim();
                    var trackInfo = arr[2].Trim();
                    // arr[0] still carries the "Stream #N:M(LANG)" prefix; parse the
                    // language tag from there since the rest of the parser drops it.
                    var language = string.Empty;
                    var langMatch = StreamLanguageRegex.Match(arr[0]);
                    if (langMatch.Success)
                    {
                        language = langMatch.Groups["lang"].Value;
                    }

                    if (trackType == FfmpegTrackType.Audio.ToString())
                    {
                        info.Tracks.Add(new FfmpegTrackInfo { TrackType = FfmpegTrackType.Audio, TrackInfo = trackInfo, Language = language, StreamIndex = streamIndex });
                    }
                    else if (trackType == FfmpegTrackType.Video.ToString())
                    {
                        info.Tracks.Add(new FfmpegTrackInfo { TrackType = FfmpegTrackType.Video, TrackInfo = trackInfo, Language = language, StreamIndex = streamIndex });
                    }
                    else if (trackType == FfmpegTrackType.Subtitle.ToString())
                    {
                        info.Tracks.Add(new FfmpegTrackInfo { TrackType = FfmpegTrackType.Subtitle, TrackInfo = trackInfo, Language = language, StreamIndex = streamIndex });
                    }
                    else
                    {
                        info.Tracks.Add(new FfmpegTrackInfo { TrackType = FfmpegTrackType.Other, TypeName = trackType, TrackInfo = trackInfo, Language = language, StreamIndex = streamIndex });
                    }
                }
            }
            else if (inDimensionStreamBlock && !rotationApplied)
            {
                var rotationMatch = DisplayMatrixRotationRegex.Match(s);
                if (rotationMatch.Success &&
                    double.TryParse(rotationMatch.Groups["deg"].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var degrees))
                {
                    // Guard against the duplicated retry log swapping a second time.
                    rotationApplied = true;

                    var normalized = ((degrees % 360) + 360) % 360;
                    if (Math.Abs(normalized - 90) < 1 || Math.Abs(normalized - 270) < 1)
                    {
                        info.Dimension = new Dimension(info.Dimension.Height, info.Dimension.Width);
                        if (info.DisplayAspectRatio > 0)
                        {
                            info.DisplayAspectRatio = 1.0 / info.DisplayAspectRatio;
                        }
                    }
                }
            }

            var match = DurationRegex.Match(line);
            if (match.Success)
            {
                var timeCodeString = match.Value.Split(' ')[1];
                info.Duration = new TimeCode(TimeCode.ParseToMilliseconds(timeCodeString));
            }
        }

        return info;
    }

    /// <summary>
    /// Snaps a reported frame rate to the closest known frame rate when it is very close,
    /// e.g. ffmpeg's two-decimal "23.98"/"29.97" become the canonical 23.976/29.97.
    /// </summary>
    internal static decimal NormalizeFrameRate(double frameRate)
    {
        // Common video frame rates (including NTSC variants)
        double[] knownRates =
        {
            23.976, 24.0, 25.0, 29.97, 30.0, 48.0, 50.0, 59.94, 60.0, 120.0
        };

        // Pick the CLOSEST known rate rather than the first one within a tolerance window.
        // 24.0 is only 0.024 from 23.976 (and 30.0 only 0.03 from 29.97), so the old
        // order-dependent "first within 0.05" check wrongly collapsed 24 -> 23.976 and
        // 30 -> 29.97 (issue #11847).
        var closest = knownRates[0];
        var smallestDiff = double.MaxValue;
        foreach (var known in knownRates)
        {
            var diff = Math.Abs(frameRate - known);
            if (diff < smallestDiff)
            {
                smallestDiff = diff;
                closest = known;
            }
        }

        // Only snap when genuinely close to a known rate; otherwise keep the exact value.
        if (smallestDiff < 0.06)
        {
            return (decimal)closest;
        }

        return (decimal)frameRate;
    }

    private static string GetFfmpegLog(string videoFileName)
    {
        var log = RunFfmpegOnce(videoFileName, out int exitCode);

        if (exitCode != 0)
        {
            var retryLog = RunFfmpegOnce(videoFileName, out int retryExitCode);
            log += $"{Environment.NewLine}--- RETRY ({retryExitCode}) ---{Environment.NewLine}{retryLog}";
        }

        return log;
    }

    private static string RunFfmpegOnce(string videoFileName, out int exitCode)
    {
        var sb = new StringBuilder();
        exitCode = -1;

        using (var process = GetFFmpegProcess(videoFileName))
        {
            process.OutputDataReceived += (_, args) => { if (args.Data != null)
            {
                sb.AppendLine(args.Data);
            } };
            process.ErrorDataReceived += (_, args) => { if (args.Data != null)
            {
                sb.AppendLine(args.Data);
            } };
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.StandardErrorEncoding = Encoding.UTF8;
            process.StartInfo.RedirectStandardError = true;

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (!process.WaitForExit(10_000))
            {
                try { process.Kill(true); } catch { /* ignore */ }
                sb.AppendLine("FFmpeg timed out after 10 seconds.");
            }

            process.WaitForExit(); // ensure we flush async output
            exitCode = process.ExitCode;
        }

        return sb.ToString();
    }

    private static Process GetFFmpegProcess(string inputFileName)
    {
        var ffmpegLocation = Configuration.Settings.General.FFmpegLocation;
        if (!Configuration.IsRunningOnWindows && (string.IsNullOrEmpty(ffmpegLocation) || !File.Exists(ffmpegLocation)))
        {
            ffmpegLocation = "ffmpeg";
        }

        return new Process
        {
            StartInfo =
            {
                FileName = ffmpegLocation,
                Arguments = $"-i \"{inputFileName}\" -hide_banner",
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
    }
}

/// <summary>
/// A video's embedded start time code: the label as stored ("10:00:00:00") and what it is as an offset.
/// </summary>
public record StartTimeCode(string Text, TimeSpan Offset);
