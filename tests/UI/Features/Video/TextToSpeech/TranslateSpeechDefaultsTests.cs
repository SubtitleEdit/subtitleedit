using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;

namespace UITests.Features.Video.TextToSpeech;

public class TranslateSpeechDefaultsTests
{
    private static readonly ITtsEngine[] Engines = { new FireRedTts3AudioCpp(), new OmniVoiceTtsCpp(), new CosyVoice3CrispAsr() };

    [Theory]
    [InlineData("de", typeof(CosyVoice3CrispAsr))]
    [InlineData("zh-CN", typeof(CosyVoice3CrispAsr))]
    [InlineData("da", typeof(OmniVoiceTtsCpp))]
    [InlineData("pt-BR", typeof(OmniVoiceTtsCpp))]
    [InlineData("", typeof(OmniVoiceTtsCpp))]
    public void PickEngine_TakesOneThatSpeaksTheLanguage(string languageCode, Type expected)
    {
        Assert.IsType(expected, TranslateSpeechDefaults.PickEngine(Engines, languageCode));
    }

    [Theory]
    [InlineData("da", "da")]
    [InlineData("pt_BR", "pt")]
    [InlineData("zh-TW", "zh")]
    [InlineData("iw", "he")] // Google's old code for Hebrew
    public void FindLanguage_KnowsTheCodesOfTranslators(string languageCode, string expected)
    {
        Assert.Equal(expected, TranslateSpeechDefaults.FindLanguage(OmniVoiceLanguages.All, languageCode)?.Code);
    }

    [Fact]
    public void FindLanguage_ByEnglishName()
    {
        var languages = new[] { new TtsLanguage("English", "English"), new TtsLanguage("German", "German") };

        Assert.Equal("German", TranslateSpeechDefaults.FindLanguage(languages, "de")?.Code);
    }

    [Theory]
    [InlineData("da")]
    [InlineData("")]
    [InlineData("not a language")]
    public void FindLanguage_IsNullWhenTheEngineLacksIt(string languageCode)
    {
        Assert.Null(TranslateSpeechDefaults.FindLanguage(CosyVoice3Languages.All, languageCode));
    }
}
