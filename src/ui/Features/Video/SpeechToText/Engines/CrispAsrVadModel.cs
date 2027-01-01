using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

/// <summary>
/// One of the voice activity detectors CrispASR can cut the audio with before the speech model
/// sees it (the "VAD" combo box).
/// </summary>
public sealed class CrispAsrVadOption
{
    public string Choice { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>The model file in the Crisp ASR models folder, or null when there is none to download.</summary>
    public string? FileName { get; init; }
    public string? Url { get; init; }
    public string? Size { get; init; }

    public bool NeedsDownload => FileName != null;

    public WhisperModel ToWhisperModel() => new()
    {
        Name = FileName ?? string.Empty,
        Size = Size ?? string.Empty,
        Urls = Url == null ? Array.Empty<string>() : new[] { Url },
    };

    public override string ToString() => DisplayName;
}

/// <summary>
/// The voice activity detectors CrispASR ships, for any of its speech-to-text backends (#15563).
/// </summary>
/// <remarks>
/// CrispASR runs the VAD before the backend: it cuts the audio into speech regions and transcribes
/// each one on its own, so the choice of VAD does not depend on the model. It tells the detectors
/// apart by file name - a "--vad-model" path with "firered" and "vad" in it is FireRedVAD - and
/// "webrtc" needs no file at all. MarbleNet is left out: on a test clip it dropped nearly all speech.
/// Whisper-VAD (#15958) is a Whisper-base encoder with a frame classifier, picked by "whisper",
/// "vad" and ".gguf" in the path; CrispASR lowers its threshold to 0.30 unless "-vt" is given.
/// Index-Echo is the exception: it loads the VAD model itself, as Silero, to place its own windows.
/// TEN VAD is not in CrispASR (upstream PLAN.md #106, held back by its licence).
/// </remarks>
public static class CrispAsrVadModel
{
    /// <summary>Use the default segmentation for the selected backend.</summary>
    public const string Automatic = "auto";
    public const string Off = "off";
    public const string Silero = "silero";
    public const string FireRed = "firered";
    public const string WhisperVad = "whisper-vad";
    public const string WebRtc = "webrtc";

    public static IReadOnlyList<CrispAsrVadOption> Options { get; } = new List<CrispAsrVadOption>
    {
        new() { Choice = Automatic, DisplayName = Se.Language.General.Auto },
        new() { Choice = Off, DisplayName = Se.Language.Video.AudioToText.VadOff },
        new() { Choice = Silero, DisplayName = "Silero" },
        new()
        {
            Choice = FireRed,
            DisplayName = "FireRedVAD",
            FileName = "firered-vad.gguf",
            Url = "https://huggingface.co/cstr/firered-vad-GGUF/resolve/main/firered-vad.gguf",
            Size = "2.4 MB",
        },
        new()
        {
            Choice = WhisperVad,
            DisplayName = "Whisper-VAD",
            FileName = "whisper-vad-asmr-q4_k.gguf",
            Url = "https://huggingface.co/cstr/whisper-vad-encdec-asmr-GGUF/resolve/main/whisper-vad-asmr-q4_k.gguf",
            Size = "25 MB",
        },
        new() { Choice = WebRtc, DisplayName = "WebRTC" },
    };

    public static CrispAsrVadOption Get(string? choice)
    {
        return Options.FirstOrDefault(p => p.Choice == choice) ?? Options[0];
    }

    /// <summary>
    /// Resolve the shared detector preference for transcription and word timing.
    /// Index-Echo hides the dropdown and can only read a Silero model.
    /// </summary>
    /// <remarks>
    /// Qwen3 gets FireRedVAD because its timing comes from the forced aligner on each VAD piece:
    /// on a 13 min Japanese anime episode (#16800) Silero dropped 444 of 1403 reference words
    /// where FireRedVAD dropped 158, at about the same timing error. The model is only 2.4 MB, and
    /// a run without it on disk falls back to Silero.
    /// </remarks>
    public static CrispAsrVadOption GetEffective(string? choice, ISpeechToTextEngine engine)
    {
        if (engine is CrispAsrIndexEcho)
        {
            return Get(Silero);
        }

        var option = Get(choice);
        if (option.Choice != Automatic)
        {
            return option;
        }

        return engine switch
        {
            CrispAsrCohere => option,
            CrispAsrQwen3 => Get(FireRed),
            _ => Get(Silero),
        };
    }

    /// <summary>
    /// What goes after "--vad-model": a local model file, or "webrtc". Null when the model is not
    /// on disk - CrispASR would otherwise download its own copy into ~/.cache mid-run.
    /// </summary>
    public static string? GetModelPath(CrispAsrVadOption option, ISpeechToTextEngine engine)
    {
        if (option.Choice is Automatic or Off)
        {
            return null;
        }

        if (option.Choice == WebRtc)
        {
            return WebRtc;
        }

        if (option.FileName != null)
        {
            var path = engine.GetModelForCmdLine(option.FileName);
            return File.Exists(path) ? path : null;
        }

        return FindSilero(engine.GetAndCreateWhisperFolder());
    }

    /// <summary>The newest Silero VAD model in the Crisp ASR folder, or null.</summary>
    public static string? FindSilero(string crispAsrFolder)
    {
        if (!Directory.Exists(crispAsrFolder))
        {
            return null;
        }

        var newest = Directory.GetFiles(crispAsrFolder, "ggml-silero-v*.bin", SearchOption.TopDirectoryOnly)
            .OrderByDescending(p => p, StringComparer.Ordinal)
            .FirstOrDefault();
        if (newest != null)
        {
            return newest;
        }

        var fallback = Path.Combine(crispAsrFolder, "ggml-silero-vad.bin");
        return File.Exists(fallback) ? fallback : null;
    }

    private static readonly Regex VadModelArgumentRegex = new(
        @"(?:^|\s)(?:--vad-model|-vm)\s+(?:""(?<path>[^""]+)""|(?<path>\S+))",
        RegexOptions.Compiled);

    /// <summary>
    /// The downloadable VAD whose model file the advanced parameters name at its download
    /// location while it is not there yet - the advanced "VAD" button writes that path before
    /// the model is downloaded. Null when the parameters name no such missing file.
    /// </summary>
    public static CrispAsrVadOption? FindMissingModelInArguments(string? crispArgs, ISpeechToTextEngine engine)
    {
        var match = VadModelArgumentRegex.Match(crispArgs ?? string.Empty);
        if (!match.Success)
        {
            return null;
        }

        var path = match.Groups["path"].Value;
        foreach (var option in Options)
        {
            if (option.FileName == null ||
                !string.Equals(Path.GetFileName(path), option.FileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var expectedPath = engine.GetModelForCmdLine(option.FileName);
            return string.Equals(Path.GetFullPath(path), Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase) &&
                   !File.Exists(expectedPath)
                ? option
                : null;
        }

        return null;
    }

    /// <summary>Only a detector can be retried without VAD or used to export speech boundaries.</summary>
    internal static (string Arguments, bool UsesVad) BuildRunArguments(CrispAsrVadOption? option, ISpeechToTextEngine engine)
    {
        if (option == null || option.Choice == Automatic)
        {
            return (string.Empty, false);
        }

        if (option.Choice == Off)
        {
            // Explicit chunking also disables CrispASR's own automatic VAD on long audio.
            return (" --chunk-seconds 30", false);
        }

        var path = GetModelPath(option, engine) ?? GetModelPath(Get(Silero), engine);
        return path == null ? (string.Empty, false) : (" " + BuildArguments(path), true);
    }

    public static string BuildArguments(string modelPath)
    {
        return modelPath == WebRtc
            ? $"--vad --vad-model {WebRtc}"
            : $"--vad --vad-model \"{modelPath}\"";
    }
}
