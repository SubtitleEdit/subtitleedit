using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Azure;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AudioToText;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

/// <summary>
/// Online speech-to-text via Azure AI Speech fast transcription, including Microsoft's
/// MAI-Transcribe models, with word timings. See <see cref="AzureSttService"/>.
/// </summary>
public class AzureSttEngine : IOnlineSttEngine
{
    public static string StaticName => "Azure Speech (MAI-Transcribe)";
    public string Name => StaticName;
    public string Choice => WhisperChoice.AzureSpeech;
    public string Url => "https://learn.microsoft.com/azure/ai-services/speech-service/mai-transcribe";

    public override string ToString() => Name;

    public List<WhisperLanguage> Languages => WhisperLanguage.Languages.OrderBy(p => p.Name).ToList();
    public List<WhisperModel> Models => new();

    public string Extension => string.Empty;
    public string UnpackSkipFolder => string.Empty;

    public bool IsEngineInstalled() => true;
    public bool CanBeDownloaded() => false;

    public ISttTranscriber? CreateTranscriber(out string? configErrorMessage)
    {
        var settings = AzureSttSettings.FromConfiguration();
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            configErrorMessage = Se.Language.General.OnlineSttApiKeyMissing;
            return null;
        }

        configErrorMessage = null;
        return new AzureSttService(settings);
    }

    public string ProbeUrl => AzureSttService.GetBaseUrl(AzureSttSettings.GetEffectiveRegion()) + "/";

    // One request may carry up to 2 hours / 250 MB. Stay well inside both; diarization
    // is documented to support shorter recordings, so the duration cap is conservative.
    public long UploadThresholdBytes => 200L * 1024 * 1024;
    public long ChunkSizeBytes => 150L * 1024 * 1024;
    public double MaxChunkSeconds => 90 * 60;

    public string GetAndCreateWhisperFolder() => WhisperHelper.GetWhisperFolder(WhisperChoice.AzureSpeech) ?? string.Empty;
    public string GetAndCreateWhisperModelFolder(WhisperModel? whisperModel) => new WhisperModel().ModelFolder;
    public string GetExecutable() => string.Empty;
    public bool IsModelInstalled(WhisperModel model) => true;
    public string GetModelForCmdLine(string modelName) => modelName;
    public string GetWhisperModelDownloadFileName(WhisperModel whisperModel, string url) => string.Empty;

    public Task<string> GetHelpText() => Task.FromResult(
        "Azure AI Speech fast transcription, with Microsoft's MAI-Transcribe models and word level timings.\n\n" +
        "Setup:\n" +
        " 1. In the Azure portal create a Speech (or Foundry) resource in a region that offers MAI-Transcribe: " +
        "centralindia, centralus, eastus, northeurope, southeastasia, swedencentral, westeurope, westus or westus2.\n" +
        " 2. Copy one of its keys into the API key field.\n" +
        " 3. Enter the resource's region, or its full endpoint (https://<name>.cognitiveservices.azure.com).\n\n" +
        "The key and region of the Azure text-to-speech engine are used when these fields are empty.\n\n" +
        "Model: MAI-Transcribe-2.5 (65 languages) or MAI-Transcribe-2 (60 languages). " +
        "Enter 'standard' to use Azure's regular fast transcription model instead.\n" +
        "Language: leave empty for automatic detection (also handles code switching), or a code such as en or da. " +
        "Chinese output may be Simplified Chinese even with zh-TW; convert it afterwards if needed.\n" +
        "Phrase list: product names, terms and other words the model should recognise, one per line " +
        "(up to 10,000 words for MAI-Transcribe-2.5, 200 for MAI-Transcribe-2).\n" +
        "A request may hold up to 2 hours of audio, so longer files are split.");

    public string CommandLineParameter
    {
        get => string.Empty;
        set { }
    }
}
