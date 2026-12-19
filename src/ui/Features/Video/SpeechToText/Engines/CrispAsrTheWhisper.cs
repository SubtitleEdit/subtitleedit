using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

public sealed class CrispAsrTheWhisper : CrispAsrEngineBase
{
    public override string Name => Choice;
    public override string Choice => WhisperChoice.CrispAsrTheWhisper;
    public override string BackendName => "thewhisper";
    public override string Url => "https://github.com/CrispStrobe/CrispASR";
    public override string DefaultLanguage => "en";
    public override bool IncludeLanguage => true;
    public override bool HasNativeTimestamps => true;
    public override Version? GetMinimumCrispAsrVersion(WhisperModel model) => new Version(0, 8, 61);

    public override List<WhisperLanguage> Languages =>
        [new("auto", "Auto detect"), .. WhisperLanguage.StandardLanguages.OrderBy(language => language.Name)];

    public override List<WhisperModel> Models =>
    [
        new()
        {
            Name = "thewhisper-large-v3-turbo-q4_k.bin",
            Size = "474 MB",
            Urls = ["https://huggingface.co/cstr/thewhisper-large-v3-turbo-GGML/resolve/6ca65424f45f7b73365e2808cfa74d7d62cc3be8/thewhisper-large-v3-turbo-q4_k.bin"],
        },
    ];

    public override string Extension => string.Empty;
    public override string UnpackSkipFolder => string.Empty;
    public override bool CanBeDownloaded() => true;
    public override bool IsEngineInstalled() => File.Exists(GetExecutable());
    public override string ToString() => CrispAsrEngine.GetBackendDisplayName(this);

    public override string GetAndCreateWhisperFolder() =>
        Directory.CreateDirectory(Se.CrispAsrFolder).FullName;

    public override string GetAndCreateWhisperModelFolder(WhisperModel? whisperModel) =>
        Directory.CreateDirectory(Path.Combine(GetAndCreateWhisperFolder(), "models")).FullName;

    public override string GetExecutable() =>
        Path.Combine(GetAndCreateWhisperFolder(), OperatingSystem.IsWindows() ? "crispasr.exe" : "crispasr");

    // The pinned Q4_K file is the only supported model. Reject interrupted downloads.
    public override bool IsModelInstalled(WhisperModel model) =>
        new FileInfo(GetModelForCmdLine(model.Name)) is { Exists: true, Length: 474_012_066 };

    public override string GetModelForCmdLine(string modelName) =>
        Path.Combine(GetAndCreateWhisperModelFolder(null), modelName);

    public override string GetWhisperModelDownloadFileName(WhisperModel whisperModel, string url) =>
        GetModelForCmdLine(whisperModel.Name);

    public override string CommandLineParameter
    {
        get => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrTheWhisper;
        set => Se.Settings.Tools.AudioToText.CommandLineParameterCrispAsrTheWhisper = value;
    }
}
