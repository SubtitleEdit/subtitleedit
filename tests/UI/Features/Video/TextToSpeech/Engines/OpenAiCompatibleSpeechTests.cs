using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Logic.Config;
using System.Text.Json;

namespace UITests.Features.Video.TextToSpeech.Engines;

public class OpenAiCompatibleSpeechTests
{
    [Fact]
    public void RequestBodyHasTheOpenAiShape()
    {
        var s = Se.Settings.Video.TextToSpeech;
        var (savedSpeed, savedInstructions) = (s.OpenAiCompatibleSpeed, s.OpenAiCompatibleInstructions);
        try
        {
            s.OpenAiCompatibleSpeed = 1.0;
            s.OpenAiCompatibleInstructions = string.Empty;

            using var doc = JsonDocument.Parse(OpenAiCompatibleSpeech.BuildRequestJson("Say \"hi\"", "gpt-4o-mini-tts", "alloy"));
            var root = doc.RootElement;
            Assert.Equal("gpt-4o-mini-tts", root.GetProperty("model").GetString());
            Assert.Equal("Say \"hi\"", root.GetProperty("input").GetString());
            Assert.Equal("alloy", root.GetProperty("voice").GetString());
            Assert.Equal("mp3", root.GetProperty("response_format").GetString());

            // Defaults are left out - not every compatible server knows these fields.
            Assert.False(root.TryGetProperty("speed", out _));
            Assert.False(root.TryGetProperty("instructions", out _));
        }
        finally
        {
            (s.OpenAiCompatibleSpeed, s.OpenAiCompatibleInstructions) = (savedSpeed, savedInstructions);
        }
    }

    [Fact]
    public void InstructionsAreNotSentToTts1()
    {
        var s = Se.Settings.Video.TextToSpeech;
        var (savedSpeed, savedInstructions) = (s.OpenAiCompatibleSpeed, s.OpenAiCompatibleInstructions);
        try
        {
            s.OpenAiCompatibleSpeed = 1.25;
            s.OpenAiCompatibleInstructions = "Calm and warm";

            using var mini = JsonDocument.Parse(OpenAiCompatibleSpeech.BuildRequestJson("x", "gpt-4o-mini-tts", "coral"));
            Assert.Equal("Calm and warm", mini.RootElement.GetProperty("instructions").GetString());
            Assert.Equal(1.25, mini.RootElement.GetProperty("speed").GetDouble());

            // OpenAI rejects "instructions" for tts-1 / tts-1-hd.
            using var tts1 = JsonDocument.Parse(OpenAiCompatibleSpeech.BuildRequestJson("x", "tts-1-hd", "coral"));
            Assert.False(tts1.RootElement.TryGetProperty("instructions", out _));
            Assert.Equal(1.25, tts1.RootElement.GetProperty("speed").GetDouble());
        }
        finally
        {
            (s.OpenAiCompatibleSpeed, s.OpenAiCompatibleInstructions) = (savedSpeed, savedInstructions);
        }
    }

    [Fact]
    public void ParsesTheOpenRouterModelList()
    {
        const string json = """
            {"data":[
              {"id":"x-ai/grok-voice-tts-1.0","name":"Grok Voice","supported_voices":["eve","ara"]},
              {"id":"fish-audio/s2-pro","name":"S2 Pro","supported_voices":null},
              {"name":"no id - skipped"}
            ]}
            """;

        var models = OpenAiCompatibleSpeech.ParseOpenRouterModels(json);

        Assert.Equal(["fish-audio/s2-pro", "x-ai/grok-voice-tts-1.0"], models.Select(m => m.Id));
        Assert.Empty(models[0].Voices);
        Assert.Equal(["eve", "ara"], models[1].Voices);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"error\":{\"message\":\"rate limited\"}}")]
    public void ABadModelListIsEmptyRatherThanAThrow(string json)
    {
        // RefreshVoices only overwrites the cached list when this finds models.
        Assert.Empty(OpenAiCompatibleSpeech.ParseOpenRouterModels(json));
    }

    [Fact]
    public async Task EachProviderKeepsItsOwnKeyAndModel()
    {
        var s = Se.Settings.Video.TextToSpeech;
        var saved = (s.OpenAiCompatibleProvider, s.OpenAiApiKey, Se.Settings.Providers.OpenRouterApiKey, s.OpenAiModel, s.OpenRouterTtsModel);
        try
        {
            OpenAiCompatibleSpeech.SetApiKey(OpenAiCompatibleSpeech.ProviderOpenAi, "sk-openai");
            OpenAiCompatibleSpeech.SetApiKey(OpenAiCompatibleSpeech.ProviderOpenRouter, "sk-or");
            OpenAiCompatibleSpeech.SetSavedModel(OpenAiCompatibleSpeech.ProviderOpenAi, "tts-1");

            Assert.Equal("sk-openai", OpenAiCompatibleSpeech.GetApiKey("OpenAI"));
            Assert.Equal("sk-or", OpenAiCompatibleSpeech.GetApiKey("openrouter"));
            Assert.Equal(OpenAiCompatibleSpeech.OpenRouterUrl, OpenAiCompatibleSpeech.GetUrl("OpenRouter"));

            // tts-1 doesn't know the newer voices.
            s.OpenAiCompatibleProvider = OpenAiCompatibleSpeech.ProviderOpenAi;
            var engine = new OpenAiCompatibleSpeech(null!);
            var voiceIds = (await engine.GetVoices(string.Empty))
                .Select(v => ((OpenAiCompatibleVoice)v.EngineVoice!).VoiceId)
                .ToList();
            Assert.Contains("alloy", voiceIds);
            Assert.DoesNotContain("marin", voiceIds);

            OpenAiCompatibleSpeech.SetSavedModel(OpenAiCompatibleSpeech.ProviderOpenAi, "gpt-4o-mini-tts");
            voiceIds = (await engine.GetVoices(string.Empty))
                .Select(v => ((OpenAiCompatibleVoice)v.EngineVoice!).VoiceId)
                .ToList();
            Assert.Contains("marin", voiceIds);
        }
        finally
        {
            (s.OpenAiCompatibleProvider, s.OpenAiApiKey, Se.Settings.Providers.OpenRouterApiKey, s.OpenAiModel, s.OpenRouterTtsModel) = saved;
        }
    }

    [Fact]
    public void RequestBodyCarriesTheResponseFormat()
    {
        using var doc = JsonDocument.Parse(OpenAiCompatibleSpeech.BuildRequestJson("x", "google/gemini-3.8-flash-tts", "Charon", OpenAiCompatibleSpeech.FormatPcm));
        Assert.Equal("pcm", doc.RootElement.GetProperty("response_format").GetString());
    }

    [Fact]
    public void GeminiMp3RejectionIsRecognized()
    {
        const string error = "HTTP 400 BadRequest: {\"error\":{\"message\":\"Gemini TTS only supports response_format=\\\"pcm\\\". Got \\\"mp3\\\".\",\"code\":400}}";
        Assert.True(OpenAiCompatibleSpeech.IsMp3NotSupportedError(error));
        Assert.False(OpenAiCompatibleSpeech.IsMp3NotSupportedError("HTTP 401 Unauthorized: {\"error\":{\"message\":\"No auth credentials found\"}}"));
        Assert.False(OpenAiCompatibleSpeech.IsMp3NotSupportedError(null));
    }

    [Fact]
    public void RawPcmIsWrappedInAWavHeader()
    {
        var pcm = new byte[4801]; // odd trailing byte is dropped
        var (data, extension) = OpenAiCompatibleSpeech.ToAudioFile(pcm, OpenAiCompatibleSpeech.FormatPcm, "audio/pcm");

        Assert.Equal(".wav", extension);
        Assert.Equal(44 + 4800, data.Length);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(data, 0, 4));
        Assert.Equal(24000, BitConverter.ToInt32(data, 24)); // sample rate
        Assert.Equal(1, BitConverter.ToInt16(data, 22)); // channels
        Assert.Equal(16, BitConverter.ToInt16(data, 34)); // bits per sample
        Assert.Equal(4800, BitConverter.ToInt32(data, 40)); // data size
    }

    [Fact]
    public void PcmSampleRateAndChannelsComeFromTheContentType()
    {
        var (data, _) = OpenAiCompatibleSpeech.ToAudioFile(new byte[800], OpenAiCompatibleSpeech.FormatMp3, "audio/pcm; rate=16000; channels=2");

        Assert.Equal(16000, BitConverter.ToInt32(data, 24));
        Assert.Equal(2, BitConverter.ToInt16(data, 22));
    }

    [Fact]
    public void AudioWithAContainerIsKeptAsIs()
    {
        // A server may ignore response_format - trust the bytes over what was asked for.
        var mp3 = new byte[] { (byte)'I', (byte)'D', (byte)'3', 4, 0, 0 };
        var (mp3Data, mp3Extension) = OpenAiCompatibleSpeech.ToAudioFile(mp3, OpenAiCompatibleSpeech.FormatPcm, "audio/mpeg");
        Assert.Equal(".mp3", mp3Extension);
        Assert.Same(mp3, mp3Data);

        var wav = new byte[44];
        System.Text.Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
        var (wavData, wavExtension) = OpenAiCompatibleSpeech.ToAudioFile(wav, OpenAiCompatibleSpeech.FormatPcm, "audio/wav");
        Assert.Equal(".wav", wavExtension);
        Assert.Same(wav, wavData);
    }

    [Theory]
    [InlineData(null, "auto")]
    [InlineData("", "auto")]
    [InlineData("PCM", "pcm")]
    [InlineData("mp3", "mp3")]
    [InlineData("flac", "auto")]
    public void ResponseFormatSettingIsResolved(string? saved, string expected)
    {
        Assert.Equal(expected, OpenAiCompatibleSpeech.ResolveResponseFormat(saved));
    }

    [Fact]
    public void UnknownProviderFallsBackToOpenAi()
    {
        Assert.Equal(OpenAiCompatibleSpeech.ProviderOpenAi, OpenAiCompatibleSpeech.ResolveProvider(null));
        Assert.Equal(OpenAiCompatibleSpeech.ProviderOpenAi, OpenAiCompatibleSpeech.ResolveProvider("westeurope"));
        Assert.Equal(OpenAiCompatibleSpeech.ProviderCustom, OpenAiCompatibleSpeech.ResolveProvider("custom"));
    }

    [Fact]
    public void SpeechEndpointModelsAreListedUntilTheirShutdown()
    {
        var before = OpenAiCompatibleSpeech.GetOpenAiModels(new DateTime(2027, 1, 5, 23, 0, 0, DateTimeKind.Utc));
        Assert.Contains("gpt-4o-mini-tts", before);
        Assert.Contains("gpt-realtime-2.1-mini", before);

        var after = OpenAiCompatibleSpeech.GetOpenAiModels(new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc));
        Assert.DoesNotContain("gpt-4o-mini-tts", after);
        Assert.DoesNotContain("tts-1", after);
        Assert.DoesNotContain("tts-1-hd", after);
        Assert.Equal("gpt-realtime-2.1-mini", after[0]);
    }

    [Theory]
    [InlineData("gpt-4o-mini-tts", "gpt-realtime-2.1-mini")]
    [InlineData("gpt-4o-mini-tts-2025-12-15", "gpt-realtime-2.1-mini")]
    [InlineData("tts-1-hd", "gpt-realtime-2.1-mini")]
    [InlineData("gpt-realtime-2.1", "gpt-realtime-2.1")]
    public void RetiredSavedModelMovesToRealtimeAfterShutdown(string saved, string expected)
    {
        Assert.Equal(saved, OpenAiCompatibleSpeech.MigrateRetiredOpenAiModel(saved, new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(expected, OpenAiCompatibleSpeech.MigrateRetiredOpenAiModel(saved, new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void RealtimeSessionUpdateAsksForPcmAudioInTheVoice()
    {
        using var doc = JsonDocument.Parse(OpenAiRealtimeSpeech.BuildSessionUpdateJson("cedar", "Calm"));
        var root = doc.RootElement;
        Assert.Equal("session.update", root.GetProperty("type").GetString());
        var session = root.GetProperty("session");
        Assert.Equal("realtime", session.GetProperty("type").GetString());
        Assert.Equal("audio", session.GetProperty("output_modalities")[0].GetString());
        var output = session.GetProperty("audio").GetProperty("output");
        Assert.Equal("audio/pcm", output.GetProperty("format").GetProperty("type").GetString());
        Assert.Equal(24000, output.GetProperty("format").GetProperty("rate").GetInt32());
        Assert.Equal("cedar", output.GetProperty("voice").GetString());
        Assert.EndsWith("Calm", session.GetProperty("instructions").GetString());
    }

    [Fact]
    public void RealtimeResponseIsOutOfBandWithTheText()
    {
        using var doc = JsonDocument.Parse(OpenAiRealtimeSpeech.BuildResponseCreateJson("Say \"hi\"", null));
        var response = doc.RootElement.GetProperty("response");
        Assert.Equal("response.create", doc.RootElement.GetProperty("type").GetString());
        Assert.Equal("none", response.GetProperty("conversation").GetString());
        var content = response.GetProperty("input")[0].GetProperty("content")[0];
        Assert.Equal("input_text", content.GetProperty("type").GetString());
        Assert.Equal("Say \"hi\"", content.GetProperty("text").GetString());
    }

    [Fact]
    public void RealtimeServerEventsAreParsed()
    {
        var delta = OpenAiRealtimeSpeech.ParseServerEvent("{\"type\":\"response.output_audio.delta\",\"delta\":\"AQID\"}");
        Assert.Equal(OpenAiRealtimeSpeech.EventKind.AudioDelta, delta.Kind);
        Assert.Equal(new byte[] { 1, 2, 3 }, delta.Audio);

        var done = OpenAiRealtimeSpeech.ParseServerEvent("{\"type\":\"response.done\",\"response\":{\"status\":\"completed\"}}");
        Assert.Equal(OpenAiRealtimeSpeech.EventKind.Done, done.Kind);

        var failed = OpenAiRealtimeSpeech.ParseServerEvent("{\"type\":\"response.done\",\"response\":{\"status\":\"failed\",\"status_details\":{\"type\":\"failed\"}}}");
        Assert.Equal(OpenAiRealtimeSpeech.EventKind.Error, failed.Kind);

        var error = OpenAiRealtimeSpeech.ParseServerEvent("{\"type\":\"error\",\"error\":{\"type\":\"invalid_request_error\",\"message\":\"Bad voice\"}}");
        Assert.Equal(OpenAiRealtimeSpeech.EventKind.Error, error.Kind);
        Assert.Equal("Bad voice", error.Error);

        Assert.Equal(OpenAiRealtimeSpeech.EventKind.Other, OpenAiRealtimeSpeech.ParseServerEvent("{\"type\":\"session.created\"}").Kind);
    }

    [Fact]
    public void RealtimePcmThatLooksLikeAnMp3FrameIsStillWrappedAsWav()
    {
        // -1 then silence: FF FF 00 00 matches the mp3 frame-sync check in ToAudioFile.
        var pcm = new byte[] { 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00 };
        var wav = OpenAiCompatibleSpeech.PcmToWav(pcm, 24000, 1);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(44 + pcm.Length, wav.Length);
        Assert.Equal(24000, BitConverter.ToInt32(wav, 24));
    }
}
