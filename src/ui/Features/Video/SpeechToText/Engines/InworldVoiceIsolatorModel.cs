using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

/// <summary>Inworld's offline voice isolation model for CrispASR's separation command.</summary>
public static class InworldVoiceIsolatorModel
{
    public const string FileName = "voice-isolator-f16.gguf";
    public const string Url = "https://huggingface.co/cstr/inworld-voice-isolator-GGUF/resolve/main/" + FileName;
    public const string Size = "129 MB";
    public const string DisplayName = "Inworld Voice Isolator";
    public const string SpeechStem = "voice";

    public static readonly Version MinimumRuntimeVersion = new(0, 8, 55);

    public static WhisperModel ToWhisperModel() => new()
    {
        Name = FileName,
        Size = Size,
        Urls = new[] { Url },
    };
}
