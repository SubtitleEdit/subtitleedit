using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Media;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

public enum SwearWordStep
{
    ReadingAudio,
    SeparatingSpeech,
    MakingSpeech,
    SavingVideo,
}

/// <param name="Percent">0-100, or null when the step cannot tell.</param>
public sealed record SwearWordProgress(SwearWordStep Step, double? Percent);

/// <summary>Makes the new speech of an edit in the voice of the reference recording, and returns the file.</summary>
public delegate Task<string> MakeSpeech(SwearWordEdit edit, string referenceFileName, CancellationToken cancellationToken);

/// <summary>
/// Changes the sound of a video where the edits are and nowhere else. Only a few seconds around each
/// edit are split into speech and background, so music and effects go on under the word that is gone,
/// and the rest of the track is the original.
/// </summary>
public sealed class SwearWordAudioProcessor
{
    /// <summary>Sound on both sides of an edit, for the separation to get its bearings.</summary>
    private const double WindowPaddingSeconds = 1.5;

    /// <summary>Keeps one window's sound out of the next one's when they are separated in one go.</summary>
    private const double WindowGapSeconds = 0.5;

    /// <summary>How much audio to separate at a time; keeps the memory use down for a long list.</summary>
    private const double MaxBatchSeconds = 120;

    /// <summary>Faster speech than this sounds rushed; it then rather runs into what follows.</summary>
    private const double MaxTempo = 1.6;

    internal List<string> MutedReplacements { get; } = new();

    private readonly string _videoFileName;
    private readonly FfmpegTrackInfo _audioTrack;
    private readonly string _crispAsrExecutable;
    private readonly string? _separationModel;
    private readonly MakeSpeech _makeSpeech;
    private readonly double _timelineOffsetSeconds;

    /// <param name="separationModel">The speech separation model, or null to leave silence instead of the background.</param>
    public SwearWordAudioProcessor(
        string videoFileName, FfmpegTrackInfo audioTrack, string crispAsrExecutable, string? separationModel, MakeSpeech makeSpeech)
    {
        _videoFileName = videoFileName;
        _audioTrack = audioTrack;
        _crispAsrExecutable = crispAsrExecutable;
        _separationModel = separationModel;
        _makeSpeech = makeSpeech;
        _timelineOffsetSeconds = WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName) / 1000.0;
    }

    /// <summary>A folder for one run: the sound around an edit is a lot of data, and a later run must not add to it.</summary>
    private sealed class RunFolder(string parent) : IDisposable
    {
        public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(parent, Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, true);
            }
            catch
            {
                // Goes with the parent folder when the window closes.
            }
        }
    }

    private sealed record Window(SwearWordEdit Edit, long StartFrame, long EndFrame, string FileName);

    /// <summary>
    /// Writes <paramref name="edit"/> with a little sound around it to a WAV file, to listen to.
    /// </summary>
    /// <returns>Where the edit starts in that file, in seconds.</returns>
    public async Task<double> SavePreviewAsync(
        SwearWordEdit edit, string outputFileName, string workFolder, IProgress<SwearWordProgress>? progress, CancellationToken cancellationToken)
    {
        using var runFolder = new RunFolder(workFolder);
        workFolder = runFolder.Path;
        progress?.Report(new SwearWordProgress(SwearWordStep.ReadingAudio, null));
        edit = Shift(edit, -_timelineOffsetSeconds);
        var (from, to) = GetWindowRange(edit);
        edit = Shift(edit, -from);
        var fileName = Path.Combine(workFolder, "preview.raw");
        var windows = new List<Window>();
        var seek = string.Create(CultureInfo.InvariantCulture, $"-ss {from:0.000} -t {to - from:0.000} ");
        var format = await DecodeAsync(seek, f =>
        {
            windows.Add(new Window(edit, 0, AudioPatchBuilder.ToFrame(to - from, f), fileName));
            return (chunk, position) => WriteWindows(windows, f, chunk, position);
        }, cancellationToken);

        var patches = await BuildPatchesAsync(windows, format, workFolder, progress, cancellationToken);
        var sound = await PcmBuffer.ReadRawAsync(fileName, format.Channels, cancellationToken);
        new AudioPatcher(patches, format.Channels).Process(sound.Samples);
        await using var stream = File.Create(outputFileName);
        await stream.WriteAsync(format.Header, cancellationToken);
        await stream.WriteAsync(MemoryMarshal.AsBytes(sound.Samples.AsSpan()).ToArray(), cancellationToken);
        return edit.StartSeconds;
    }

    /// <summary>Writes a copy of the video with all <paramref name="edits"/> made.</summary>
    public async Task SaveVideoAsync(
        IReadOnlyList<SwearWordEdit> edits, IReadOnlyList<FfmpegTrackInfo> tracks, double durationSeconds, string outputFileName, string workFolder,
        IProgress<SwearWordProgress>? progress, CancellationToken cancellationToken)
    {
        using var runFolder = new RunFolder(workFolder);
        workFolder = runFolder.Path;
        var windows = new List<Window>();
        var percent = new PercentReporter(progress, durationSeconds);
        var format = await DecodeAsync(string.Empty, f =>
        {
            foreach (var edit in edits.Select(p => Shift(p, -_timelineOffsetSeconds)))
            {
                var (from, to) = GetWindowRange(edit);
                windows.Add(new Window(edit, AudioPatchBuilder.ToFrame(from, f), AudioPatchBuilder.ToFrame(to, f), Path.Combine(workFolder, $"window{windows.Count}.raw")));
            }

            return (chunk, position) =>
            {
                WriteWindows(windows, f, chunk, position);
                percent.Report(SwearWordStep.ReadingAudio, position / (double)f.SampleRate);
                return Task.CompletedTask;
            };
        }, cancellationToken);

        var patches = await BuildPatchesAsync(windows, format, workFolder, progress, cancellationToken);
        var arguments = SwearWordVideoExport.BuildArguments(_videoFileName, outputFileName, tracks, _audioTrack, format.Channels);
        Se.WriteToolsLog($"{GetFfmpegPath()} {arguments}");
        using var encoder = Start(GetFfmpegPath(), arguments, redirectInput: true);
        var errors = CollectErrors(encoder);
        var isDone = false;
        try
        {
            await encoder.StandardInput.BaseStream.WriteAsync(format.Header, cancellationToken);
            var patcher = new AudioPatcher(patches, format.Channels);
            percent = new PercentReporter(progress, durationSeconds);
            await DecodeAsync(string.Empty, f => async (chunk, position) =>
            {
                patcher.Process(MemoryMarshal.Cast<byte, float>(chunk.Span));
                await encoder.StandardInput.BaseStream.WriteAsync(chunk, cancellationToken);
                percent.Report(SwearWordStep.SavingVideo, position / (double)f.SampleRate);
            }, cancellationToken);
            encoder.StandardInput.Close();
            progress?.Report(new SwearWordProgress(SwearWordStep.SavingVideo, null));
            await encoder.WaitForExitAsync(cancellationToken);
            isDone = encoder.ExitCode == 0 && File.Exists(outputFileName) && new FileInfo(outputFileName).Length > 0;
        }
        catch (IOException) when (HasExitedSoon(encoder))
        {
            // ffmpeg gave up and closed the pipe - its own message below says why.
        }
        finally
        {
            Kill(encoder);
            if (!isDone)
            {
                // Only from here on: until ffmpeg starts, a file with this name is still the user's old one.
                DeleteHalfWritten(outputFileName);
            }
        }

        if (!isDone)
        {
            throw new InvalidOperationException(GetText(errors));
        }
    }

    private static void DeleteHalfWritten(string fileName)
    {
        try
        {
            File.Delete(fileName);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Could not delete " + fileName);
        }
    }

    internal static SwearWordEdit Shift(SwearWordEdit edit, double seconds) => edit with
    {
        WordEdits = edit.WordEdits.Select(word => Shift(word, seconds)).ToArray(),
        StartSeconds = Math.Max(0, edit.StartSeconds + seconds),
        EndSeconds = Math.Max(0, edit.EndSeconds + seconds),
        SlotEndSeconds = edit.SlotEndSeconds + seconds,
        ReferenceStartSeconds = edit.ReferenceStartSeconds + seconds,
        ReferenceEndSeconds = edit.ReferenceEndSeconds + seconds,
    };

    private static (double From, double To) GetWindowRange(SwearWordEdit edit)
    {
        var (from, to) = (edit.StartSeconds, edit.EndSeconds);
        if (edit.Action == SwearWordAction.Replace)
        {
            from = Math.Min(from, edit.ReferenceStartSeconds);
            to = Math.Max(Math.Max(to, edit.SlotEndSeconds), edit.ReferenceEndSeconds);
        }

        return (Math.Max(0, from - WindowPaddingSeconds), to + WindowPaddingSeconds);
    }

    /// <summary>
    /// Runs the track through ffmpeg as float samples. "first_pts=0" and "async" keep gaps in the
    /// track as silence, so a frame's number is its time (#15385).
    /// </summary>
    /// <param name="begin">Gets the format and returns what to do with each chunk and the frame it starts at.</param>
    private async Task<PcmFormat> DecodeAsync(string seek, Func<PcmFormat, Func<Memory<byte>, long, Task>> begin, CancellationToken cancellationToken)
    {
        var arguments = $"-nostdin -hide_banner -nostats -loglevel error {seek}-i \"{_videoFileName}\" -map 0:{_audioTrack.StreamIndex} " +
                        "-af aresample=async=1:first_pts=0 -c:a pcm_f32le -f wav -";
        using var process = Start(GetFfmpegPath(), arguments);
        var errors = CollectErrors(process);
        try
        {
            var stream = process.StandardOutput.BaseStream;
            PcmFormat format;
            try
            {
                format = await PcmFormat.ReadHeaderAsync(stream, cancellationToken);
            }
            catch (EndOfStreamException)
            {
                await process.WaitForExitAsync(cancellationToken);
                throw new InvalidOperationException(GetText(errors));
            }

            var onChunk = begin(format);
            var buffer = new byte[format.BytesPerFrame * 32768];
            long position = 0;
            while (true)
            {
                var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
                var frames = read / format.BytesPerFrame;
                if (frames == 0)
                {
                    break;
                }

                await onChunk(buffer.AsMemory(0, frames * format.BytesPerFrame), position);
                position += frames;
            }

            await process.WaitForExitAsync(cancellationToken);
            return position > 0 ? format : throw new InvalidOperationException(GetText(errors));
        }
        finally
        {
            Kill(process);
        }
    }

    private static Task WriteWindows(List<Window> windows, PcmFormat format, Memory<byte> chunk, long position)
    {
        var end = position + (chunk.Length / format.BytesPerFrame);
        foreach (var window in windows.Where(p => p.StartFrame < end && p.EndFrame > position))
        {
            var from = (int)(Math.Max(window.StartFrame, position) - position) * format.BytesPerFrame;
            var to = (int)(Math.Min(window.EndFrame, end) - position) * format.BytesPerFrame;
            using var stream = new FileStream(window.FileName, FileMode.Append);
            stream.Write(chunk.Span[from..to]);
        }

        return Task.CompletedTask;
    }

    private async Task<List<AudioPatch>> BuildPatchesAsync(
        List<Window> windows, PcmFormat format, string workFolder, IProgress<SwearWordProgress>? progress, CancellationToken cancellationToken)
    {
        // Do not report a successful standalone replacement when there is no audio at the selection.
        foreach (var window in windows.Where(w => w.Edit.IsWaveformReplacement))
        {
            var file = new FileInfo(window.FileName);
            if (!file.Exists || window.StartFrame + file.Length / format.BytesPerFrame <= AudioPatchBuilder.ToFrame(window.Edit.StartSeconds, format))
            {
                throw new InvalidOperationException(Se.Language.Waveform.NoAudioInSelection);
            }
        }

        // A word after the end of the sound has no window, and nothing to change either.
        var remaining = new Queue<Window>(windows.Where(p => File.Exists(p.FileName)));
        var total = remaining.Count;
        var completed = 0;
        var patches = new List<AudioPatch>();
        while (remaining.Count > 0)
        {
            var batch = new List<(Window Window, PcmBuffer Sound)>();
            double seconds = 0;
            while (remaining.Count > 0 && (batch.Count == 0 || seconds < MaxBatchSeconds))
            {
                var window = remaining.Dequeue();
                var sound = await PcmBuffer.ReadRawAsync(window.FileName, format.Channels, cancellationToken);
                batch.Add((window, sound));
                seconds += (double)sound.Frames / format.SampleRate * format.GetChannelGroups().Count;
            }

            List<(PcmBuffer Speech, PcmBuffer? Background)> parts;
            if (_separationModel == null)
            {
                parts = batch.Select(p => (p.Sound, (PcmBuffer?)null)).ToList();
            }
            else
            {
                progress?.Report(new SwearWordProgress(SwearWordStep.SeparatingSpeech, total > batch.Count ? 100.0 * completed / total : null));
                parts = await SeparateAsync(batch.Select(p => p.Sound).ToList(), format, workFolder, cancellationToken);
            }

            for (var i = 0; i < batch.Count; i++)
            {
                var window = batch[i].Window;
                var (speech, background) = parts[i];
                if (window.Edit.Action == SwearWordAction.Replace)
                {
                    progress?.Report(new SwearWordProgress(SwearWordStep.MakingSpeech, total > 1 ? 100.0 * completed / total : null));
                }

                await ResolveEditAsync(window.Edit,
                    edit => MakeClipAsync(window with { Edit = edit }, speech, format, workFolder, cancellationToken),
                    (edit, clip) => patches.Add(AudioPatchBuilder.Build(edit, format, window.StartFrame, background, speech, clip)),
                    MutedReplacements, cancellationToken);
                completed++;
            }
        }

        return patches;
    }

    internal static async Task ResolveEditAsync(SwearWordEdit edit, Func<SwearWordEdit, Task<float[]>> makeClip,
        Action<SwearWordEdit, float[]?> addPatch, List<string> muted, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        float[]? clip = null;
        if (edit.Action == SwearWordAction.Replace)
        {
            try
            {
                clip = await makeClip(edit);
                if (clip.Length == 0)
                {
                    throw new SwearWordVoiceCloner.RejectedClipException(Se.Language.Waveform.ReplacementFailed);
                }
            }
            catch (SwearWordVoiceCloner.RejectedClipException) when (!edit.IsWaveformReplacement)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Keep the original dialogue around the selected words. Never use a rejected take.
                if (edit.WordEdits.Count > 0)
                {
                    foreach (var word in edit.WordEdits)
                    {
                        await ResolveEditAsync(word, makeClip, addPatch, muted, cancellationToken);
                    }

                    return;
                }

                clip = null;
                muted.Add(edit.SpokenText);
                edit = edit with { Action = SwearWordAction.Mute };
            }
        }

        addPatch(edit, clip);
    }

    /// <summary>
    /// Splits each window into speech and background. All go through the separator as one file, with
    /// surround channels as stereo pairs after each other, so its model is only loaded once.
    /// </summary>
    private async Task<List<(PcmBuffer Speech, PcmBuffer? Background)>> SeparateAsync(
        List<PcmBuffer> sounds, PcmFormat format, string workFolder, CancellationToken cancellationToken)
    {
        var groups = format.GetChannelGroups();
        var gap = (int)(WindowGapSeconds * format.SampleRate);
        var input = new PcmBuffer(new float[sounds.Sum(p => p.Frames + gap) * groups.Count * 2], 2);
        ForEachPair(sounds, groups, gap, (sound, group, frame, stereoFrame) =>
        {
            input.Samples[stereoFrame * 2] = sound.Samples[(frame * format.Channels) + group[0]];
            input.Samples[(stereoFrame * 2) + 1] = sound.Samples[(frame * format.Channels) + group[^1]];
        });

        var rawFileName = Path.Combine(workFolder, "separate.raw");
        var waveFileName = Path.Combine(workFolder, "separate.wav");
        await input.WriteRawAsync(rawFileName, cancellationToken);
        await RunFfmpegAsync($"-f f32le -ar {format.SampleRate} -ac 2 -i \"{rawFileName}\" -ar 44100 \"{waveFileName}\"", cancellationToken);

        var stems = new[] { SpeechIsolationModel.SpeechStem, SpeechIsolationModel.BackgroundStem };
        var arguments = SpeechIsolationModel.BuildSeparateArguments(_separationModel!, waveFileName, workFolder, string.Join(',', stems));
        await RunAsync(_crispAsrExecutable, arguments, cancellationToken);

        var separated = new List<PcmBuffer>();
        foreach (var stem in stems)
        {
            var stemFileName = SpeechIsolationModel.GetStemFileName(waveFileName, workFolder, stem);
            await RunFfmpegAsync($"-i \"{stemFileName}\" -f f32le -ar {format.SampleRate} -ac 2 \"{rawFileName}\"", cancellationToken);
            separated.Add(await PcmBuffer.ReadRawAsync(rawFileName, 2, cancellationToken));
            File.Delete(stemFileName);
        }

        var speech = sounds.ToDictionary(p => p, p => new PcmBuffer(new float[p.Samples.Length], p.Channels));
        // The low frequency channel is not separated, so it stays as it is.
        var background = sounds.ToDictionary(p => p, p => new PcmBuffer((float[])p.Samples.Clone(), p.Channels));
        ForEachPair(sounds, groups, gap, (sound, group, frame, stereoFrame) =>
        {
            foreach (var (stem, target) in new[] { (separated[0], speech[sound]), (separated[1], background[sound]) })
            {
                var left = stereoFrame < stem.Frames ? stem.Samples[stereoFrame * 2] : 0;
                var right = stereoFrame < stem.Frames ? stem.Samples[(stereoFrame * 2) + 1] : 0;
                var at = frame * format.Channels;
                target.Samples[at + group[0]] = group.Length == 1 ? (left + right) / 2 : left;
                if (group.Length > 1)
                {
                    target.Samples[at + group[1]] = right;
                }
            }
        });
        return sounds.Select(p => (speech[p], (PcmBuffer?)background[p])).ToList();
    }

    private static void ForEachPair(List<PcmBuffer> sounds, List<int[]> groups, int gap, Action<PcmBuffer, int[], int, int> action)
    {
        var offset = 0;
        foreach (var sound in sounds)
        {
            foreach (var group in groups)
            {
                for (var frame = 0; frame < sound.Frames; frame++)
                {
                    action(sound, group, frame, offset + frame);
                }

                offset += sound.Frames + gap;
            }
        }
    }

    private async Task<float[]> MakeClipAsync(Window window, PcmBuffer speech, PcmFormat format, string workFolder, CancellationToken cancellationToken)
    {
        // The reference is mono: the channels with the voice in them.
        var from = (int)Math.Clamp(AudioPatchBuilder.ToFrame(window.Edit.ReferenceStartSeconds, format) - window.StartFrame, 0, speech.Frames);
        var to = (int)Math.Clamp(AudioPatchBuilder.ToFrame(window.Edit.ReferenceEndSeconds, format) - window.StartFrame, from, speech.Frames);
        var voiceChannels = format.GetVoiceChannels();
        var reference = new float[to - from];
        for (var i = 0; i < reference.Length; i++)
        {
            reference[i] = voiceChannels.Average(channel => speech.Samples[((from + i) * format.Channels) + channel]);
        }

        var rawFileName = Path.Combine(workFolder, "clip.raw");
        var referenceFileName = Path.Combine(workFolder, "reference-" + Guid.NewGuid().ToString("N") + ".wav");
        await new PcmBuffer(reference, 1).WriteRawAsync(rawFileName, cancellationToken);
        await RunFfmpegAsync($"-f f32le -ar {format.SampleRate} -ac 1 -i \"{rawFileName}\" -ar 24000 \"{referenceFileName}\"", cancellationToken);

        var clipFileName = await _makeSpeech(window.Edit, referenceFileName, cancellationToken);
        await RunFfmpegAsync($"-i \"{clipFileName}\" -f f32le -ar {format.SampleRate} -ac 1 \"{rawFileName}\"", cancellationToken);
        var clip = AudioPatchBuilder.Trim((await PcmBuffer.ReadRawAsync(rawFileName, 1, cancellationToken)).Samples, format.SampleRate);
        var slotSeconds = window.Edit.SlotEndSeconds - window.Edit.StartSeconds;
        var tempo = GetTempo((double)clip.Length / format.SampleRate, slotSeconds);
        if (window.Edit.IsWaveformReplacement && clip.Length > slotSeconds * format.SampleRate * MaxTempo)
        {
            throw new InvalidOperationException(Se.Language.Waveform.ReplacementTooLong);
        }

        if (tempo <= 1)
        {
            return clip;
        }

        await new PcmBuffer(clip, 1).WriteRawAsync(rawFileName, cancellationToken);
        var fasterFileName = Path.Combine(workFolder, "clip-faster.raw");
        await RunFfmpegAsync(string.Create(CultureInfo.InvariantCulture,
            $"-f f32le -ar {format.SampleRate} -ac 1 -i \"{rawFileName}\" -af atempo={tempo:0.000} -f f32le \"{fasterFileName}\""), cancellationToken);
        return (await PcmBuffer.ReadRawAsync(fasterFileName, 1, cancellationToken)).Samples;
    }

    /// <summary>How much faster new speech must be to fit where the old was; 1 when it fits already.</summary>
    internal static double GetTempo(double clipSeconds, double slotSeconds) =>
        slotSeconds <= 0 ? 1 : Math.Clamp(clipSeconds / slotSeconds, 1, MaxTempo);

    /// <summary>
    /// The whole track as 16 kHz mono for speech-to-text, on the player's timeline (#16966), so what
    /// is heard has the times the waveform and the player show.
    /// </summary>
    public static Task ExtractForSpeechToTextAsync(string videoFileName, int streamIndex, string outputFileName, CancellationToken cancellationToken) =>
        RunFfmpegAsync($"-i \"{videoFileName}\" -vn -map 0:{streamIndex} " +
                       $"-af \"aresample=async=1:first_pts=0{WaveFileExtractor.GetTimelinePadFilter(videoFileName)}\" -ar 16000 -ac 1 -c:a pcm_s16le \"{outputFileName}\"", cancellationToken);

    // Give the recognizer several separated copies of a single word. The saved audio still uses the original clip.
    internal static Task PrepareWordCheckAsync(string clipFileName, string outputFileName, CancellationToken cancellationToken) =>
        RunFfmpegAsync($"-i \"{clipFileName}\" -af \"aresample=16000,adelay=300:all=1,apad=pad_dur=0.5,aloop=loop=2:size=160000\" " +
                       $"-ac 1 -c:a pcm_s16le \"{outputFileName}\"", cancellationToken);

    /// <summary>Only the speech of <paramref name="audioFileName"/>, as 16 kHz mono.</summary>
    /// <param name="onPercent">Called with 0-100 where the separator tells how far it is.</param>
    public static async Task<string> IsolateSpeechAsync(
        string crispAsrExecutable, string model, string audioFileName, string workFolder, Action<int> onPercent, CancellationToken cancellationToken)
    {
        var progress = new SpeechIsolationProgress(SpeechIsolationProgress.GetChunkCountFromWaveFile(audioFileName));
        await RunAsync(crispAsrExecutable, SpeechIsolationModel.BuildSeparateArguments(model, audioFileName, workFolder), cancellationToken, line =>
        {
            if (progress.TryUpdate(line) && progress.Percent is { } percent)
            {
                onPercent(percent);
            }
        });

        var stemFileName = SpeechIsolationModel.GetSpeechStemFileName(audioFileName, workFolder);
        var speechFileName = Path.Combine(workFolder, "speech.wav");
        await RunFfmpegAsync(SpeechIsolationModel.BuildDownmixArguments(stemFileName, speechFileName), cancellationToken);
        File.Delete(stemFileName);
        return speechFileName;
    }

    private static Task RunFfmpegAsync(string arguments, CancellationToken cancellationToken) =>
        RunAsync(GetFfmpegPath(), "-nostdin -hide_banner -nostats -loglevel error -y " + arguments, cancellationToken);

    /// <summary>Runs a process to its end and throws with its output when it fails.</summary>
    private static async Task RunAsync(string fileName, string arguments, CancellationToken cancellationToken, Action<string>? onLine = null)
    {
        Se.WriteToolsLog($"{fileName} {arguments}");
        using var process = Start(fileName, arguments, textOutput: true);
        var output = CollectErrors(process, onLine);
        process.OutputDataReceived += (_, e) => Append(output, e.Data, onLine);
        process.BeginOutputReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        finally
        {
            Kill(process);
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{Path.GetFileName(fileName)}: {GetText(output)}");
        }
    }

    private static Process Start(string fileName, string arguments, bool redirectInput = false, bool textOutput = false)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardInput = redirectInput,
                RedirectStandardOutput = true,
                StandardOutputEncoding = textOutput ? Encoding.UTF8 : null,
                StandardErrorEncoding = Encoding.UTF8,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(fileName) ?? string.Empty,
            },
        };
        process.Start();
        return process;
    }

    /// <summary>Reads the error output as it comes, or a talkative process waits forever on a full pipe.</summary>
    private static StringBuilder CollectErrors(Process process, Action<string>? onLine = null)
    {
        var errors = new StringBuilder();
        process.ErrorDataReceived += (_, e) => Append(errors, e.Data, onLine);
        process.BeginErrorReadLine();
        return errors;
    }

    private static void Append(StringBuilder output, string? line, Action<string>? onLine)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        lock (output)
        {
            output.AppendLine(line);
        }

        onLine?.Invoke(line);
    }

    /// <summary>The end of the output, where the reason for a failure is.</summary>
    private static string GetText(StringBuilder output)
    {
        lock (output)
        {
            var text = output.ToString().Trim();
            return text.Length <= 800 ? text : text[^800..];
        }
    }

    private static bool HasExitedSoon(Process process) => process.WaitForExit(5000);

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit(5000); // until then its output file cannot be deleted on Windows
            }
        }
        catch
        {
            // It ended on its own in the meantime.
        }
    }

    private static string GetFfmpegPath() => FfmpegHelper.GetFfmpegLocation();

    /// <summary>Reports whole percents only, as the chunks come many times a second.</summary>
    private sealed class PercentReporter(IProgress<SwearWordProgress>? progress, double durationSeconds)
    {
        private int _last = -1;

        public void Report(SwearWordStep step, double seconds)
        {
            var percent = durationSeconds <= 0 ? 0 : (int)Math.Clamp(seconds * 100 / durationSeconds, 0, 100);
            if (percent != _last)
            {
                _last = percent;
                progress?.Report(new SwearWordProgress(step, percent));
            }
        }
    }
}
