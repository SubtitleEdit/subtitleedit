using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

public class CrispAsrParakeet : CrispAsrEngineBase
{
    public static string StaticName => "Crisp ASR Parakeet";
    public override string Name => StaticName;
    public override string Choice => WhisperChoice.CrispAsrParakeet;
    public override string Url => "https://github.com/CrispStrobe/CrispASR";
    public override string BackendName => "parakeet";
    public override string DefaultLanguage => "en";
    public override bool IncludeLanguage => true;
    public override bool HasNativeTimestamps => true;

    /// <summary>
    /// The first CrispASR whose parakeet runtime has the Haas-ja KDA predictor. Older binaries load
    /// the model with null LSTM tensors and crash with an access violation on the first slice (#16900).
    /// </summary>
    public static readonly Version HaasMinimumCrispAsrVersion = new(0, 8, 50);

    public override Version? GetMinimumCrispAsrVersion(WhisperModel model) =>
        IsHaasModel(model.Name) ? HaasMinimumCrispAsrVersion : null;

    internal static bool IsHaasModel(string? modelName) =>
        modelName != null && modelName.StartsWith("haas-", StringComparison.OrdinalIgnoreCase);

    // The 25 European languages of parakeet-tdt-0.6b-v3 (also Parakeet Ultra), plus
    // Japanese for the ja TDT, ja CTC, ReazonSpeech and Haas-ja models (#15991).
    public override List<WhisperLanguage> Languages =>
       new()
       {
            new WhisperLanguage("auto", "Auto detect"),
            new WhisperLanguage("en", "english"),
            new WhisperLanguage("bg", "bulgarian"),
            new WhisperLanguage("hr", "croatian"),
            new WhisperLanguage("cs", "czech"),
            new WhisperLanguage("da", "danish"),
            new WhisperLanguage("nl", "dutch"),
            new WhisperLanguage("et", "estonian"),
            new WhisperLanguage("fi", "finnish"),
            new WhisperLanguage("fr", "french"),
            new WhisperLanguage("de", "german"),
            new WhisperLanguage("el", "greek"),
            new WhisperLanguage("hu", "hungarian"),
            new WhisperLanguage("it", "italian"),
            new WhisperLanguage("ja", "japanese"),
            new WhisperLanguage("lv", "latvian"),
            new WhisperLanguage("lt", "lithuanian"),
            new WhisperLanguage("mt", "maltese"),
            new WhisperLanguage("pl", "polish"),
            new WhisperLanguage("pt", "portuguese"),
            new WhisperLanguage("ro", "romanian"),
            new WhisperLanguage("ru", "russian"),
            new WhisperLanguage("sk", "slovak"),
            new WhisperLanguage("sl", "slovenian"),
            new WhisperLanguage("es", "spanish"),
            new WhisperLanguage("sv", "swedish"),
            new WhisperLanguage("uk", "ukrainian"),
       };

    public override List<WhisperModel> Models =>
       new()
       {
            // Parakeet Ultra - moondream's post-trained parakeet-tdt-0.6b-v3 (same architecture,
            // tokenizer and 25 languages, CC-BY-4.0). Lower WER than v3 on every benchmark on its
            // model card, most on FLEURS and long-form audio. q4_k is upstream's registry default.
            // Subtitle Edit selects F16 first when no model has been saved.
            new WhisperModel
            {
                Name = "parakeet-ultra-f16.gguf",
                Size = "1.26 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-ultra-GGUF/resolve/main/parakeet-ultra-f16.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-ultra-q4_k.gguf",
                Size = "402 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-ultra-GGUF/resolve/main/parakeet-ultra-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-ultra-q8_0.gguf",
                Size = "674 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-ultra-GGUF/resolve/main/parakeet-ultra-q8_0.gguf",
                ],
            },

            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-v3-q4_k.gguf",
                Size = "489 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-v3-GGUF/resolve/main/parakeet-tdt-0.6b-v3-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-v3-q5_0.gguf",
                Size = "541 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-v3-GGUF/resolve/main/parakeet-tdt-0.6b-v3-q5_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-v3-q8_0.gguf",
                Size = "745 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-v3-GGUF/resolve/main/parakeet-tdt-0.6b-v3-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-v3.gguf",
                Size = "1.26 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-v3-GGUF/resolve/main/parakeet-tdt-0.6b-v3.gguf",
                ],
            },

            // Phonon-2 - Fermion Research's English-only retrain of parakeet-tdt-0.6b-v3
            // (CC-BY-4.0), wired into CrispASR v0.8.40. Same runtime, punctuated mixed-case
            // output. q8_0 is upstream's registry default; q4_k drifts more from the reference
            // (15/21 exact transcripts against 19/21 for q8_0 in upstream's check).
            new WhisperModel
            {
                Name = "phonon2-q4_k.gguf",
                Size = "402 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/phonon2-GGUF/resolve/main/phonon2-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "phonon2-q8_0.gguf",
                Size = "674 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/phonon2-GGUF/resolve/main/phonon2-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "phonon2-f16.gguf",
                Size = "1.26 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/phonon2-GGUF/resolve/main/phonon2-f16.gguf",
                ],
            },

            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-ja-q4_k.gguf",
                Size = "476 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-ja-GGUF/resolve/main/parakeet-tdt-0.6b-ja-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                // Upstream's recommended default for ja since CrispASR v0.8.8:
                // TDT output byte-identical to F16 at roughly half the size.
                Name = "parakeet-tdt-0.6b-ja-q8_0.gguf",
                Size = "744 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-ja-GGUF/resolve/main/parakeet-tdt-0.6b-ja-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-ja.gguf",
                Size = "1.25 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-ja-GGUF/resolve/main/parakeet-tdt-0.6b-ja.gguf",
                ],
            },

            // ReazonSpeech NeMo v2 - Japanese-only FastConformer-RNNT trained on ~35k hours
            // of Japanese audio. Runs on the parakeet backend (RNNT decode path picked from
            // the GGUF metadata); q8_0 is upstream's recommended default.
            new WhisperModel
            {
                Name = "reazonspeech-nemo-v2-q4_k.gguf",
                Size = "406 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/reazonspeech-nemo-v2-GGUF/resolve/main/reazonspeech-nemo-v2-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "reazonspeech-nemo-v2-q8_0.gguf",
                Size = "667 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/reazonspeech-nemo-v2-GGUF/resolve/main/reazonspeech-nemo-v2-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "reazonspeech-nemo-v2-f16.gguf",
                Size = "1.24 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/reazonspeech-nemo-v2-GGUF/resolve/main/reazonspeech-nemo-v2-f16.gguf",
                ],
            },

            // Haas-ja v1.0 (third-intelligence, Apache-2.0) - Japanese-only 600M FastConformer
            // encoder + Kimi Delta Attention predictor + TDT joint. Runs on the parakeet backend
            // from CrispASR v0.8.50; q8_0 is upstream's recommended default.
            new WhisperModel
            {
                Name = "haas-ja-v1.0-q4_k.gguf",
                Size = "386 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/Haas-ja-v1.0-GGUF/resolve/main/haas-ja-v1.0-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "haas-ja-v1.0-q8_0.gguf",
                Size = "656 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/Haas-ja-v1.0-GGUF/resolve/main/haas-ja-v1.0-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "haas-ja-v1.0-f16.gguf",
                Size = "1.23 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/Haas-ja-v1.0-GGUF/resolve/main/haas-ja-v1.0-f16.gguf",
                ],
            },

            // DeNA’s Japanese dialogue fine-tune uses the same Haas-ja predictor (#17643).
            new WhisperModel
            {
                Name = "haas-ja-v1.0-dialogue-q4_k.gguf",
                Size = "386 MB",
                Urls =
                [
                    "https://huggingface.co/niksedk/Haas-ja-v1.0-dialogue-GGUF/resolve/main/haas-ja-v1.0-dialogue-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "haas-ja-v1.0-dialogue-q8_0.gguf",
                Size = "656 MB",
                Urls =
                [
                    "https://huggingface.co/niksedk/Haas-ja-v1.0-dialogue-GGUF/resolve/main/haas-ja-v1.0-dialogue-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "haas-ja-v1.0-dialogue-f16.gguf",
                Size = "1.23 GB",
                Urls =
                [
                    "https://huggingface.co/niksedk/Haas-ja-v1.0-dialogue-GGUF/resolve/main/haas-ja-v1.0-dialogue-f16.gguf",
                ],
            },

            // Japanese fine-tune of parakeet-ctc-1.1b - CTC head, so it is far less sensitive
            // to quantization than the small ja TDT decoder (which can loop).
            new WhisperModel
            {
                Name = "parakeet-ctc-1.1b-ja-q4_k.gguf",
                Size = "672 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-ctc-1.1b-ja-GGUF/resolve/main/parakeet-ctc-1.1b-ja-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-ctc-1.1b-ja-q8_0.gguf",
                Size = "1.14 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-ctc-1.1b-ja-GGUF/resolve/main/parakeet-ctc-1.1b-ja-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-ctc-1.1b-ja-f16.gguf",
                Size = "2.13 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-ctc-1.1b-ja-GGUF/resolve/main/parakeet-ctc-1.1b-ja-f16.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-rnnt-0.6b-q4_k.gguf",
                Size = "468 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-rnnt-0.6b-GGUF/resolve/main/parakeet-rnnt-0.6b-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-rnnt-0.6b-f16.gguf",
                Size = "1.24 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-rnnt-0.6b-GGUF/resolve/main/parakeet-rnnt-0.6b-f16.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-rnnt-1.1b-q4_k.gguf",
                Size = "808 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-rnnt-1.1b-GGUF/resolve/main/parakeet-rnnt-1.1b-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-rnnt-1.1b-f16.gguf",
                Size = "2.14 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-rnnt-1.1b-GGUF/resolve/main/parakeet-rnnt-1.1b-f16.gguf",
                ],
            },

            // Largest TDT variant - the accuracy ceiling for this backend. Roughly
            // 1.3x-1.6x the download of tdt-0.6b-v3 depending on quant (652 MB vs
            // 489 MB at q4_k, 2.00 GB vs 1.26 GB at F16).
            new WhisperModel
            {
                Name = "parakeet-tdt-1.1b-q4_k.gguf",
                Size = "652 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-1.1b-GGUF/resolve/main/parakeet-tdt-1.1b-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt-1.1b-q8_0.gguf",
                Size = "1.07 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-1.1b-GGUF/resolve/main/parakeet-tdt-1.1b-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt-1.1b.gguf",
                Size = "2.00 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-1.1b-GGUF/resolve/main/parakeet-tdt-1.1b.gguf",
                ],
            },

            // v2 predates the multilingual v3: English only, but trained for mixed-case
            // output with punctuation, which suits subtitling better than a bare lowercase
            // transcript. Worth keeping alongside v3 for English-only jobs.
            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-v2-q4_k.gguf",
                Size = "379 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-v2-GGUF/resolve/main/parakeet-tdt-0.6b-v2-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-v2-q8_0.gguf",
                Size = "634 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-v2-GGUF/resolve/main/parakeet-tdt-0.6b-v2-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt-0.6b-v2.gguf",
                Size = "1.15 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt-0.6b-v2-GGUF/resolve/main/parakeet-tdt-0.6b-v2.gguf",
                ],
            },

            // Smallest model on this backend by a wide margin - the q4_k build is 75 MB,
            // for low-end CPUs where even the 0.6b variants are too slow. TDT head, so
            // native timestamps still apply.
            new WhisperModel
            {
                Name = "parakeet-tdt_ctc-110m-q4_k.gguf",
                Size = "75 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt_ctc-110m-GGUF/resolve/main/parakeet-tdt_ctc-110m-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt_ctc-110m-q8_0.gguf",
                Size = "121 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt_ctc-110m-GGUF/resolve/main/parakeet-tdt_ctc-110m-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt_ctc-110m.gguf",
                Size = "219 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt_ctc-110m-GGUF/resolve/main/parakeet-tdt_ctc-110m.gguf",
                ],
            },

            // Hybrid TDT+CTC at 1.1b - same TDT decoding path (and native timestamps) as
            // parakeet-tdt-1.1b, with a CTC head available to the runtime.
            new WhisperModel
            {
                Name = "parakeet-tdt_ctc-1.1b-q4_k.gguf",
                Size = "654 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt_ctc-1.1b-GGUF/resolve/main/parakeet-tdt_ctc-1.1b-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt_ctc-1.1b-q8_0.gguf",
                Size = "1.07 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt_ctc-1.1b-GGUF/resolve/main/parakeet-tdt_ctc-1.1b-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "parakeet-tdt_ctc-1.1b.gguf",
                Size = "2.00 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/parakeet-tdt_ctc-1.1b-GGUF/resolve/main/parakeet-tdt_ctc-1.1b.gguf",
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
        get => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrParakeet;
        set => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrParakeet = value;
    }
}