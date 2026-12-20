using System.Text.Json;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.ActorVoices;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Video.TextToSpeech;

public class OpenAiCastInstructionTests
{
    [Theory]
    [InlineData("google/gemini-tts", true)]
    [InlineData("gpt-4o-mini-tts", true)]
    [InlineData("tts-1", false)]
    [InlineData("TTS-1-HD", false)]
    public void CastButtonAndEditorFollowSelectedModel(string model, bool enabled)
    {
        var row = new ActorVoiceRow
        {
            SelectedEngine = new OpenAiCompatibleSpeech(null!),
            SelectedModel = enabled ? "tts-1" : "gpt-4o-mini-tts",
            Instruction = "Speak softly",
        };
        Assert.NotEqual(enabled, row.HasAdvancedSettings);
        Assert.PropertyChanged(row, nameof(row.HasAdvancedSettings), () => row.SelectedModel = model);
        Assert.Equal(enabled, row.HasAdvancedSettings);

        var editor = new ActorVoiceRowSettingsViewModel();
        editor.Initialize(row);
        Assert.Equal(enabled, editor.IsInstructionTextVisible);
        Assert.False(editor.IsOmniVoicePickerVisible);
        Assert.Equal(row.Instruction, editor.Instruction);
    }

    [Fact]
    public void CastWithoutModelUsesSavedProviderModel()
    {
        using var scope = new SettingsScope("Video.TextToSpeech.OpenAiCompatibleProvider", "Video.TextToSpeech.OpenAiModel");
        var settings = Se.Settings.Video.TextToSpeech;
        settings.OpenAiCompatibleProvider = OpenAiCompatibleSpeech.ProviderOpenAi;
        settings.OpenAiModel = "tts-1";

        var row = new ActorVoiceRow { SelectedEngine = new OpenAiCompatibleSpeech(null!) };
        Assert.False(row.HasAdvancedSettings);
        row.SelectedModel = "gpt-4o-mini-tts";
        Assert.True(row.HasAdvancedSettings);
    }

    [Theory]
    [InlineData("Speak softly", "Speak softly")]
    [InlineData("", "Global")]
    [InlineData("   ", "Global")]
    [InlineData(null, "Global")]
    public async Task RequestUsesActorOverrideOrEngineDefault(string? instruction, string expected)
    {
        using var scope = new SettingsScope("Video.TextToSpeech.OpenAiCompatibleInstructions");
        var settings = Se.Settings.Video.TextToSpeech;
        settings.OpenAiCompatibleInstructions = "Global";

        var json = await TtsInstructionSwap.RunAsync(new OpenAiCompatibleSpeech(null!), instruction,
            () => Task.FromResult(OpenAiCompatibleSpeech.BuildRequestJson("Hello", "google/gemini-tts", "Gacrux")));

        using var request = JsonDocument.Parse(json);
        Assert.Equal(expected, request.RootElement.GetProperty("instructions").GetString());
        Assert.Equal("Global", settings.OpenAiCompatibleInstructions);
    }

    [Fact]
    public async Task FailedSynthesisKeepsOverrideLocalToRequest()
    {
        using var scope = new SettingsScope("Video.TextToSpeech.OpenAiCompatibleInstructions");
        var settings = Se.Settings.Video.TextToSpeech;
        settings.OpenAiCompatibleInstructions = "Global";

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            TtsInstructionSwap.RunAsync<string>(new OpenAiCompatibleSpeech(null!), "Speak softly", async () =>
            {
                await Task.Yield();
                Assert.Equal("Speak softly", TtsInstructionSwap.OpenAiInstructions);
                Assert.Equal("Global", settings.OpenAiCompatibleInstructions);
                throw new InvalidOperationException();
            }));

        Assert.Equal("Global", TtsInstructionSwap.OpenAiInstructions);
    }
}
