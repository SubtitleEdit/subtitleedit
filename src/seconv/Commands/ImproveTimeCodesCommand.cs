using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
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
            ? (OperatingSystem.IsWindows() ? "crispasr.exe" : "crispasr")
            : RequireFile(settings.CrispAsr, "--crispasr");
        var work = Directory.CreateTempSubdirectory("seconv-retime-");
        try
        {
            // The shared window cutter stream-copies PCM, just as it does in the desktop tool.
            // Decode once so seeking in compressed media does not depend on packet boundaries.
            var wave = Path.Combine(work.FullName, "audio.wav");
            await RunMediaToolAsync("ffmpeg",
                ["-nostdin", "-v", "error", "-i", media, "-map", "0:a:0", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", wave],
                cancellationToken);
            var duration = await ProbeAudioDurationAsync(wave, cancellationToken);
            using var audio = new FfmpegWindowAudioSource("ffmpeg", wave, duration, work.FullName);
            var runner = new CrispAsrAlignOnlyRunner(executable, model);
            var options = new SubtitleRetimer.Options { MaxShiftSeconds = settings.MaxShift };
            var lines = subtitle.Paragraphs.Select(p => new SubtitleRetimer.Line(
                p.IsComment ? string.Empty : p.Text ?? string.Empty, p.StartTime.TotalSeconds, p.EndTime.TotalSeconds)).ToArray();
            var results = await new SubtitleRetimer(runner, audio, options).RetimeAsync(lines, cancellationToken: cancellationToken);
            if (results.Any(r => r.Status == SubtitleRetimer.LineStatus.Failed))
            {
                throw new InvalidOperationException("The aligner failed on one or more audio windows. No output was written.");
            }

            var (changed, review) = Apply(subtitle, lines, results, options.MinGapSeconds);
            cancellationToken.ThrowIfCancellationRequested();
            await SaveNewAsync(subtitle, format, output, cancellationToken);

            var reviewCues = Enumerable.Range(0, results.Count)
                .Where(i => SubtitleRetimer.IsUnconfirmed(results[i].Status))
                .Select(i => i + 1).ToArray();
            if (settings.Json)
            {
                JsonOut.Write(new { output, total = lines.Length, changed, reviewCues });
            }
            else
            {
                Console.WriteLine($"Retimed {changed} of {lines.Length} cues. Cues left unchanged for review: {review}.");
                if (review > 0)
                {
                    var remaining = review > 20 ? $", and {review - 20} more" : "";
                    Console.WriteLine($"Review cue rows: {string.Join(", ", reviewCues.Take(20))}{remaining}");
                }

                Console.WriteLine(output);
            }
            return 0;
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    internal static (int Changed, int Review) Apply(
        Subtitle subtitle, SubtitleRetimer.Line[] lines, IReadOnlyList<SubtitleRetimer.LineResult> results, double minGapSeconds)
    {
        var placements = results.Select((r, i) => SubtitleRetimer.IsMove(r.Status) && !SubtitleRetimer.IsUnconfirmed(r.Status)
            ? new SubtitleRetimer.Placement(r.StartSeconds, r.EndSeconds, true)
            : new SubtitleRetimer.Placement(lines[i].StartSeconds, lines[i].EndSeconds, false)).ToArray();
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

    private static async Task<double> ProbeAudioDurationAsync(string media, CancellationToken token)
    {
        var stdout = await RunMediaToolAsync("ffprobe",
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
            throw new InvalidOperationException($"{executable} could not read the audio: {error.Trim()}");
        }

        return await stdout;
    }
}
