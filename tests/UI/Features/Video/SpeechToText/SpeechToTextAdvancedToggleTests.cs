using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

namespace UITests.Features.Video.SpeechToText;

/// <summary>
/// The buttons in the advanced speech-to-text window are toggles that read their own state
/// back out of the parameter text. What each one reads has to be exactly the switches it
/// sets: a parameter that merely looks similar - a maximum length from the "Standard" preset,
/// a fuller JSON file, word timestamps - must leave the button off, or the next press removes
/// something instead of switching the button's own setting on.
/// </summary>
public class SpeechToTextAdvancedToggleTests
{
    private static SpeechToTextAdvancedViewModel MakeViewModel(string parameters)
    {
        var vm = new SpeechToTextAdvancedViewModel { Parameters = parameters };
        return vm;
    }

    [Fact]
    public void CrispAsrStandardLeavesHighlightWordOff()
    {
        var vm = MakeViewModel(string.Empty);

        vm.StandardCrispAsrCommand.Execute(null);

        Assert.Equal("--max-len 50 --split-on-punct", vm.Parameters);
        Assert.False(vm.IsHighlightWordsCrispAsrActive);
    }

    /// <summary>One press after "Standard" switches highlighting on - it used to take two.</summary>
    [Fact]
    public void CrispAsrHighlightWordFollowsStandardInOnePress()
    {
        var vm = MakeViewModel(string.Empty);
        vm.StandardCrispAsrCommand.Execute(null);

        vm.EnableHighlightWordsCrispAsrCommand.Execute(null);

        Assert.Equal("-ml 1 -sow", vm.Parameters);
        Assert.True(vm.IsHighlightWordsCrispAsrActive);
    }

    [Fact]
    public void CrispAsrHighlightWordComesOffAgain()
    {
        var vm = MakeViewModel("--vad -ml 1 -sow");

        Assert.True(vm.IsHighlightWordsCrispAsrActive);
        vm.EnableHighlightWordsCrispAsrCommand.Execute(null);

        Assert.Equal("--vad", vm.Parameters);
        Assert.False(vm.IsHighlightWordsCrispAsrActive);
    }

    /// <summary>A maximum length that is not one word is a length, not highlighting.</summary>
    [Theory]
    [InlineData("--max-len 50")]
    [InlineData("-ml 50 -sow")]
    [InlineData("-ml 1")]
    [InlineData("-sow")]
    public void CrispAsrHighlightWordNeedsBothSwitches(string parameters)
    {
        Assert.False(MakeViewModel(parameters).IsHighlightWordsCrispAsrActive);
    }

    /// <summary>"Single words" (#17518): one word per cue, and it switches "Highlight word" off.</summary>
    [Fact]
    public void CrispAsrSingleWordsReplacesHighlightWord()
    {
        var vm = MakeViewModel("--vad -ml 1 -sow");

        vm.EnableSingleWordsCrispAsrCommand.Execute(null);

        Assert.Equal("--vad -ml 1 -sow --se-single-words", vm.Parameters);
        Assert.True(vm.IsSingleWordsCrispAsrActive);
        Assert.False(vm.IsHighlightWordsCrispAsrActive);

        vm.EnableHighlightWordsCrispAsrCommand.Execute(null);

        Assert.Equal("--vad -ml 1 -sow", vm.Parameters);
        Assert.True(vm.IsHighlightWordsCrispAsrActive);
        Assert.False(vm.IsSingleWordsCrispAsrActive);
    }

    [Fact]
    public void CrispAsrSingleWordsComesOffAgain()
    {
        var vm = MakeViewModel("--max-len 50 --split-on-punct");

        vm.EnableSingleWordsCrispAsrCommand.Execute(null);
        Assert.Equal("-ml 1 -sow --se-single-words", vm.Parameters);

        vm.EnableSingleWordsCrispAsrCommand.Execute(null);
        Assert.Equal(string.Empty, vm.Parameters);
        Assert.False(vm.IsSingleWordsCrispAsrActive);
    }

    [Fact]
    public void WhisperCppWordLevelNeedsTheWordOutput()
    {
        Assert.False(MakeViewModel("-ojf").IsWordLevelCppActive);
        Assert.True(MakeViewModel("-owts -ojf").IsWordLevelCppActive);
    }

    [Fact]
    public void WhisperCppWordLevelKeepsWhatIsAlreadyThere()
    {
        var vm = MakeViewModel("-t 8");

        vm.EnableWordLevelCppCommand.Execute(null);
        Assert.Equal("-t 8 -owts -ojf", vm.Parameters);
        Assert.True(vm.IsWordLevelCppActive);

        vm.EnableWordLevelCppCommand.Execute(null);
        Assert.Equal("-t 8", vm.Parameters);
        Assert.False(vm.IsWordLevelCppActive);
    }

    [Theory]
    [InlineData("--word_timestamps True")]
    [InlineData("--highlight_words False")]
    public void CTranslate2HighlightWordNeedsHighlightingItself(string parameters)
    {
        Assert.False(MakeViewModel(parameters).IsHighlightWordsCTranslate2Active);
    }

    /// <summary>A switch set to False is the switch off, and a model path alone does nothing.</summary>
    [Theory]
    [InlineData("--vad_filter False")]
    [InlineData("--vad_filter 0")]
    public void CTranslate2VadOffValuesLeaveTheButtonOff(string parameters)
    {
        Assert.False(MakeViewModel(parameters).IsVadCTranslate2Active);
    }

    [Fact]
    public void VadNeedsTheVadSwitchNotJustAModelPath()
    {
        Assert.False(MakeViewModel("--vad-model \"x.bin\"").IsVadCppActive);
        Assert.False(MakeViewModel("-vm x.bin").IsVadCppActive);
        Assert.True(MakeViewModel("--vad").IsVadCppActive);
        Assert.True(MakeViewModel("--vad --vad-model \"x.bin\"").IsVadCrispAsrActive);
    }

    /// <summary>Switching VAD off also clears the short-form model path both backends accept.</summary>
    [Fact]
    public void CrispAsrVadOffClearsShortFormModelPath()
    {
        var vm = MakeViewModel("-vm x.bin --vad -t 8");

        Assert.True(vm.IsVadCrispAsrActive);
        vm.EnableVadCrispAsrCommand.Execute(null);

        Assert.Equal("-t 8", vm.Parameters);
        Assert.False(vm.IsVadCrispAsrActive);
    }

    [Fact]
    public void ExplicitlyEnablingVadFromOffNeverUsesOffAsAModel()
    {
        var vm = MakeViewModel(string.Empty);
        vm.SelectedEngine = new CrispAsrCohere();
        vm.VadChoice = CrispAsrVadModel.Off;
        vm.EnableVadCrispAsrCommand.Execute(null);

        Assert.True(vm.IsVadCrispAsrActive);
        Assert.DoesNotContain("--vad-model off", vm.Parameters);
    }

    /// <summary>The Crisp ASR VAD button puts in the VAD chosen in the main window (#15563).</summary>
    [Fact]
    public void CrispAsrVadUsesTheChosenVad()
    {
        var vm = MakeViewModel("-t 8");
        vm.SelectedEngine = new CrispAsrParakeet();
        vm.VadChoice = CrispAsrVadModel.WebRtc;

        vm.EnableVadCrispAsrCommand.Execute(null);

        Assert.Equal("-t 8 --vad --vad-model webrtc", vm.Parameters);
        Assert.True(vm.IsVadCrispAsrActive);
    }

    /// <summary>
    /// FireRedVAD goes in by its download path even before it is downloaded - a bare name made
    /// the run skip the download prompt.
    /// </summary>
    [Fact]
    public void CrispAsrVadFireRedUsesTheDownloadPath()
    {
        var engine = new CrispAsrParakeet();
        var vm = MakeViewModel(string.Empty);
        vm.SelectedEngine = engine;
        vm.VadChoice = CrispAsrVadModel.FireRed;

        vm.EnableVadCrispAsrCommand.Execute(null);

        var path = engine.GetModelForCmdLine(CrispAsrVadModel.Get(CrispAsrVadModel.FireRed).FileName!);
        Assert.Equal(CrispAsrVadModel.BuildArguments(path), vm.Parameters);
    }

    /// <summary>The highlight press turns a switched-off VAD filter into a switched-on one, once.</summary>
    [Fact]
    public void CTranslate2HighlightWordReplacesAnOffVadFilter()
    {
        var vm = MakeViewModel("--vad_filter False");

        vm.WhisperCTranslate2HighLightWordCommand.Execute(null);

        Assert.Equal("--vad_filter True --highlight_words True --word_timestamps True", vm.Parameters);
        Assert.True(vm.IsVadCTranslate2Active);
    }

    [Fact]
    public void CTranslate2HighlightWordLeavesTheVadFilterOnWhenSwitchedOff()
    {
        var vm = MakeViewModel(string.Empty);

        vm.WhisperCTranslate2HighLightWordCommand.Execute(null);
        Assert.Equal("--vad_filter True --highlight_words True --word_timestamps True", vm.Parameters);
        Assert.True(vm.IsHighlightWordsCTranslate2Active);

        vm.WhisperCTranslate2HighLightWordCommand.Execute(null);
        Assert.Equal("--vad_filter True", vm.Parameters);
        Assert.False(vm.IsHighlightWordsCTranslate2Active);
        Assert.True(vm.IsVadCTranslate2Active);
    }
}
