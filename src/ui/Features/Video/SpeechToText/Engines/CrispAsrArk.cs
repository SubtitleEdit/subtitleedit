using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

public class CrispAsrArk : CrispAsrEngineBase
{
    public static string StaticName => "Crisp ASR ARK";
    public override string Name => StaticName;
    public override string Choice => WhisperChoice.CrispAsrArk;
    public override string Url => "https://github.com/CrispStrobe/CrispASR";
    public override string BackendName => "ark-asr";
    public override string DefaultLanguage => "en";
    public override bool IncludeLanguage => true;

    // crispasr turns "-l de" into the English instruction "Transcribe the audio in German.", and
    // ARK answers many non-English sentences with an English translation instead. The same
    // instruction written in the spoken language fixes most of it. FLEURS (30 sentences per
    // language, crispasr 0.8.57, q4_k, Silero VAD), WER %:
    //
    //            -l only   native --ask   (no instruction / -l auto / "... Do not translate.")
    //   de         55.3        18.9       (72.0 / 68.8 / 71.5)
    //   fr         13.7        11.2
    //   nl         56.6        32.1
    //   pl         47.6        27.0
    //   en          4.3           -       (English keeps crispasr's own instruction)
    //
    // Still far behind Cohere 2 (de 2.8, fr 4.2, nl 4.2, pl 3.7): a few sentences per language
    // still come back in English. Other languages are untested and keep crispasr's instruction.
    private static readonly Dictionary<string, string> NativeInstructions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["de"] = "Bitte transkribiere dieses Audio auf Deutsch.",
        ["fr"] = "Transcris cet audio en français.",
        ["nl"] = "Transkribeer deze audio in het Nederlands.",
        ["pl"] = "Przepisz to nagranie po polsku.",
    };

    /// <summary>
    /// The <c>--ask</c> argument (with a trailing space) that gives ARK its transcription
    /// instruction in the spoken language, or an empty string when there is none for
    /// <paramref name="languageCode"/> or the user already passes their own <c>--ask</c>.
    /// </summary>
    public static string GetAskArgument(string? languageCode, string? userArgs)
    {
        if (languageCode == null ||
            !NativeInstructions.TryGetValue(languageCode, out var instruction) ||
            Regex.IsMatch(userArgs ?? string.Empty, @"(^|\s)--ask\b"))
        {
            return string.Empty;
        }

        return $"--ask \"{instruction}\" ";
    }

    // ARK-ASR-3B = Whisper-large-v3 encoder (partial RoPE) + Qwen2.5-3B LM decoder.
    // 19 languages per the CrispASR model card.
    public override List<WhisperLanguage> Languages =>
        new()
        {
            new WhisperLanguage("auto", "Auto detect"),
            new WhisperLanguage("zh", "chinese"),
            new WhisperLanguage("en", "english"),
            new WhisperLanguage("de", "german"),
            new WhisperLanguage("ja", "japanese"),
            new WhisperLanguage("fr", "french"),
            new WhisperLanguage("ko", "korean"),
            new WhisperLanguage("es", "spanish"),
            new WhisperLanguage("pl", "polish"),
            new WhisperLanguage("it", "italian"),
            new WhisperLanguage("ro", "romanian"),
            new WhisperLanguage("hu", "hungarian"),
            new WhisperLanguage("cs", "czech"),
            new WhisperLanguage("nl", "dutch"),
            new WhisperLanguage("fi", "finnish"),
            new WhisperLanguage("hr", "croatian"),
            new WhisperLanguage("sk", "slovak"),
            new WhisperLanguage("sl", "slovenian"),
            new WhisperLanguage("et", "estonian"),
            new WhisperLanguage("lt", "lithuanian"),
        };

    public override List<WhisperModel> Models =>
       new()
       {
            new WhisperModel
            {
                Name = "ark-asr-3b-q4_k.gguf",
                Size = "3.52 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/ark-asr-3b-GGUF/resolve/main/ark-asr-3b-q4_k.gguf"
                ],
            },
            new WhisperModel
            {
                Name = "ark-asr-3b-q8_0.gguf",
                Size = "4.29 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/ark-asr-3b-GGUF/resolve/main/ark-asr-3b-q8_0.gguf"
                ],
            },
            new WhisperModel
            {
                Name = "ark-asr-3b-f16.gguf",
                Size = "7.51 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/ark-asr-3b-GGUF/resolve/main/ark-asr-3b-f16.gguf"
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
        get => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrArk;
        set => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrArk = value;
    }
}
