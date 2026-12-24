using Nikse.SubtitleEdit.Features.Video.BackgroundMusic;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.CloneReferenceCleaning;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using System.Text.Json;

namespace UITests.Features.Video.TextToSpeech.Engines;

/// <summary>
/// The audio.cpp runtime is one binary shared by four engines, and each support-files build
/// only compiles the families it was asked for. The installer reads the archive's
/// BUILD-INFO.txt to see whether the installed build can serve the engine at all — without
/// that check an August build (index_tts2 only) looked "installed" to FireRedTTS3 and failed
/// at synthesis with "unsupported model family hint" until the user re-downloaded by hand.
/// </summary>
public class AudioCppRuntimeBuildInfoTests
{
    private const string BuildInfo2026_09_17 =
        "audio.cpp build for SubtitleEdit's IndexTTS-2.5 engine\n" +
        "source      : https://github.com/0xShug0/audio.cpp\n" +
        "ref         : 4af143229384fb6da3f373dc87de145ae954609b\n" +
        "models      : index_tts2,higgs_audio_tts,fish_audio,fireredtts3\n" +
        "backend     : metal (arm64)\n" +
        "built       : 2026-09-17T04:28:06Z by Build audio.cpp IndexTTS release archives\n";

    private const string BuildInfo2026_09_17b =
        "audio.cpp build for SubtitleEdit's IndexTTS-2.5 engine\n" +
        "source      : https://github.com/0xShug0/audio.cpp\n" +
        "ref         : 4af143229384fb6da3f373dc87de145ae954609b\n" +
        "models      : index_tts2,higgs_audio_tts,fish_audio,fireredtts3,ace_step\n" +
        "backend     : metal (arm64)\n";

    private const string BuildInfo2026_10_04 =
        "audio.cpp build for SubtitleEdit's IndexTTS-2.5 engine\n" +
        "source      : https://github.com/0xShug0/audio.cpp\n" +
        "ref         : d3ab9df288131aeb83a3c361f0eb1e464b41dea0\n" +
        "models      : index_tts2,higgs_audio_tts,fish_audio,fireredtts3,ace_step,kugelaudio\n" +
        "backend     : metal (arm64)\n";

    private const string BuildInfo2026_10_08b =
        "audio.cpp build for SubtitleEdit's IndexTTS-2.5 engine\n" +
        "source      : https://github.com/0xShug0/audio.cpp\n" +
        "ref         : f04de8ec38e69c5b97c024542395278608b1450b\n" +
        "models      : index_tts2,higgs_audio_tts,fish_audio,fireredtts3,ace_step,kugelaudio,sidon\n" +
        "backend     : metal (arm64)\n";

    private const string BuildInfo2026_10_13 =
        "audio.cpp build for SubtitleEdit's IndexTTS-2.5 engine\n" +
        "source      : https://github.com/0xShug0/audio.cpp\n" +
        "ref         : f04de8ec38e69c5b97c024542395278608b1450b\n" +
        "models      : index_tts2,higgs_audio_tts,fish_audio,fireredtts3,ace_step,kugelaudio,sidon,breeze_tts\n" +
        "backend     : metal (arm64)\n";

    private const string BuildInfo2026_12_22 =
        "audio.cpp build for SubtitleEdit's IndexTTS-2.5 engine\n" +
        "source      : https://github.com/0xShug0/audio.cpp\n" +
        "ref         : 488cdc6f4b2e16ce01f000c5d93e717e70c0ff76\n" +
        "models      : index_tts2,higgs_audio_tts,fish_audio,fireredtts3,ace_step,kugelaudio,sidon,breeze_tts,voxtral_tts\n" +
        "backend     : metal (arm64)\n";

    [Fact]
    public void ParseBuiltModelFamilies_ReadsTheModelsLine()
    {
        var families = AudioCppRuntime.ParseBuiltModelFamilies(BuildInfo2026_09_17);

        Assert.NotNull(families);
        Assert.Equal(new[] { "index_tts2", "higgs_audio_tts", "fish_audio", "fireredtts3" }, families);
    }

    [Fact]
    public void ParseBuiltModelFamilies_AugustBuildLacksTheNewerFamilies()
    {
        var families = AudioCppRuntime.ParseBuiltModelFamilies(
            "audio.cpp build for SubtitleEdit's IndexTTS-2.5 engine\r\nmodels      : index_tts2\r\nbackend     : cpu\r\n");

        Assert.NotNull(families);
        Assert.Contains(IndexTts25AudioCpp.FamilyName, families);
        Assert.DoesNotContain(FireRedTts3AudioCpp.FamilyName, families);
        Assert.DoesNotContain(HiggsTtsAudioCpp.FamilyName, families);
    }

    [Fact]
    public void ParseBuiltModelFamilies_NoModelsLine_IsUnknown()
    {
        Assert.Null(AudioCppRuntime.ParseBuiltModelFamilies("source : x\nref : y\n"));
        Assert.Null(AudioCppRuntime.ParseBuiltModelFamilies(string.Empty));
    }

    [Fact]
    public void EveryAudioCppEngineFamily_IsInThePinnedBuild()
    {
        var families = AudioCppRuntime.ParseBuiltModelFamilies(BuildInfo2026_12_22)!;

        Assert.Contains(IndexTts25AudioCpp.FamilyName, families);
        Assert.Contains(HiggsTtsAudioCpp.FamilyName, families);
        Assert.Contains(FishTtsAudioCpp.FamilyName, families);
        Assert.Contains(FireRedTts3AudioCpp.FamilyName, families);
        Assert.Contains(KugelAudioAudioCpp.FamilyName, families);
        Assert.Contains(BreezeTtsAudioCpp.FamilyName, families);
        Assert.Contains(VoxtralTtsAudioCpp.FamilyName, families);
        // Video > Generate background music and the TTS window's background music.
        Assert.Contains(AceStepAudioCpp.FamilyName, families);
        // Text to speech > Advanced > Clean voice-clone references.
        Assert.Contains(SidonAudioCpp.FamilyName, families);
    }

    [Fact]
    public void PreviousBuild_LacksVoxtral_SoItAsksForTheUpdate()
    {
        Assert.DoesNotContain(VoxtralTtsAudioCpp.FamilyName, AudioCppRuntime.ParseBuiltModelFamilies(BuildInfo2026_10_13)!);
    }

    [Fact]
    public void PreviousBuild_LacksBreeze_SoItAsksForTheUpdate()
    {
        Assert.DoesNotContain(BreezeTtsAudioCpp.FamilyName, AudioCppRuntime.ParseBuiltModelFamilies(BuildInfo2026_10_08b)!);
    }

    [Fact]
    public void PreviousBuild_LacksSidon_SoCleaningAsksForTheUpdate()
    {
        Assert.DoesNotContain(SidonAudioCpp.FamilyName, AudioCppRuntime.ParseBuiltModelFamilies(BuildInfo2026_10_04)!);
    }

    [Fact]
    public void PreviousBuild_LacksKugelAudio_SoItAsksForTheUpdate()
    {
        Assert.DoesNotContain(KugelAudioAudioCpp.FamilyName, AudioCppRuntime.ParseBuiltModelFamilies(BuildInfo2026_09_17b)!);
    }

    [Fact]
    public void PreviousBuild_LacksAceStep_SoMusicAsksForTheUpdate()
    {
        Assert.DoesNotContain(AceStepAudioCpp.FamilyName, AudioCppRuntime.ParseBuiltModelFamilies(BuildInfo2026_09_17)!);
    }

    // The build dates on either side of the fix are the 2026-11-15 and 2026-11-21 releases.
    [Theory]
    [InlineData("2026-10-04T07:55:04Z by Build audio.cpp IndexTTS release archives", true)]
    [InlineData("2026-11-15T07:09:26Z by Build audio.cpp IndexTTS release archives", true)]
    [InlineData("2026-11-21T23:36:53Z by Build audio.cpp IndexTTS release archives", false)]
    [InlineData("2026-12-22T04:07:50Z", false)]
    [InlineData("yesterday", false)]
    [InlineData("", false)]
    public void HasSpeakerEncoderReuseBug_GoesByTheBuildDate(string built, bool expected)
    {
        Assert.Equal(expected, AudioCppRuntime.HasSpeakerEncoderReuseBug($"backend     : metal (arm64)\r\nbuilt       : {built}\r\nlicense : x\r\n"));
    }

    [Fact]
    public void HasSpeakerEncoderReuseBug_NoBuiltLine_IsTrusted()
    {
        Assert.False(AudioCppRuntime.HasSpeakerEncoderReuseBug(BuildInfo2026_10_04));
    }

    /// <summary>
    /// With the bug, FireRedTTS3 ran on for minutes when two voices in a row had about the same
    /// length; mem_saver is what keeps it from reusing the broken speaker encoder graph.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FireRedTts3Config_RebuildsTheSpeakerEncoderOnlyOnBuildsWithTheBug(bool hasBug)
    {
        var json = JsonSerializer.Serialize(FireRedTts3AudioCpp.BuildServerConfig(1234, "metal", "/models/f.gguf", hasBug));
        using var document = JsonDocument.Parse(json);
        var model = document.RootElement.GetProperty("models")[0];

        Assert.Equal("/models/f.gguf", model.GetProperty("path").GetString());
        Assert.Equal(hasBug, model.TryGetProperty("session_options", out var options));
        if (hasBug)
        {
            Assert.Equal("true", options.GetProperty("fireredtts3.mem_saver").GetString());
        }
    }

    /// <summary>
    /// With the bug, IndexTTS 2.5 spoke from a garbage speaker embedding when two references in a
    /// row had the same length.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IndexTts25Config_ReleasesTheSpeakerEncoderOnlyOnBuildsWithTheBug(bool hasBug)
    {
        var json = JsonSerializer.Serialize(IndexTts25AudioCpp.BuildServerConfig(1234, "metal", "/models/i.gguf", hasBug));
        using var document = JsonDocument.Parse(json);
        var model = document.RootElement.GetProperty("models")[0];

        Assert.Equal("/models/i.gguf", model.GetProperty("path").GetString());
        Assert.Equal(hasBug, model.TryGetProperty("session_options", out var options));
        if (hasBug)
        {
            Assert.Equal("true", options.GetProperty("index_tts2.mem_saver").GetString());
        }
    }
}
