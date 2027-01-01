using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

namespace UITests.Features.Video.SpeechToText;

public class CrispAsrVadGateTests
{
    [Fact]
    public void CohereAutoLeavesChunkingToTranscribe2()
    {
        var engine = new CrispAsrCohere();
        var defaults = new Nikse.SubtitleEdit.Logic.Config.SeAudioToText();
        var option = SpeechToTextViewModel.ResolveCrispAsrVad(engine, defaults.CommandLineParameterCrispAsrCohere, false, defaults.CrispAsrVad);

        Assert.Null(option);
        Assert.Equal((string.Empty, false), CrispAsrVadModel.BuildRunArguments(option, engine));
    }

    [Fact]
    public void OffDisablesAutomaticVadWithFixedChunks()
    {
        foreach (var engine in new ICrispAsrEngine[] { new CrispAsrCohere(), new CrispAsrQwen3(), new CrispAsrMega() })
        {
            var option = SpeechToTextViewModel.ResolveCrispAsrVad(engine, null, false, "off");
            Assert.Equal(CrispAsrVadModel.Off, option?.Choice);
            Assert.Equal((" --chunk-seconds 30", false), CrispAsrVadModel.BuildRunArguments(option, engine));
        }
    }

    [Fact]
    public void HiddenIndexEchoDropdownIgnoresSavedOff()
    {
        var option = SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrIndexEcho(), null, false, CrispAsrVadModel.Off);
        Assert.Equal(CrispAsrVadModel.Silero, option?.Choice);
    }

    [Fact]
    public void CohereCanStillUseWebRtc()
    {
        var engine = new CrispAsrCohere();
        var option = SpeechToTextViewModel.ResolveCrispAsrVad(engine, null, false, CrispAsrVadModel.WebRtc);
        Assert.Equal((" --vad --vad-model webrtc", true), CrispAsrVadModel.BuildRunArguments(option, engine));
    }

    [Fact]
    public void MegaGetsVadByDefault()
    {
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrMega(), null, vadSuppressed: false));
    }

    /// <summary>Without Silero, Index-Echo falls back to fixed 60 s windows that cut sentences.</summary>
    [Fact]
    public void IndexEchoGetsVadByDefault()
    {
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrIndexEcho(), string.Empty, vadSuppressed: false));
    }

    /// <summary>Without VAD, Granite runs in fixed 30 s auto-chunks that drop words at the cuts.</summary>
    [Fact]
    public void GraniteGetsVadByDefault()
    {
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrGranite(), string.Empty, vadSuppressed: false));
    }

    /// <summary>Granite's own default parameters must not count as the user opting out.</summary>
    [Fact]
    public void GraniteDefaultParametersKeepVad()
    {
        var defaultArgs = new Nikse.SubtitleEdit.Logic.Config.SeAudioToText().CommandLineParameterCrispAsrGranite;
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrGranite(), defaultArgs, vadSuppressed: false));
    }

    /// <summary>Jais without VAD: 26.4% WER on FLEURS ar_eg against 9.0% with Silero.</summary>
    [Fact]
    public void JaisGetsVadByDefault()
    {
        var defaultArgs = new Nikse.SubtitleEdit.Logic.Config.SeAudioToText().CommandLineParameterCrispAsrJais;
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrJais(), defaultArgs, vadSuppressed: false));
    }

    /// <summary>
    /// GigaAM's fixed auto-chunks drop words at the cuts: Russian 10.5% WER without VAD, 5.9% with
    /// Silero (FLEURS, crispasr 0.8.56).
    /// </summary>
    [Fact]
    public void GigaAmGetsVadByDefault()
    {
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrGigaAm(), string.Empty, vadSuppressed: false));
    }

    /// <summary>GigaAM's own default parameters must not count as the user opting out.</summary>
    [Fact]
    public void GigaAmDefaultParametersKeepVad()
    {
        var defaultArgs = new Nikse.SubtitleEdit.Logic.Config.SeAudioToText().CommandLineParameterCrispAsrGigaAm;
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrGigaAm(), defaultArgs, vadSuppressed: false));
    }

    /// <summary>
    /// Qwen3's timing comes from the forced aligner; without VAD the pieces are so long that
    /// cues started seconds early and merged several sentences (#16800).
    /// </summary>
    [Fact]
    public void Qwen3GetsVadOnAuto()
    {
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrQwen3(), "--max-len 50 --split-on-punct", vadSuppressed: false));
    }

    [Fact]
    public void OtherBackendsAreLeftAlone()
    {
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrParakeet(), string.Empty, vadSuppressed: false));
    }

    /// <summary>The #13849 opt-out: these are the user saying "I am handling chunking".</summary>
    [Theory]
    [InlineData("--chunk-seconds 30")]
    [InlineData("-ck 30")]
    [InlineData("--vad")]
    [InlineData("--vad-model foo.bin")]
    [InlineData("-vm foo.bin")]
    [InlineData("--vad-import segments.json")]
    [InlineData("--max-len 50 --chunk-seconds 30")]
    public void UserVadOrChunkParametersSuppressOurs(string crispArgs)
    {
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrCohere(), crispArgs, vadSuppressed: false, CrispAsrVadModel.Silero));
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrMega(), crispArgs, false, CrispAsrVadModel.Off));
    }

    /// <summary>
    /// Parameters that merely contain the letters must not count - only whole flags do.
    /// </summary>
    [Theory]
    [InlineData("--max-len 50 --split-on-punct")]
    [InlineData("--invalid-vad-ish")]
    [InlineData("--vad-threshold 0.3")]
    [InlineData("--vad-min-silence-duration-ms 200")]
    public void UnrelatedParametersDoNotSuppressOurs(string crispArgs)
    {
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrCohere(), crispArgs, vadSuppressed: false, CrispAsrVadModel.Silero));
        Assert.Equal(CrispAsrVadModel.Off, SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrMega(), crispArgs, false, CrispAsrVadModel.Off)?.Choice);
    }

    /// <summary>The retry (#13911): the second attempt at an empty job leaves VAD off.</summary>
    [Fact]
    public void TheEmptyResultRetryLeavesVadOff()
    {
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrCohere(), string.Empty, vadSuppressed: true, CrispAsrVadModel.Silero));
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrMega(), "--max-len 50", vadSuppressed: true));
    }
    /// <summary>A VAD picked in the "VAD" combo box is used by every Crisp ASR backend (#15563).</summary>
    [Theory]
    [InlineData(CrispAsrVadModel.Silero)]
    [InlineData(CrispAsrVadModel.FireRed)]
    [InlineData(CrispAsrVadModel.WhisperVad)]
    [InlineData(CrispAsrVadModel.WebRtc)]
    public void AChosenVadTurnsVadOnForAnyBackend(string vadChoice)
    {
        Assert.Equal(vadChoice, SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrCohere(), null, false, vadChoice)?.Choice);
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrParakeet(), string.Empty, vadSuppressed: false, vadChoice));
    }

    [Theory]
    [InlineData(CrispAsrVadModel.Automatic)]
    [InlineData(null)]
    [InlineData("ten-vad")]
    public void AutoOrAnUnknownChoiceUsesBackendDefaults(string? vadChoice)
    {
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrParakeet(), string.Empty, vadSuppressed: false, vadChoice));
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrCohere(), string.Empty, vadSuppressed: false, vadChoice));
        Assert.NotNull(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrMega(), null, false, vadChoice));
    }

    /// <summary>The user's own parameters and the empty-result retry still win over the combo box.</summary>
    [Fact]
    public void AChosenVadStillHonoursTheOptOuts()
    {
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrParakeet(), "--chunk-seconds 30", vadSuppressed: false, CrispAsrVadModel.FireRed));
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrParakeet(), "-vm silero --vad", vadSuppressed: false, CrispAsrVadModel.FireRed));
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new CrispAsrParakeet(), string.Empty, vadSuppressed: true, CrispAsrVadModel.FireRed));
    }

    [Fact]
    public void NonCrispAsrEnginesAreLeftAlone()
    {
        Assert.Null(SpeechToTextViewModel.ResolveCrispAsrVad(new WhisperEngineCpp(), string.Empty, vadSuppressed: false, CrispAsrVadModel.FireRed));
    }
}
