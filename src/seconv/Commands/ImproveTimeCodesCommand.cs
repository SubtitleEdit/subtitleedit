using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using SeConv.Core;
using SeConv.Helpers;
using Spectre.Console.Cli;

namespace SeConv.Commands;

[Description("Improve the time codes of a roughly synced subtitle using forced alignment.")]
internal sealed class ImproveTimeCodesCommand : AsyncCommand<ImproveTimeCodesCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<SUBTITLE>")]
        [Description("Input SRT, ASS or SSA subtitle")]
        public string Subtitle { get; init; } = "";

        [CommandOption("--media <PATH>")]
        [Description("Audio or video file containing the dialogue")]
        public string? Media { get; init; }

        [CommandOption("--aligner-model <PATH>")]
        [Description("Crisp ASR forced aligner model (.gguf)")]
        public string? AlignerModel { get; init; }

        [CommandOption("--crispasr <PATH>")]
        [Description("Path to the Crisp ASR executable. Defaults to crispasr on PATH.")]
        public string? CrispAsr { get; init; }

        [CommandOption("--output <PATH>")]
        [Description("New subtitle file. Defaults to <input>.retimed.<extension>.")]
        public string? Output { get; init; }

        [CommandOption("--max-shift <SECONDS>")]
        [Description("Maximum start shift in seconds (0.1 to 10, default 0.5)")]
        public double MaxShift { get; init; } = new SubtitleRetimer.Options().MaxShiftSeconds;

        [CommandOption("--min-gap <MS>")]
        [Description("Minimum gap between cues in milliseconds (default: libse's minimum gap setting)")]
        public int? MinGap { get; init; }

        [CommandOption("--json")]
        [Description("Write a JSON result with the cue numbers left for review")]
        public bool Json { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        if (!double.IsFinite(settings.MaxShift) || settings.MaxShift is < 0.1 or > 10)
        {
            throw new ArgumentException("--max-shift must be between 0.1 and 10 seconds.");
        }

        if (settings.MinGap is < 0 or > 1000)
        {
            throw new ArgumentException("--min-gap must be between 0 and 1000 milliseconds.");
        }

        var media = RequireFile(settings.Media, "--media");
        var model = RequireFile(settings.AlignerModel, "--aligner-model");
        var input = RequireFile(settings.Subtitle, "Subtitle");
        var output = Path.GetFullPath(settings.Output ?? Path.ChangeExtension(input, "retimed" + Path.GetExtension(input)));
        if (!Path.GetExtension(output).Equals(Path.GetExtension(input), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The output must have the same extension as the input.");
        }

        if (File.Exists(output))
        {
            throw new IOException($"Output already exists: {output}");
        }

        var (subtitle, format) = LibSEIntegration.LoadSubtitleWithFormat(input);
        if (format is not (SubRip or AdvancedSubStationAlpha or SubStationAlpha))
        {
            throw new ArgumentException("Improve time codes supports SRT, ASS and SSA subtitles.");
        }

        if (subtitle.Paragraphs.Count == 0)
        {
            throw new ArgumentException("The subtitle contains no cues.");
        }

        var executable = settings.CrispAsr == null
            ? FindOnPath("crispasr") ?? throw new ArgumentException("crispasr was not found on PATH. Add its folder to PATH or pass --crispasr <path>.")
            : RequireFile(settings.CrispAsr, "--crispasr");
        var ffmpeg = FindOnPath("ffmpeg") ?? throw new ArgumentException("ffmpeg was not found on PATH. Install FFmpeg or add its folder to PATH.");
        var ffprobe = FindOnPath("ffprobe") ?? throw new ArgumentException("ffprobe was not found on PATH. Install FFmpeg or add its folder to PATH.");
        var minGapSeconds = (settings.MinGap ?? Configuration.Settings.General.MinimumMillisecondsBetweenLines) / 1000.0;
        var work = Directory.CreateTempSubdirectory("seconv-retime-");
        try
        {
            // The shared window cutter stream-copies PCM, just as it does in the desktop tool.
            // Decode once so seeking in compressed media does not depend on packet boundaries.
            var wave = Path.Combine(work.FullName, "audio.wav");
            var isTransportStream = FileUtil.IsTransportStream(media) || FileUtil.IsM2TransportStream(media);
            var startSeconds = isTransportStream ? 0 : await ProbeStartSecondsAsync(ffprobe, media, cancellationToken);
            await RunMediaToolAsync(ffmpeg, BuildExtractArguments(media, wave, GetTimelineStart(subtitle, startSeconds)), cancellationToken);
            var duration = await ProbeAudioDurationAsync(ffprobe, wave, cancellationToken);
            using var audio = new FfmpegWindowAudioSource(ffmpeg, wave, duration, work.FullName);
            var runner = new CrispAsrAlignOnlyRunner(executable, model);
            var options = new SubtitleRetimer.Options { MaxShiftSeconds = settings.MaxShift, MinGapSeconds = minGapSeconds };
            var lines = subtitle.Paragraphs.Select(p => new SubtitleRetimer.Line(
                p.IsComment ? string.Empty : p.Text ?? string.Empty, p.StartTime.TotalSeconds, p.EndTime.TotalSeconds)).ToArray();
            var results = await new SubtitleRetimer(runner, audio, options).RetimeAsync(lines, cancellationToken: cancellationToken);
            var (changed, review) = Apply(subtitle, lines, results, options.MinGapSeconds);
            cancellationToken.ThrowIfCancellationRequested();
            await SaveNewAsync(subtitle, format, output, cancellationToken);

            var reviewCues = CueRows(results, r => SubtitleRetimer.IsUnconfirmed(r.Status));
            // A window the aligner could not process leaves its cues where they were; the rest
            // of the file is still worth keeping, so they are reported rather than fatal.
            var failedCues = CueRows(results, r => r.Status == SubtitleRetimer.LineStatus.Failed);
            if (settings.Json)
            {
                JsonOut.Write(new { output, total = lines.Length, changed, reviewCues, failedCues });
            }
            else
            {
                Console.WriteLine($"Retimed {changed} of {lines.Length} cues. Cues to review: {review}.");
                WriteCueRows("Review cue rows", reviewCues);
                if (failedCues.Length > 0)
                {
                    Console.WriteLine($"The aligner failed on {failedCues.Length} cues; they keep their original times.");
                    WriteCueRows("Failed cue rows", failedCues);
                }

                Console.WriteLine(output);
            }
            return 0;
        }
        finally
        {
            try
            {
                work.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Temp cleanup is best effort: a file still held open must not fail a finished run.
            }
        }
    }

    private static int[] CueRows(IReadOnlyList<SubtitleRetimer.LineResult> results, Func<SubtitleRetimer.LineResult, bool> predicate)
        => Enumerable.Range(0, results.Count).Where(i => predicate(results[i])).Select(i => i + 1).ToArray();

    private static void WriteCueRows(string label, int[] rows)
    {
        if (rows.Length == 0)
        {
            return;
        }

        var remaining = rows.Length > 20 ? $", and {rows.Length - 20} more" : "";
        Console.WriteLine($"{label}: {string.Join(", ", rows.Take(20))}{remaining}");
    }

    /// <summary>The full path of an executable on PATH, or null.</summary>
    internal static string? FindOnPath(string name)
    {
        var fileName = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var folder in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(folder.Trim('"'), fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // malformed PATH entry
            }
        }

        return null;
    }

    internal static (int Changed, int Review) Apply(
        Subtitle subtitle, SubtitleRetimer.Line[] lines, IReadOnlyList<SubtitleRetimer.LineResult> results, double minGapSeconds)
    {
        var placements = results.Select((r, i) => SubtitleRetimer.IsMove(r.Status) && !SubtitleRetimer.IsUnconfirmed(r.Status)
            ? new SubtitleRetimer.Placement(r.StartSeconds, r.EndSeconds, true)
            : new SubtitleRetimer.Placement(
                r.Fallback?.StartSeconds ?? lines[i].StartSeconds, r.Fallback?.EndSeconds ?? lines[i].EndSeconds, false)).ToArray();
        SubtitleRetimer.Settle(lines, placements, minGapSeconds);

        var changed = 0;
        for (var i = 0; i < placements.Length; i++)
        {
            var start = Math.Round(placements[i].StartSeconds * 1000);
            var end = Math.Round(placements[i].EndSeconds * 1000);
            var cue = subtitle.Paragraphs[i];
            if (start != cue.StartTime.TotalMilliseconds || end != cue.EndTime.TotalMilliseconds)
            {
                cue.StartTime.TotalMilliseconds = start;
                cue.EndTime.TotalMilliseconds = end;
                changed++;
            }
        }

        return (changed, results.Count(r => SubtitleRetimer.IsUnconfirmed(r.Status)));
    }

    private static string RequireFile(string? path, string name)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new ArgumentException($"{name} requires an existing file: {path}");
        }

        return Path.GetFullPath(path);
    }

    private static async Task SaveNewAsync(Subtitle subtitle, SubtitleFormat format, string output, CancellationToken token)
    {
        var directory = Path.GetDirectoryName(output)!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetRandomFileName());
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (stream)
            await using (var writer = new StreamWriter(stream))
            {
                await writer.WriteAsync(format.ToText(subtitle, Path.GetFileNameWithoutExtension(output)).AsMemory(), token);
            }

            token.ThrowIfCancellationRequested();
            File.Move(temp, output, overwrite: false);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    /// <summary>
    /// Where the file's first sample is on the subtitle's timeline. Subtitle Edit counts from the
    /// file's raw timestamps, other players often from the file's start: when every cue is over
    /// before the first raw timestamp, the subtitle must be counting from the file's start.
    /// </summary>
    internal static double GetTimelineStart(Subtitle subtitle, double startSeconds)
        => subtitle.Paragraphs.All(p => p.EndTime.TotalSeconds <= startSeconds) ? 0 : startSeconds;

    /// <summary>
    /// The arguments that decode the first audio track to 16 kHz mono PCM on the subtitle's
    /// timeline, like the desktop tool. "aresample=async=1:first_pts=0" keeps a late start and gaps
    /// in the audio timestamps as silence: a WAV has no timestamps, so without it everything after
    /// one came out early (#15385). ffmpeg also counts from the file's start time while players use
    /// the raw timestamps, so <paramref name="startSeconds"/> is padded back on (#16966).
    /// </summary>
    internal static string[] BuildExtractArguments(string media, string wave, double startSeconds)
    {
        var filter = "aresample=async=1:first_pts=0";
        var delay = (int)Math.Round(Math.Clamp(startSeconds, 0, int.MaxValue / 1000.0) * 1000.0);
        if (delay > 0)
        {
            filter += string.Create(CultureInfo.InvariantCulture, $",adelay=delays={delay}:all=1");
        }

        return ["-nostdin", "-v", "error", "-i", media, "-map", "0:a:0", "-af", filter, "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", wave];
    }

    /// <summary>The start time of the file's container, or 0 when it has none ("N/A").</summary>
    private static async Task<double> ProbeStartSecondsAsync(string ffprobe, string media, CancellationToken token)
    {
        var stdout = await RunMediaToolAsync(ffprobe,
            ["-v", "error", "-show_entries", "format=start_time", "-of", "json", "-i", media], token);
        using var data = JsonDocument.Parse(stdout);
        return data.RootElement.TryGetProperty("format", out var format) && format.TryGetProperty("start_time", out var start) &&
               double.TryParse(start.GetString(), CultureInfo.InvariantCulture, out var seconds) && double.IsFinite(seconds)
            ? seconds
            : 0;
    }

    private static async Task<double> ProbeAudioDurationAsync(string ffprobe, string media, CancellationToken token)
    {
        var stdout = await RunMediaToolAsync(ffprobe,
            ["-v", "error", "-show_entries", "format=duration", "-of", "json", "-i", media], token);
        using var data = JsonDocument.Parse(stdout);
        if (!data.RootElement.TryGetProperty("format", out var format) || !format.TryGetProperty("duration", out var duration) ||
            !double.TryParse(duration.GetString(), CultureInfo.InvariantCulture, out var seconds) || !double.IsFinite(seconds) || seconds <= 0)
        {
            throw new InvalidOperationException("The media needs a non-empty audio stream.");
        }

        return seconds;
    }

    private static async Task<string> RunMediaToolAsync(string executable, string[] arguments, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            StandardErrorEncoding = Encoding.UTF8,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var arg in arguments)
        {
            info.ArgumentList.Add(arg);
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {executable}.");
        var stdout = process.StandardOutput.ReadToEndAsync(token);
        var stderr = process.StandardError.ReadToEndAsync(token);
        try
        {
            await process.WaitForExitAsync(token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            throw;
        }

        var error = await stderr;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{Path.GetFileNameWithoutExtension(executable)} could not read the audio: {error.Trim()}");
        }

        return await stdout;
    }
}
