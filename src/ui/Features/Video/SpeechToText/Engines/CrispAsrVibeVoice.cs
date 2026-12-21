using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

public class CrispAsrVibeVoice : CrispAsrDiarizingEngine
{
    public override string Name => WhisperChoice.CrispAsrVibeVoice;
    public override string Choice => Name;
    public override string BackendName => "vibevoice";
    public override string DefaultLanguage => "auto";
    public override bool IncludeLanguage => true;

    // Earlier versions return raw JSON instead of timed, speaker-labelled segments.
    private static readonly Version MinimumVersion = new(0, 8, 24);
    public override Version? GetMinimumCrispAsrVersion(WhisperModel model) => MinimumVersion;

    // Language tags from https://huggingface.co/microsoft/VibeVoice-ASR-HF
    public override List<WhisperLanguage> Languages =>
    [
        new("auto", "Auto detect"),
        new("en", "English"),
        new("zh", "Chinese"),
        new("es", "Spanish"),
        new("pt", "Portuguese"),
        new("de", "German"),
        new("ja", "Japanese"),
        new("ko", "Korean"),
        new("fr", "French"),
        new("ru", "Russian"),
        new("id", "Indonesian"),
        new("sv", "Swedish"),
        new("it", "Italian"),
        new("he", "Hebrew"),
        new("nl", "Dutch"),
        new("pl", "Polish"),
        new("no", "Norwegian"),
        new("tr", "Turkish"),
        new("th", "Thai"),
        new("ar", "Arabic"),
        new("hu", "Hungarian"),
        new("ca", "Catalan"),
        new("cs", "Czech"),
        new("da", "Danish"),
        new("fa", "Persian"),
        new("af", "Afrikaans"),
        new("hi", "Hindi"),
        new("fi", "Finnish"),
        new("et", "Estonian"),
        new("aa", "Afar"),
        new("el", "Greek"),
        new("ro", "Romanian"),
        new("vi", "Vietnamese"),
        new("bg", "Bulgarian"),
        new("is", "Icelandic"),
        new("sl", "Slovenian"),
        new("sk", "Slovak"),
        new("lt", "Lithuanian"),
        new("sw", "Swahili"),
        new("uk", "Ukrainian"),
        new("kl", "Greenlandic"),
        new("lv", "Latvian"),
        new("hr", "Croatian"),
        new("ne", "Nepali"),
        new("sr", "Serbian"),
        new("tl", "Tagalog"),
        new("yi", "Yiddish"),
        new("ms", "Malay"),
        new("ur", "Urdu"),
        new("mn", "Mongolian"),
        new("hy", "Armenian"),
        new("jv", "Javanese"),
    ];

    public override List<WhisperModel> Models =>
    [
        Model("q4_k", "4.81 GB", 4_811_829_376),
        Model("q8_0", "9.45 GB", 9_445_577_088),
        Model("f16", "16.66 GB", 16_664_915_264),
    ];

    private static WhisperModel Model(string variant, string size, long bytes)
    {
        var name = $"vibevoice-asr-{variant}.gguf";
        return new WhisperModel
        {
            Name = name,
            Size = size,
            Bytes = bytes,
            TranscribeOnly = true,
            Urls = [$"https://huggingface.co/cstr/vibevoice-asr-GGUF/resolve/main/{name}"],
        };
    }

    public override bool IsModelInstalled(WhisperModel model)
    {
        var file = new FileInfo(GetModelForCmdLine(model.Name));
        return file.Exists && file.Length == model.Bytes;
    }

    public override string CommandLineParameter
    {
        get => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrVibeVoice;
        set => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrVibeVoice = value;
    }
}
