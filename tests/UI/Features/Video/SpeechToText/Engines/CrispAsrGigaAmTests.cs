using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

namespace UITests.Features.Video.SpeechToText.Engines;

/// <summary>
/// GigaAM-Multilingual-v2 (21 languages) and GigaAM-v4 (Russian + English) share the gigaam
/// backend. Only the punctuating "e2e" heads are listed, and v4 must never be handed a language
/// code other than "ru" or "auto": crispasr 0.8.56 aborts the run for anything else.
/// </summary>
public class CrispAsrGigaAmTests
{
    [Fact]
    public void Languages_AreTheMultilingualV2SetPlusAuto()
    {
        var engine = new CrispAsrGigaAm();

        Assert.Equal("auto", engine.Languages[0].Code);
        Assert.Equal(22, engine.Languages.Count);
        Assert.Contains(engine.Languages, l => l.Code == "ru");
        Assert.Contains(engine.Languages, l => l.Code == "de");
        Assert.Equal("auto", engine.DefaultLanguage);
    }

    [Fact]
    public void Models_ListMultilingualFirstAndOnlyPunctuatingHeads()
    {
        var engine = new CrispAsrGigaAm();

        Assert.Equal("gigaam-multilingual-v2-e2e-rnnt-q8_0.gguf", engine.Models[0].Name);
        Assert.All(engine.Models, m => Assert.Contains("-e2e-", m.Name));
        Assert.DoesNotContain(engine.Models, m => m.Name.StartsWith("gigaam-v3-"));
    }

    [Fact]
    public void Models_PointAtTheirOwnRepo()
    {
        foreach (var model in new CrispAsrGigaAm().Models)
        {
            var repo = model.Name.StartsWith("gigaam-v4-") ? "gigaam-v4-GGUF" : "gigaam-multilingual-v2-GGUF";
            var url = Assert.Single(model.Urls);
            Assert.Equal($"https://huggingface.co/cstr/{repo}/resolve/main/{model.Name}", url);
        }
    }

    [Theory]
    [InlineData("gigaam-v4-e2e-rnnt-q8_0.gguf", "ru", "ru")]
    [InlineData("gigaam-v4-e2e-rnnt-q8_0.gguf", "en", "auto")]
    [InlineData("gigaam-v4-e2e-ctc-q8_0.gguf", "de", "auto")]
    [InlineData("gigaam-v4-e2e-rnnt-q8_0.gguf", "auto", "auto")]
    [InlineData("gigaam-multilingual-v2-e2e-rnnt-q8_0.gguf", "de", "de")]
    [InlineData("gigaam-multilingual-v2-e2e-rnnt-q8_0.gguf", "en", "en")]
    public void GetLanguageCode_KeepsV4ToRussianOrAuto(string model, string selected, string expected)
    {
        Assert.Equal(expected, CrispAsrGigaAm.GetLanguageCode(model, selected));
    }

    [Fact]
    public void MinimumCrispAsrVersion_Is0856()
    {
        var engine = new CrispAsrGigaAm();

        Assert.All(engine.Models, m => Assert.Equal(new Version(0, 8, 56), engine.GetMinimumCrispAsrVersion(m)));
    }

    [Fact]
    public void Backend_IsRegisteredWithTheCrispAsrEngine()
    {
        var engine = new CrispAsrEngine();

        Assert.True(engine.TrySelectBackendChoice(WhisperChoice.CrispAsrGigaAm));
        Assert.Equal("gigaam", engine.BackendName);
    }

    /// <summary>
    /// The help asset name is derived from <c>Name</c> with spaces removed, so a rename that
    /// isn't mirrored in Assets/SpeechToText silently drops the backend header.
    /// </summary>
    [AvaloniaFact]
    public async Task GetHelpText_IncludesTheGigaAmHeader()
    {
        var engine = new CrispAsrGigaAm();

        var helpText = await engine.GetHelpText();

        Assert.Contains("GigaAM (ai-sage)", helpText);
    }
}
