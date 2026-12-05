using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

namespace UITests.Features.Video.SpeechToText.Engines;

/// <summary>
/// Jais-ASR: Arabic by default (-l is only a hint, "auto" would first run an external language
/// ID for nothing), and native timestamps so SE does not offer an aligner that crispasr ignores.
/// </summary>
public class CrispAsrJaisTests
{
    [Fact]
    public void Languages_DefaultToArabic()
    {
        var engine = new CrispAsrJais();

        Assert.Equal("ar", engine.DefaultLanguage);
        Assert.Equal("auto", engine.Languages[0].Code);
        Assert.Equal("ar", engine.Languages[1].Code);
    }

    [Fact]
    public void Models_DefaultToQ4KFromTheJaisRepo()
    {
        var engine = new CrispAsrJais();

        Assert.Equal("jais-asr-q4_k.gguf", engine.Models[0].Name);
        foreach (var model in engine.Models)
        {
            var url = Assert.Single(model.Urls);
            Assert.Equal($"https://huggingface.co/cstr/jais-asr-GGUF/resolve/main/{model.Name}", url);
        }
    }

    [Fact]
    public void NeedsCrispAsr0856AndReportsNativeTimestamps()
    {
        var engine = new CrispAsrJais();

        Assert.Equal("jais-asr", engine.BackendName);
        Assert.True(engine.HasNativeTimestamps);
        Assert.All(engine.Models, m => Assert.Equal(new Version(0, 8, 56), engine.GetMinimumCrispAsrVersion(m)));
    }

    [Fact]
    public void Backend_IsRegisteredWithTheCrispAsrEngine()
    {
        var engine = new CrispAsrEngine();

        Assert.True(engine.TrySelectBackendChoice(WhisperChoice.CrispAsrJais));
        Assert.IsType<CrispAsrJais>(engine.SelectedBackend);
    }

    [AvaloniaFact]
    public async Task GetHelpText_IncludesTheJaisHeader()
    {
        var helpText = await new CrispAsrJais().GetHelpText();

        Assert.Contains("Jais-ASR", helpText);
    }
}
