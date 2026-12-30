using Nikse.SubtitleEdit.Features.Video.SpeechToText;

namespace UITests.Features.Video.SpeechToText;

public class ValidateParametersAgainstHelpTests
{
    [Fact]
    public void AllCapsAndChoicePlaceholdersAcceptValues()
    {
        const string help = "  --vad_filter VAD_FILTER   Enable VAD filter\n  --highlight_words HIGHLIGHT_WORDS\n  --mode {fast,accurate}";
        var warning = SpeechToTextAdvancedViewModel.ValidateParametersAgainstHelp("--vad_filter True --highlight_words True --mode fast", help);
        Assert.Equal(string.Empty, warning);
    }

    [Fact]
    public void BracketDefaultBooleanIsTreatedAsSwitch()
    {
        const string help = "  --split-on-punct [false] split subtitle lines at punctuation";
        var warning = SpeechToTextAdvancedViewModel.ValidateParametersAgainstHelp("--split-on-punct true", help);
        Assert.Contains("--split-on-punct", warning);
    }

    [Fact]
    public void SingleWordsInternalSwitchIsAllowed()
    {
        const string help = "  --split-on-word [false] split on word boundaries";
        var warning = SpeechToTextAdvancedViewModel.ValidateParametersAgainstHelp("--se-single-words", help);
        Assert.Equal(string.Empty, warning);
    }
}
