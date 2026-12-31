using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

internal sealed class ImproveTimeCodesService(
    CrispAsrParakeet engine, string videoFileName, int audioTrackNumber, string? languageCode,
    double maxShiftSeconds, bool adjustStart, bool adjustEnd,
    IsolatedSpeechCache? cache = null, Action<string, double, bool>? report = null,
    Func<string, CancellationToken, Task>? generatePeaks = null, Action<bool>? onIsolation = null)
{
    internal sealed record Result(SubtitleRetimer.LineResult[] Lines, RoughSync.Result? Sync,
        bool IsolationFailed, bool SpeechToTextFailed);

    internal static readonly (WhisperModel Model, string DisplayName)[] IsolationModels =
    {
        (SpeechIsolationModel.ToWhisperModel(), SpeechIsolationModel.DisplayName),
        (HtDemucsModel.ToWhisperModel(), HtDemucsModel.DisplayName),
        (InworldVoiceIsolatorModel.ToWhisperModel(), InworldVoiceIsolatorModel.DisplayName),
    };

    internal static List<(WhisperModel Model, string DisplayName)> MissingModels(
        CrispAsrParakeet engine, ForcedAlignerOption aligner,
        WhisperModel? speechToTextModel,
        (WhisperModel Model, string DisplayName)? isolation)
    {
        var missing = new List<(WhisperModel Model, string DisplayName)>();
        var alignerModel = aligner.ToWhisperModel();
        if (!File.Exists(engine.GetModelForCmdLine(alignerModel.Name)))
        {
            missing.Add((alignerModel, aligner.BaseDisplay));
        }

        if (isolation is { } separator && !File.Exists(engine.GetModelForCmdLine(separator.Model.Name)))
        {
            missing.Add(separator);
        }

        if (speechToTextModel != null && !File.Exists(engine.GetModelForCmdLine(speechToTextModel.Name)))
        {
            missing.Add((speechToTextModel, speechToTextModel.Name));
        }

        return missing;
    }

    private static double MinGapSeconds => Se.Settings.General.MinimumBetweenLines.GetMilliseconds() / 1000.0;

    internal static void Settle(IReadOnlyList<SubtitleRetimer.Line> original, SubtitleRetimer.Placement[] placements,
        IReadOnlyList<double>? shotChanges, Func<double> frameOffset, IReadOnlySet<int>? activeRows = null)
    {
        if (shotChanges is { Count: > 0 })
        {
            SubtitleRetimer.SnapToShotChanges(original, placements, shotChanges, MinGapSeconds);
        }

        SubtitleRetimer.Settle(original, placements, MinGapSeconds);
        if (Se.Settings.General.UseFrameMode)
        {
            SubtitleRetimer.SnapToFrames(original, placements, Se.Settings.General.CurrentFrameRate, MinGapSeconds, frameOffset(), activeRows);
        }
    }

    internal async Task<Result> AlignAsync(List<SubtitleRetimer.Line> lines, ForcedAlignerOption aligner,
        WhisperModel? speechToTextModel, (WhisperModel Model, string DisplayName)? isolation, CancellationToken cancellationToken,
        bool keepCompletedBatches = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var l = Se.Language.Tools.ImproveTimeCodes;
        var modelPath = engine.GetModelForCmdLine(aligner.FileName);
        var speechToTextModelPath = speechToTextModel == null ? null : engine.GetModelForCmdLine(speechToTextModel.Name);
        var isolationFailed = false;
        var speechToTextFailed = false;
        var workFolder = Path.Combine(Path.GetTempPath(), "se-improve-time-codes-" + Guid.NewGuid());

        try
        {
            Directory.CreateDirectory(workFolder);
            var input = isolation is { } selectedModel
                ? IsolatedSpeechCache.Input.Read(videoFileName, audioTrackNumber,
                    engine.GetModelForCmdLine(selectedModel.Model.Name))
                : null;
            var cachedSpeech = isolation == null ? null : cache?.Find(input);
            var audioFileName = cachedSpeech ?? Path.Combine(workFolder, "audio.wav");
            if (cachedSpeech == null && !await ExtractAudioAsync(audioFileName, cancellationToken))
            {
                throw new InvalidOperationException(l.ExtractAudioFailed);
            }

            if (isolation is { } separator)
            {
                if (cachedSpeech == null)
                {
                    // Indeterminate until the separator reports progress.
                    report?.Invoke(l.IsolatingSpeech, 0, true);
                    var speechFileName = await IsolateSpeechAsync(separator.Model.Name, audioFileName, workFolder, cancellationToken);
                    report?.Invoke(l.IsolatingSpeech, 100, false);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (speechFileName != null)
                    {
                        audioFileName = cache?.Keep(input, speechFileName) ?? speechFileName;
                    }
                    else
                    {
                        isolationFailed = true;
                    }
                }

                onIsolation?.Invoke(!isolationFailed);
            }

            // Transcribed from what the aligner hears too: with music and effects gone, fewer
            // words are misheard.
            List<SpeechToTextCheck.HeardWord>? heardWords = null;
            IReadOnlyList<double>? speechRestarts = null;
            if (speechToTextModelPath != null)
            {
                (heardWords, speechRestarts) = await TranscribeAsync(audioFileName, speechToTextModelPath, cancellationToken);
                speechToTextFailed = heardWords == null;
            }

            // We wrote this file ourselves: 16 kHz, mono, 16-bit, behind a 44 byte header.
            var totalSeconds = Math.Max(0, new FileInfo(audioFileName).Length - 44) / (16000.0 * 2);

            var general = Se.Settings.General;
            var options = new SubtitleRetimer.Options
            {
                MaxShiftSeconds = maxShiftSeconds,
                AdjustStart = adjustStart,
                AdjustEnd = adjustEnd,
                MinDurationSeconds = general.SubtitleMinimumDisplayMilliseconds / 1000.0,
                MaxDurationSeconds = general.SubtitleMaximumDisplayMilliseconds / 1000.0,
                ReadingCharsPerSecond = general.SubtitleOptimalCharactersPerSeconds,
                MaxCharsPerSecond = general.SubtitleMaximumCharactersPerSeconds,
                MinGapSeconds = MinGapSeconds,
                KeepCompletedBatches = keepCompletedBatches,
                ParallelBatches = Math.Clamp(Environment.ProcessorCount / 3, 1, 3),
            };

            // Further out than the aligner may reach: the heard words bring it close enough first.
            // Within the max shift the aligner does better on its own, so nothing is changed then.
            var syncedLines = lines;
            RoughSync.Result? sync = null;
            if (heardWords != null)
            {
                sync = RoughSync.Measure(lines, heardWords);
                if (sync != null && sync.MaxAbsOffset > options.MaxShiftSeconds)
                {
                    syncedLines = RoughSync.Apply(lines, sync);
                }
                else
                {
                    sync = null;
                }
            }

            var progress = new Progress<SubtitleRetimer.Progress>(p =>
            {
                report?.Invoke(string.Format(l.AligningBatchXOfY, p.BatchIndex, p.BatchCount), p.Percent, false);
            });

            using var audio = new FfmpegWindowAudioSource(GetFfmpegPath(), audioFileName, totalSeconds, workFolder);
            var runner = new CrispAsrAlignOnlyRunner(engine.GetExecutable(), modelPath, Se.WriteToolsLog);

            // Keeps the model loaded between the clips. Not for "auto", where the server and the
            // command line may detect the language differently.
            using var clipServer = heardWords != null && speechToTextModelPath != null &&
                                   !string.IsNullOrEmpty(languageCode) && languageCode != "auto"
                ? new CrispAsrClipServer(engine.GetExecutable(), engine.BackendName, speechToTextModelPath, languageCode)
                : null;
            var startRefiner = heardWords != null && speechToTextModelPath != null
                ? new SpeechStartRefiner.Context(
                    audioFileName,
                    workFolder,
                    CreateClipTranscriber(speechToTextModelPath, clipServer),
                    Math.Clamp(Environment.ProcessorCount / 3, 1, 4),
                    new Progress<(int Done, int Total)>(p =>
                    {
                        report?.Invoke(string.Format(l.FineTuningStartsXOfY, Math.Min(p.Done + 1, p.Total), p.Total),
                            p.Total == 0 ? 100 : p.Done * 100.0 / p.Total, false);
                    }))
                {
                    OnClipsCompleted = () => clipServer?.Stop(),
                }
                : null;
            var results = (await Task.Run(
                () => new SubtitleRetimer(runner, audio, options).RetimeAsync(syncedLines, progress, cancellationToken, heardWords, startRefiner, speechRestarts),
                cancellationToken)).ToArray();
            if (sync != null)
            {
                RoughSync.Merge(lines, syncedLines, results);
            }

            if (!keepCompletedBatches)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            return new Result(results, sync, isolationFailed, speechToTextFailed);
        }
        finally
        {
            TryDeleteFolder(workFolder);
        }
    }

    /// <summary>
    /// Every word speech-to-text hears in the audio, or null when it failed - the alignment then
    /// goes ahead unchecked rather than not at all.
    /// </summary>
    private async Task<(List<SpeechToTextCheck.HeardWord>? Words, IReadOnlyList<double>? Restarts)> TranscribeAsync(
        string audioFileName, string modelPath, CancellationToken cancellationToken)
    {
        var l = Se.Language.Tools.ImproveTimeCodes;
        report?.Invoke(l.TranscribingToCheck, 0, false);
        var progress = new Progress<double>(percent =>
        {
            report?.Invoke($"{l.TranscribingToCheck} {percent:0}%", percent, false);
        });

        var language = string.IsNullOrEmpty(languageCode) ? "auto" : languageCode;
        var transcriber = new CrispAsrWordTranscriber(
            engine.GetExecutable(), engine.BackendName, modelPath, CrispAsrWordTranscriber.FindVadModel(engine, Se.Settings.Tools.AudioToText.CrispAsrVad));
        try
        {
            var words = await Task.Run(() => transcriber.TranscribeAsync(audioFileName, language, progress, cancellationToken), cancellationToken);
            var restarts = adjustStart && words.Count > 0
                ? await Task.Run(() => transcriber.FindSpeechRestartsAsync(audioFileName, language, cancellationToken), cancellationToken)
                : null;
            return (words, restarts);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            Se.WriteToolsLog(exception is ForcedAlignerException e ? $"{e.Message}{Environment.NewLine}{e.Detail}" : exception.ToString(), true);
            return (null, null);
        }
    }

    /// <summary>
    /// Transcribes the short clip files of <see cref="SpeechStartRefiner"/> with the same model
    /// as the full pass; a failed run counts as the word not heard. No VAD: a clip is a few
    /// seconds, and with the silence round it cut away crispasr put the words 0.4 s late.
    /// </summary>
    private SpeechStartRefiner.ClipTranscriber CreateClipTranscriber(string modelPath, CrispAsrClipServer? server)
    {
        var language = string.IsNullOrEmpty(languageCode) ? "auto" : languageCode;
        var transcriber = new CrispAsrWordTranscriber(engine.GetExecutable(), engine.BackendName, modelPath, null);
        return async (waveFileName, cancellationToken) =>
        {
            try
            {
                if (server != null &&
                    await server.TryTranscribeAsync(waveFileName, cancellationToken).ConfigureAwait(false) is { } words)
                {
                    return words;
                }

                return await transcriber.TranscribeAsync(waveFileName, language, null, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Se.WriteToolsLog(exception is ForcedAlignerException e ? $"{e.Message}{Environment.NewLine}{e.Detail}" : exception.ToString(), true);
                return null;
            }
        };
    }

    private async Task<bool> ExtractAudioAsync(string audioFileName, CancellationToken cancellationToken)
    {
        // 16 kHz mono PCM - what every CTC aligner expects. "aresample=async=1:first_pts=0" keeps
        // gaps in the audio timestamps as silence, or the aligned times after a gap come out early (#15385).
        // The pad puts the audio on the player's timeline, where the subtitle times are (#16966).
        var map = SpeechToTextViewModel.BuildAudioMapParameter(videoFileName, audioTrackNumber, videoFileName);
        var pad = WaveFileExtractor.GetTimelinePadFilter(videoFileName);
        var arguments =
            $"-hide_banner -nostats -loglevel error -y -i \"{videoFileName}\" -vn {map} -af \"aresample=async=1:first_pts=0{pad}\" -ar 16000 -ac 1 -acodec pcm_s16le \"{audioFileName}\"";

        var (exitCode, _) = await RunProcessAsync(GetFfmpegPath(), arguments, cancellationToken);
        return exitCode == 0 && File.Exists(audioFileName);
    }

    /// <summary>
    /// Splits the speech from music and sound effects with CrispASR's source separation, and
    /// hands back the speech as 16 kHz mono - or null when that did not work out, in which case
    /// the caller aligns against the audio it already has.
    /// </summary>
    private async Task<string?> IsolateSpeechAsync(
        string modelFileName, string audioFileName, string workFolder, CancellationToken cancellationToken)
    {
        var executable = engine.GetExecutable();
        var isInworld = modelFileName == InworldVoiceIsolatorModel.FileName;
        var stem = isInworld ? InworldVoiceIsolatorModel.SpeechStem : SpeechIsolationModel.SpeechStem;
        var arguments = SpeechIsolationModel.BuildSeparateArguments(
            engine.GetModelForCmdLine(modelFileName), audioFileName, workFolder, stem);
        if (isInworld)
        {
            // CrispASR 0.8.55 qualifies this backend on CPU.
            arguments += " --no-gpu";
        }

        Se.WriteToolsLog($"{executable} {arguments}");

        // The separator's per-chunk lines are its only progress (#15176); the audio's length
        // says how many chunks there will be.
        var chunkCount = modelFileName switch
        {
            InworldVoiceIsolatorModel.FileName => 0, // No per-chunk progress in the default output.
            HtDemucsModel.FileName => SpeechIsolationProgress.GetChunkCountFromWaveFile(
                audioFileName, HtDemucsModel.ChunkSamples, HtDemucsModel.StrideSamples),
            _ => SpeechIsolationProgress.GetChunkCountFromWaveFile(audioFileName),
        };
        IProgress<double> separationProgress = new Progress<double>(percent =>
            report?.Invoke($"{Se.Language.Tools.ImproveTimeCodes.IsolatingSpeech} {percent}%", percent, false));
        var progress = new SpeechIsolationProgress(chunkCount);
        var (exitCode, output) = await RunProcessAsync(executable, arguments, cancellationToken, Path.GetDirectoryName(executable), line =>
        {
            if (progress.TryUpdate(line) && progress.Percent is { } percent)
            {
                separationProgress.Report(percent);
            }
        });
        var stemFileName = SpeechIsolationModel.GetStemFileName(audioFileName, workFolder, stem);
        if (exitCode != 0 || !File.Exists(stemFileName))
        {
            Se.WriteToolsLog($"Speech isolation failed with exit code {exitCode}:{Environment.NewLine}{output}");
            return null;
        }

        if (generatePeaks != null)
        {
            await generatePeaks(stemFileName, cancellationToken);
        }

        var speechFileName = Path.Combine(workFolder, "speech.wav");
        // ffmpeg writes a .wav as 16-bit PCM unless told otherwise, which is what the aligner wants.
        var downmix = "-hide_banner -nostats -loglevel error " + SpeechIsolationModel.BuildDownmixArguments(stemFileName, speechFileName);
        (exitCode, output) = await RunProcessAsync(GetFfmpegPath(), downmix, cancellationToken);

        // The native-resolution stem can be large, so delete it as soon as the downmix finishes.
        try
        {
            File.Delete(stemFileName);
        }
        catch
        {
            // The work folder is removed afterwards anyway.
        }

        if (exitCode != 0 || !File.Exists(speechFileName))
        {
            Se.WriteToolsLog($"Speech isolation: ffmpeg could not convert the speech stem (exit code {exitCode}):{Environment.NewLine}{output}");
            return null;
        }

        return speechFileName;
    }

    /// <summary>Runs a process to the end and returns its exit code and output; -1 when it would not start.</summary>
    private static async Task<(int ExitCode, string Output)> RunProcessAsync(
        string fileName, string arguments, CancellationToken cancellationToken, string? workingDirectory = null, Action<string>? onOutputLine = null)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                StandardErrorEncoding = Encoding.UTF8,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                RedirectStandardOutput = true,
                WorkingDirectory = workingDirectory ?? string.Empty,
            },
        };

        var output = new System.Text.StringBuilder();
        DataReceivedEventHandler collect = (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                lock (output)
                {
                    output.AppendLine(e.Data);
                }

                onOutputLine?.Invoke(e.Data);
            }
        };
        process.OutputDataReceived += collect;
        process.ErrorDataReceived += collect;

        try
        {
            process.Start();
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Could not start " + fileName);
            return (-1, exception.Message);
        }

        // Drain both pipes, or a chatty process blocks on a full buffer and never exits.
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();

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
                // It exited on its own in the meantime.
            }

            throw;
        }

        lock (output)
        {
            return (process.ExitCode, output.ToString());
        }
    }

    private static string GetFfmpegPath()
    {
        var path = Se.Settings.General.FfmpegPath;
        return File.Exists(path) ? path : "ffmpeg";
    }

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch
        {
            // Temp cleanup is best effort.
        }
    }
}
