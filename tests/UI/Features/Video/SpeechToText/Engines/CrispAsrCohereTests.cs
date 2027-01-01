using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

namespace UITests.Features.Video.SpeechToText.Engines;

/// <summary>
/// Cohere Transcribe 2 runs on crispasr's cohere_v2 backend (v0.8.57+). Every listed model has to
/// be a Transcribe 2 file: crispasr aborts when a GGUF gets the wrong backend, so a leftover
/// Transcribe 1 model (backend "cohere") would crash instead of transcribing.
/// </summary>
public class CrispAsrCohereTests
{
    [Fact]
    public void Models_DefaultToTranscribe2Q8AndAreAllTranscribe2()
    {
        var engine = new CrispAsrCohere();

        Assert.Equal("cohere-transcribe-2-q8_0.gguf", engine.Models[0].Name);
        Assert.All(engine.Models, m => Assert.StartsWith("cohere-transcribe-2-", m.Name));
        foreach (var model in engine.Models)
        {
            var url = Assert.Single(model.Urls);
            var repo = model.Name.StartsWith("cohere-transcribe-2-nano-") ? "cohere-transcribe-2.0-nano-GGUF" : "cohere-transcribe-2.0-GGUF";
            Assert.Equal($"https://huggingface.co/cstr/{repo}/resolve/main/{model.Name}", url);
        }
    }

    [Fact]
    public void UsesCohereV2BackendAndNeedsCrispAsr0857()
    {
        var engine = new CrispAsrCohere();

        Assert.Equal("cohere_v2", engine.BackendName);
        Assert.True(engine.HasNativeTimestamps);
        Assert.All(engine.Models, m => Assert.Equal(new Version(0, 8, 57), engine.GetMinimumCrispAsrVersion(m)));
    }

    [Fact]
    public void Backend_IsRegisteredWithTheCrispAsrEngine()
    {
        var engine = new CrispAsrEngine();

        Assert.True(engine.TrySelectBackendChoice(WhisperChoice.CrispAsrCohere));
        Assert.IsType<CrispAsrCohere>(engine.SelectedBackend);
        Assert.Equal("cohere_v2", engine.BackendName);
    }

    [AvaloniaFact]
    public async Task GetHelpText_DescribesTranscribe2Chunking()
    {
        var helpText = await new CrispAsrCohere().GetHelpText();

        Assert.Contains("Transcribe 2", helpText);
        Assert.Contains("native chunking without VAD", helpText);
        Assert.Contains("Off for 30-second chunks", helpText);
    }
}
