using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

/// <summary>
/// Jais-ASR (Inception / MBZUAI, Apache-2.0): a Qwen3-Omni audio tower in front of a 3.7B
/// K2-Horizon LLM, trained on Arabic dialects (Egyptian, Gulf, Levantine, Maghrebi, ...) and
/// Modern Standard Arabic plus English, French, Spanish and Italian. CrispASR's <c>jais-asr</c>
/// backend, new in v0.8.56, strips the model's dialect decision tags ("[msa]", "[egy]", ...).
///
/// On FLEURS ar_eg (30 sentences, crispasr 0.8.56, Silero VAD) q4_k scored 9.0% WER against
/// Rumble-2-Flash q8_0's 16.6% - the best Arabic model SE offers through Crisp ASR - at about
/// 75 s per 6 minutes of audio on an M4, 10x slower than Parakeet.
///
/// <c>-l</c> is only a hint: the model transcribes the language it hears, so Arabic is the
/// default rather than "auto" (which would first run crispasr's external language ID for
/// nothing). Without VAD the run is 26% WER and twice as slow, so
/// <see cref="SpeechToTextViewModel.ShouldForceCrispAsrVad"/> forces it.
///
/// The backend has no timestamps of its own; cue times come from the VAD slices, which put cue
/// starts within 0.03 s (median) of the speech onsets. An <c>-am</c> aligner is ignored unless
/// <c>--force-aligner</c> is also given, and forcing the Arabic wav2vec2 aligner made the
/// timing slightly worse, so the engine reports native timestamps and SE offers no aligner.
/// </summary>
public class CrispAsrJais : CrispAsrEngineBase
{
    public static string StaticName => "Crisp ASR Jais";
    public override string Name => StaticName;
    public override string Choice => WhisperChoice.CrispAsrJais;
    public override string Url => "https://github.com/CrispStrobe/CrispASR";
    public override string BackendName => "jais-asr";
    public override string DefaultLanguage => "ar";
    public override bool IncludeLanguage => true;
    public override bool HasNativeTimestamps => true;

    /// <summary>The first CrispASR with the jais-asr backend.</summary>
    public static readonly Version MinimumCrispAsrVersion = new(0, 8, 56);

    public override Version? GetMinimumCrispAsrVersion(WhisperModel model) => MinimumCrispAsrVersion;

    public override List<WhisperLanguage> Languages =>
        new()
        {
            new WhisperLanguage("auto", "Auto detect"),
            new WhisperLanguage("ar", "arabic"),
            new WhisperLanguage("en", "english"),
            new WhisperLanguage("fr", "french"),
            new WhisperLanguage("it", "italian"),
            new WhisperLanguage("es", "spanish"),
        };

    public override List<WhisperModel> Models =>
       new()
       {
            new WhisperModel
            {
                Name = "jais-asr-q4_k.gguf",
                Size = "3.2 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/jais-asr-GGUF/resolve/main/jais-asr-q4_k.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "jais-asr-q8_0.gguf",
                Size = "6.1 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/jais-asr-GGUF/resolve/main/jais-asr-q8_0.gguf",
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
        get => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrJais;
        set => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrJais = value;
    }
}
