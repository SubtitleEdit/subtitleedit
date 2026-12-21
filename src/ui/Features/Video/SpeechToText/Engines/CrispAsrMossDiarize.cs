using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Logic.Config;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

public class CrispAsrMossDiarize : CrispAsrDiarizingEngine
{
    public static string StaticName => "Crisp ASR MOSS Diarize";
    public override string Name => StaticName;
    public override string Choice => WhisperChoice.CrispAsrMossDiarize;
    public override string BackendName => "moss-diarize";
    public override string DefaultLanguage => "en";
    public override bool IncludeLanguage => false;

    public override List<WhisperLanguage> Languages =>
       new()
       {
            new WhisperLanguage("en", "english"),
            new WhisperLanguage("zh", "chinese"),
       };

    // q4_k is intentionally absent: it produces ~1.7x compressed timestamps (verified against
    // the jfk.wav ground truth in the model card with CrispASR v0.8.10) - same sub-8-bit
    // encoder drift that broke qwen3-asr q4_k. q8_0 and f16 both match the ground truth.
    public override List<WhisperModel> Models =>
       new()
       {
            new WhisperModel
            {
                Name = "moss-transcribe-diarize-0.9b-q8_0.gguf",
                Size = "1.41 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/MOSS-Transcribe-Diarize-GGUF/resolve/main/moss-transcribe-diarize-0.9b-q8_0.gguf",
                ],
            },
            new WhisperModel
            {
                Name = "moss-transcribe-diarize-0.9b-f16.gguf",
                Size = "1.82 GB",
                Urls =
                [
                    "https://huggingface.co/cstr/MOSS-Transcribe-Diarize-GGUF/resolve/main/moss-transcribe-diarize-0.9b-f16.gguf",
                ],
            },
       };

    public override string CommandLineParameter
    {
        get => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrMossDiarize;
        set => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrMossDiarize = value;
    }
}
