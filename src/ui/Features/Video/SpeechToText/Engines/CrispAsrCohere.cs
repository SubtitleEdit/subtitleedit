using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

/// <summary>
/// Cohere Transcribe 2 (Apache-2.0) and its 0.45B Nano sibling through CrispASR's
/// <c>cohere_v2</c> backend, new in v0.8.57. Cohere Transcribe 1 (03-2026) and its Arabic and
/// Japanese fine-tunes ran on the older <c>cohere</c> backend and were dropped: crispasr aborts
/// when a GGUF is given the wrong backend, and Transcribe 2 beat all three.
///
/// FLEURS, 30 sentences per language, crispasr 0.8.57 on Metal, Silero VAD, WER %:
/// Transcribe 2 q8_0 en 2.6, de 2.8, fr 4.2, nl 4.2, pl 3.7, ar 5.1, ja 2.0 (CER) against
/// Transcribe 1 q4_k's 3.2 / 5.7 / 7.1 / 6.1 / 8.5 / 19.3, the Arabic fine-tune's 5.8 on ar and
/// the Japanese fine-tune's 2.6 CER on ja. q4_k scored the same as q8_0 within noise at half the
/// size; Nano q8_0 scored 4.1 / 3.4 / 4.0 / 5.7 / 6.5 / 6.0 / 3.2 at about twice the speed.
/// Transcribe 2 also works without VAD (unlike Transcribe 1, #13911), but the scores were mixed
/// either way, so <see cref="SpeechToTextViewModel.ShouldForceCrispAsrVad"/> still forces it.
/// </summary>
public class CrispAsrCohere : CrispAsrEngineBase
{
    public static string StaticName => "Crisp ASR Cohere";
    public override string Name => StaticName;
    public override string Choice => WhisperChoice.CrispAsrCohere;
    public override string Url => "https://github.com/CrispStrobe/CrispASR";
    public override string BackendName => "cohere_v2";

    /// <summary>The first CrispASR with the cohere_v2 backend; older builds reject the backend name.</summary>
    public static readonly Version MinimumCrispAsrVersion = new(0, 8, 57);

    public override Version? GetMinimumCrispAsrVersion(WhisperModel model) => MinimumCrispAsrVersion;

    public override string DefaultLanguage => "en";
    public override bool IncludeLanguage => true;
    public override bool HasNativeTimestamps => true;

    public override List<WhisperLanguage> Languages =>
       new()
       {
            new WhisperLanguage("auto", "Auto detect"),
            new WhisperLanguage("en", "english"),
            new WhisperLanguage("fr", "french"),
            new WhisperLanguage("de", "german"),
            new WhisperLanguage("it", "italian"),
            new WhisperLanguage("es", "spanish"),
            new WhisperLanguage("pt", "portuguese"),
            new WhisperLanguage("el", "greek"),
            new WhisperLanguage("nl", "dutch"),
            new WhisperLanguage("pl", "polish"),

            new WhisperLanguage("zh", "chinese"),
            new WhisperLanguage("ja", "japanese"),
            new WhisperLanguage("ko", "korean"),
            new WhisperLanguage("vi", "vietnamese"),

            new WhisperLanguage("ar", "arabic"),
       };

    public override List<WhisperModel> Models =>
       new()
       {
            new WhisperModel
            {
                Name = "cohere-transcribe-2-q8_0.gguf",
                Size = "2.31 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/cohere-transcribe-2.0-GGUF/resolve/main/cohere-transcribe-2-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "cohere-transcribe-2-q4_k.gguf",
                Size = "1.25 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/cohere-transcribe-2.0-GGUF/resolve/main/cohere-transcribe-2-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "cohere-transcribe-2-f16.gguf",
                Size = "4.30 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/cohere-transcribe-2.0-GGUF/resolve/main/cohere-transcribe-2-f16.gguf",
                ],
            },

            // Nano (0.45B): about twice as fast, a little less accurate.
            new WhisperModel
            {
                Name = "cohere-transcribe-2-nano-q8_0.gguf",
                Size = "504 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/cohere-transcribe-2.0-nano-GGUF/resolve/main/cohere-transcribe-2-nano-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "cohere-transcribe-2-nano-q4_k.gguf",
                Size = "284 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/cohere-transcribe-2.0-nano-GGUF/resolve/main/cohere-transcribe-2-nano-q4_k.gguf",
                ],
            },
       };

    public override string Extension => string.Empty;
    public override string UnpackSkipFolder => string.Empty;

    public override bool IsEngineInstalled()
    {
        var executableFile = GetExecutable();
        return File.Exists(executableFile);
    }

    public override string ToString()
    {
        return CrispAsrEngine.GetBackendDisplayName(this);
    }

    public override string GetAndCreateWhisperFolder()
    {
        var folder = Se.CrispAsrFolder;
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }

        return folder;
    }

    public override string GetAndCreateWhisperModelFolder(WhisperModel? whisperModel)
    {
        var folder = GetAndCreateWhisperFolder();
        var modelsFolder = Path.Combine(folder, "models");
        if (!Directory.Exists(modelsFolder))
        {
            Directory.CreateDirectory(modelsFolder);
        }

        return modelsFolder;
    }

    public override string GetExecutable()
    {
        string fullPath = Path.Combine(GetAndCreateWhisperFolder(), GetExecutableFileName());
        return fullPath;
    }

    public override bool IsModelInstalled(WhisperModel model)
    {
        var modelFile = GetModelForCmdLine(model.Name);
        if (!File.Exists(modelFile))
        {
            return false;
        }

        return new FileInfo(modelFile).Length > 10_000_000;
    }

    public override string GetModelForCmdLine(string modelName)
    {
        var modelFileName = Path.Combine(GetAndCreateWhisperModelFolder(null), modelName);
        return modelFileName;
    }

    public override string GetWhisperModelDownloadFileName(WhisperModel whisperModel, string url)
    {
        var folder = GetAndCreateWhisperModelFolder(whisperModel);
        var fileNameOnly = Path.GetFileName(url);
        var fileName = Path.Combine(folder, fileNameOnly);
        return fileName;
    }

    internal static string GetExecutableFileName()
    {
        if (OperatingSystem.IsWindows())
        {
            return "crispasr.exe";
        }

        return "crispasr";
    }

    public override bool CanBeDownloaded()
    {
        return true;
    }

    public override string CommandLineParameter
    {
        get => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrCohere;
        set => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrCohere = value;
    }
}