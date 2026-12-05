using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

/// <summary>
/// GigaAM (ai-sage) through CrispASR's <c>gigaam</c> backend, which loads every GigaAM revision
/// from the GGUF itself. Two families, both new in CrispASR v0.8.56:
///
/// GigaAM-Multilingual-v2 - 21 languages, language hint via <c>-l</c> or its own detection with
/// <c>-l auto</c>. On FLEURS (30 sentences per language, crispasr 0.8.56, with VAD) it had the
/// lowest WER of any Crisp ASR model SE ships in de 4.5 / fr 3.9 / pl 3.9 / ru 3.7, against
/// Parakeet Ultra q8_0's 4.4 / 5.6 / 6.5 / 5.1, at the same speed; English 6.2 vs Ultra's 4.1.
///
/// GigaAM-v4 - Russian and English, a quarter of the size. FLEURS ru 4.4 (v3 had 6.0, so v3 is
/// no longer listed: same size and licence, v4 is better). v0.8.56's CLI still calls the backend
/// "ru-only" and rejects <c>-l en</c>, yet <c>-l auto</c> transcribes English (4.6) without an
/// external language-ID model - see <see cref="GetLanguageCode"/>.
///
/// Only the e2e (SPM) heads are listed: they emit punctuation and capitalisation natively, which
/// subtitles want; the raw heads return bare lowercase text. Both families need VAD on long
/// audio - their own long-form VAD is not in the port and fixed chunks drop words at every cut
/// (Multilingual-v2 17-32% WER without it), which <see cref="SpeechToTextViewModel"/> forces.
/// </summary>
public class CrispAsrGigaAm : CrispAsrEngineBase
{
    public static string StaticName => "Crisp ASR GigaAM";
    public override string Name => StaticName;
    public override string Choice => WhisperChoice.CrispAsrGigaAm;
    public override string Url => "https://github.com/CrispStrobe/CrispASR";
    public override string BackendName => "gigaam";
    public override string DefaultLanguage => "auto";
    public override bool IncludeLanguage => true;
    public override bool HasNativeTimestamps => true;

    /// <summary>The first CrispASR that loads GigaAM-v4 and GigaAM-Multilingual-v2.</summary>
    public static readonly Version MinimumCrispAsrVersion = new(0, 8, 56);

    public override Version? GetMinimumCrispAsrVersion(WhisperModel model) => MinimumCrispAsrVersion;

    internal static bool IsV4Model(string? modelName) =>
        modelName != null && modelName.StartsWith("gigaam-v4-", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The <c>-l</c> value for <paramref name="modelName"/>. GigaAM-v4 accepts only "ru" or
    /// "auto" (anything else aborts the run), and with "auto" it handles English itself.
    /// </summary>
    public static string GetLanguageCode(string? modelName, string languageCode) =>
        IsV4Model(modelName) && !string.Equals(languageCode, "ru", StringComparison.OrdinalIgnoreCase)
            ? "auto"
            : languageCode;

    // GigaAM-Multilingual-v2's 21 languages; GigaAM-v4 does Russian and English.
    public override List<WhisperLanguage> Languages =>
        new()
        {
            new WhisperLanguage("auto", "Auto detect"),
            new WhisperLanguage("hy", "armenian"),
            new WhisperLanguage("az", "azerbaijani"),
            new WhisperLanguage("ba", "bashkir"),
            new WhisperLanguage("be", "belarusian"),
            new WhisperLanguage("nl", "dutch"),
            new WhisperLanguage("en", "english"),
            new WhisperLanguage("fr", "french"),
            new WhisperLanguage("ka", "georgian"),
            new WhisperLanguage("de", "german"),
            new WhisperLanguage("it", "italian"),
            new WhisperLanguage("kk", "kazakh"),
            new WhisperLanguage("ky", "kyrgyz"),
            new WhisperLanguage("pl", "polish"),
            new WhisperLanguage("pt", "portuguese"),
            new WhisperLanguage("ro", "romanian"),
            new WhisperLanguage("ru", "russian"),
            new WhisperLanguage("es", "spanish"),
            new WhisperLanguage("tg", "tajik"),
            new WhisperLanguage("tt", "tatar"),
            new WhisperLanguage("tk", "turkmen"),
            new WhisperLanguage("uz", "uzbek"),
        };

    public override List<WhisperModel> Models =>
       new()
       {
            new WhisperModel
            {
                Name = "gigaam-multilingual-v2-e2e-rnnt-q8_0.gguf",
                Size = "864 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/gigaam-multilingual-v2-GGUF/resolve/main/gigaam-multilingual-v2-e2e-rnnt-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "gigaam-multilingual-v2-e2e-rnnt-f16.gguf",
                Size = "1.6 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/gigaam-multilingual-v2-GGUF/resolve/main/gigaam-multilingual-v2-e2e-rnnt-f16.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "gigaam-v4-e2e-rnnt-q8_0.gguf",
                Size = "263 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/gigaam-v4-GGUF/resolve/main/gigaam-v4-e2e-rnnt-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "gigaam-v4-e2e-rnnt-f16.gguf",
                Size = "485 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/gigaam-v4-GGUF/resolve/main/gigaam-v4-e2e-rnnt-f16.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "gigaam-v4-e2e-ctc-q8_0.gguf",
                Size = "256 MB",
                Urls =
                [
                    "https://huggingface.co/cstr/gigaam-v4-GGUF/resolve/main/gigaam-v4-e2e-ctc-q8_0.gguf",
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
        get => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrGigaAm;
        set => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrGigaAm = value;
    }
}
