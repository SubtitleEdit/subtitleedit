using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Video.SpeechToText.OpenAiCompatible;

public class OpenAiSttModelRetirementTests
{
    private const string OpenAiUrl = "https://api.openai.com/v1/audio/transcriptions";
    private static readonly DateTime BeforeShutdown = new(2027, 2, 25);
    private static readonly DateTime ShutdownDay = new(2027, 2, 26);

    [Theory]
    [InlineData("whisper-1")]
    [InlineData("gpt-4o-transcribe")]
    [InlineData("gpt-4o-mini-transcribe")]
    [InlineData("gpt-4o-mini-transcribe-2025-12-15")]
    [InlineData("gpt-4o-transcribe-diarize")]
    [InlineData("WHISPER-1")]
    [InlineData(" whisper-1 ")]
    public void GetReplacement_RetiredModelOnOpenAiFromShutdownDay_IsGptTranscribe(string model)
    {
        Assert.Equal("gpt-transcribe", OpenAiSttModelRetirement.GetReplacement(OpenAiUrl, model, ShutdownDay));
        Assert.Equal("gpt-transcribe", OpenAiSttModelRetirement.GetReplacement(OpenAiUrl, model, new DateTime(2027, 6, 1)));
    }

    [Theory]
    [InlineData("whisper-1")]
    [InlineData("gpt-4o-transcribe")]
    [InlineData("gpt-4o-transcribe-diarize")]
    public void GetReplacement_BeforeShutdown_KeepsModel(string model)
    {
        // whisper-1 still works until then and is the only OpenAI model with segment timestamps.
        Assert.Null(OpenAiSttModelRetirement.GetReplacement(OpenAiUrl, model, BeforeShutdown));
    }

    [Fact]
    public void GetReplacement_EarlierRetiredSnapshot_UsesItsOwnDate()
    {
        const string model = "gpt-4o-mini-transcribe-2025-03-20";
        Assert.Null(OpenAiSttModelRetirement.GetReplacement(OpenAiUrl, model, new DateTime(2027, 1, 19)));
        Assert.Equal("gpt-transcribe", OpenAiSttModelRetirement.GetReplacement(OpenAiUrl, model, new DateTime(2027, 1, 20)));
    }

    [Theory]
    [InlineData("http://localhost:8000/v1/audio/transcriptions")]
    [InlineData("http://127.0.0.1:8080/v1/audio/transcriptions")]
    [InlineData("https://api.x.ai/v1/stt")]
    [InlineData("https://api.groq.com/openai/v1/audio/transcriptions")]
    [InlineData("https://myproxy.example.com/api.openai.com/v1/audio/transcriptions")]
    [InlineData("https://api.openai.com.evil.example/v1/audio/transcriptions")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("not a url")]
    public void GetReplacement_OtherEndpoint_LeavesWhisper1Alone(string? url)
    {
        // Local Whisper servers and other providers keep accepting "whisper-1" after OpenAI's shutdown.
        Assert.Null(OpenAiSttModelRetirement.GetReplacement(url, "whisper-1", ShutdownDay));
    }

    [Theory]
    [InlineData("gpt-transcribe")]
    [InlineData("my-custom-model")]
    [InlineData("")]
    [InlineData(null)]
    public void GetReplacement_NotRetiredModel_ReturnsNull(string? model)
    {
        Assert.Null(OpenAiSttModelRetirement.GetReplacement(OpenAiUrl, model, ShutdownDay));
    }

    [Fact]
    public void GetReplacement_OpenAiHostIsCaseInsensitive()
    {
        Assert.Equal("gpt-transcribe", OpenAiSttModelRetirement.GetReplacement("HTTPS://API.OpenAI.com/v1/audio/transcriptions", "whisper-1", ShutdownDay));
    }

    [Fact]
    public void Migrate_OpenAiWhisper1AfterShutdown_UpdatesSettingsOnce()
    {
        var tools = new SeTools { OpenAiCompatibleSttUrl = OpenAiUrl, OpenAiCompatibleSttModel = "whisper-1" };

        Assert.True(OpenAiSttModelRetirement.Migrate(tools, ShutdownDay));
        Assert.Equal("gpt-transcribe", tools.OpenAiCompatibleSttModel);

        Assert.False(OpenAiSttModelRetirement.Migrate(tools, ShutdownDay));
        Assert.Equal("gpt-transcribe", tools.OpenAiCompatibleSttModel);
    }

    [Fact]
    public void Migrate_DefaultLocalSettings_Untouched()
    {
        var tools = new SeTools();

        Assert.False(OpenAiSttModelRetirement.Migrate(tools, ShutdownDay));
        Assert.Equal("whisper-1", tools.OpenAiCompatibleSttModel);
    }

    [Fact]
    public void Migrate_BeforeShutdown_Untouched()
    {
        var tools = new SeTools { OpenAiCompatibleSttUrl = OpenAiUrl, OpenAiCompatibleSttModel = "whisper-1" };

        Assert.False(OpenAiSttModelRetirement.Migrate(tools, BeforeShutdown));
        Assert.Equal("whisper-1", tools.OpenAiCompatibleSttModel);
    }
}
