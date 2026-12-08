using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

public class CrispAsrEngine : CrispAsrEngineBase
{
    private const string NamePrefix = "Crisp ASR ";
    private readonly List<CrispAsrEngineBase> _backends;

    public static string StaticName => "Crisp ASR";
    public IReadOnlyList<CrispAsrEngineBase> Backends => _backends;
    public CrispAsrEngineBase SelectedBackend { get; private set; }
    public CrispAsrEngine()
    {
        // Sorted by English WER, lowest first; the first backend is the default. SE's own FLEURS
        // runs (30 sentences, default model, with VAD) are used where they exist, otherwise the
        // published Open ASR Leaderboard average (vendor numbers, not measured in SE). Backends
        // with no English WER (Voxtral) close the general group. Specialists (one language
        // family, diarization, translation, coverage over accuracy) follow.
        _backends = new List<CrispAsrEngineBase>
        {
            new CrispAsrCohere(),     // SE 2.6 - Transcribe 2, 14 languages, the default
            new CrispAsrParakeet(),   // SE 4.1 (Ultra q8_0; published 5.80) - 25 languages, fast
            new CrispAsrArk(),        // SE 4.3 (q4_k + VAD; published 5.04) - 20 languages, weak outside English (de 18.9)
            new CrispAsrQwen3(),      // published 5.40 - 31 languages
            new CrispAsrGigaAm(),     // SE 6.2 (Multilingual-v2) - 21 languages, best de/fr/pl/ru
            new CrispAsrKyutai(),     // published 6.40 - 2.6B, English/French
            new CrispAsrCanary(),     // published 7.15 - 25 languages
            new CrispAsrGranite(),    // SE 9-12 on FLEURS en/de (published 5.33)
            new CrispAsrVoxtral(),    // no WER - Mini 3B, 9 languages

            // Chinese: FireRedASR2 3.05 vs Fun-ASR-Nano 4.55 average Mandarin CER (FireRed report).
            new CrispAsrFireRed(),
            new CrispAsrFunAsrNano(),
            //new CrispAsrFunAsrMltNano(), does not work well enough
            new CrispAsrSenseVoice(), // zh/yue/ja/ko/en
            new CrispAsrGlm(),        // zh/yue/en

            new CrispAsrJais(),       // Arabic dialects + MSA, best Arabic WER, slow (3.7B LLM)
            new CrispAsrMega(),       // Qwen3-ASR fine-tune for noisy audio, slightly worse on clean speech
            new CrispAsrOmni(),       // broadest coverage (150 listed), accuracy second
            new CrispAsrMossDiarize(),// transcription with speaker labels
            new CrispAsrIndexEcho(),  // Chinese speech -> translated subtitles
        };

        SelectedBackend = _backends[0];
    }

    public bool TrySelectBackendChoice(string choice)
    {
        var backend = _backends.FirstOrDefault(p =>
            string.Equals(p.Choice, choice, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Name, choice, StringComparison.OrdinalIgnoreCase));

        if (backend == null)
        {
            return false;
        }

        SelectBackend(backend);
        return true;
    }

    public void SelectBackend(CrispAsrEngineBase backend)
    {
        var match = _backends.FirstOrDefault(p => ReferenceEquals(p, backend) || string.Equals(p.Choice, backend.Choice, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            SelectedBackend = match;
        }
    }

    public static string GetBackendDisplayName(ICrispAsrEngine backend)
    {
        return backend.Name.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase)
            ? backend.Name[NamePrefix.Length..]
            : backend.Name;
    }

    public override string Name => StaticName;
    public override string Choice => SelectedBackend.Choice;
    public override string Url => SelectedBackend.Url;
    public override string BackendName => SelectedBackend.BackendName;
    public override string DefaultLanguage => SelectedBackend.DefaultLanguage;
    public override bool IncludeLanguage => SelectedBackend.IncludeLanguage;
    public override bool HasNativeTimestamps => SelectedBackend.HasNativeTimestamps;
    public override Version? GetMinimumCrispAsrVersion(WhisperModel model) => SelectedBackend.GetMinimumCrispAsrVersion(model);
    public override List<WhisperLanguage> Languages => SelectedBackend.Languages;
    public override List<WhisperModel> Models => SelectedBackend.Models;
    public override string Extension => SelectedBackend.Extension;
    public override string UnpackSkipFolder => SelectedBackend.UnpackSkipFolder;
    public override string CommandLineParameter
    {
        get => SelectedBackend.CommandLineParameter;
        set => SelectedBackend.CommandLineParameter = value;
    }

    public override bool IsEngineInstalled() => SelectedBackend.IsEngineInstalled();
    public override bool CanBeDownloaded() => SelectedBackend.CanBeDownloaded();
    public override string DownloadSizeText => SelectedBackend.DownloadSizeText;
    public override string GetAndCreateWhisperFolder() => SelectedBackend.GetAndCreateWhisperFolder();
    public override string GetAndCreateWhisperModelFolder(WhisperModel? whisperModel) => SelectedBackend.GetAndCreateWhisperModelFolder(whisperModel);
    public override string GetExecutable() => SelectedBackend.GetExecutable();
    public override bool IsModelInstalled(WhisperModel model) => SelectedBackend.IsModelInstalled(model);
    public override string GetModelForCmdLine(string modelName) => SelectedBackend.GetModelForCmdLine(modelName);
    public override string GetWhisperModelDownloadFileName(WhisperModel whisperModel, string url) => SelectedBackend.GetWhisperModelDownloadFileName(whisperModel, url);
    public override Task<string> GetHelpText() => SelectedBackend.GetHelpText();

    public override string ToString()
    {
        return Name;
    }
}
