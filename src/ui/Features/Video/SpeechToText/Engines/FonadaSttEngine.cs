using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Fonada;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AudioToText;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

public sealed class FonadaSttEngine : IOnlineSttEngine
{
    public string Name => WhisperChoice.FonadaLabs;
    public string Choice => WhisperChoice.FonadaLabs;
    public string Url => "https://api.fonada.ai/v3/asr/transcribe";
    public string ProbeUrl => "https://api.fonada.ai";
    public long UploadThresholdBytes => 19_000_000;
    public long ChunkSizeBytes => 19_000_000;
    // 16 kHz mono PCM uses 32,000 bytes/second. Leave room for headers
    // and silence-boundary adjustment within the 19 MB upload target.
    public double MaxChunkSeconds => 570;
    public List<WhisperLanguage> Languages => WhisperLanguage.Languages.OrderBy(p => p.Name).ToList();
    public List<WhisperModel> Models => new();
    public string Extension => string.Empty;
    public string UnpackSkipFolder => string.Empty;
    public bool IsEngineInstalled() => true;
    public bool CanBeDownloaded() => false;
    public ISttTranscriber? CreateTranscriber(out string? configErrorMessage)
    {
        var settings = Se.Settings.Tools;
        configErrorMessage = FonadaSttService.Validate(settings);
        return configErrorMessage == null ? new FonadaSttService(settings) : null;
    }
    public string GetAndCreateWhisperFolder() => string.Empty;
    public string GetAndCreateWhisperModelFolder(WhisperModel? whisperModel) => string.Empty;
    public string GetExecutable() => string.Empty;
    public bool IsModelInstalled(WhisperModel model) => true;
    public string GetModelForCmdLine(string modelName) => modelName;
    public string GetWhisperModelDownloadFileName(WhisperModel whisperModel, string url) => string.Empty;
    public Task<string> GetHelpText() => Task.FromResult("FonadaLabs Kapture 3.1 cloud speech to text. Set your API key and language. The v3 endpoint accepts a file and language_id; mode, hotwords, and fallback language are unavailable.");
    public string CommandLineParameter { get => string.Empty; set { } }
    public override string ToString() => Name;
}
