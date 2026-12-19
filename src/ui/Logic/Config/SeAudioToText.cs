using Avalonia.Media;
using WhisperChoices = Nikse.SubtitleEdit.UiLogic.AudioToText.WhisperChoice;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SeAudioToText
{
    public bool PostProcessing { get; set; } = true;

    // Must be one of the WhisperChoice constants - the engine lookup in SpeechToTextViewModel
    // matches on ISpeechToTextEngine.Choice/Name, so an unknown value selects no engine at all.
    public string WhisperChoice { get; set; } = WhisperChoices.CrispAsrCohere;

    public bool WhisperAddLanguageCodeToFileName { get; set; }

    public string? WhisperModel { get; set; } = string.Empty;

    public string WhisperLanguageCode { get; set; } = string.Empty;

    public string WhisperLocation { get; set; } = string.Empty;

    public string WhisperCtranslate2Location { get; set; } = string.Empty;

    public string WhisperXLocation { get; set; } = string.Empty;

    public string WhisperStableTsLocation { get; set; } = string.Empty;

    public string WhisperCppModelLocation { get; set; } = string.Empty;

    public string CommandLineParameterCpp { get; set; } = string.Empty;
    public string CommandLineParameterCppCuBlas { get; set; } = string.Empty;
    public string CommandLineParameterCppVulkan { get; set; } = string.Empty;
    public string CommandLineParameterConstMe { get; set; } = string.Empty;
    public string CommandLineParameterCTranslate2 { get; set; } = "--vad_filter True";
    public string CommandLineParameterWhisperX { get; set; } = string.Empty;
    public string CommandLineParameterPurfviewFasterWhisperXxl { get; set; } = "--standard";
    public string CommandLineParameterOpenAi { get; set; } = string.Empty;
    public string CommandLineParameterQwen3AsrCpp { get; set; } = string.Empty;
    public string CommandLineParameterCrispAsrCanary { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrCohere { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrFireRed { get; set; } = "--max-len 50 --split-on-punct";
    // Fun-ASR targets CJK/Korean where ~50 chars is a very long subtitle line, so default to a
    // CJK-friendlier max line length (each char is roughly a whole word/syllable).
    public string CommandLineParameterCrispAsrFunAsrNano { get; set; } = "--max-len 20 --split-on-punct";
    public string CommandLineParameterCrispAsrFunAsrMltNano { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrGigaAm { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrGlm { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrGranite { get; set; } = "--max-len 50 --split-on-punct";
    // No --max-len/--split-on-punct: Index-Echo cues are bilingual (Chinese line + translation)
    // at its own sentence boundaries, and re-splitting them by length turns the two lines into
    // separate cues with interpolated times, so SE can no longer pick out the translation.
    public string CommandLineParameterCrispAsrIndexEcho { get; set; } = string.Empty;
    public string CommandLineParameterCrispAsrJais { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrParakeet { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrQwen3 { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrOmni { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrKyutai { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrMega { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrMossDiarize { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrSenseVoice { get; set; } = "--max-len 50 --split-on-punct";
    public string CommandLineParameterCrispAsrTheWhisper { get; set; } = "--max-len 50 --split-on-punct --split-on-word";
    public string CommandLineParameterCrispAsrVoxtral { get; set; } = "--max-len 50 --split-on-punct";
    public string CrispAsrForcedAligner { get; set; } = "built-in";
    public bool CrispAsrIsolateSpeech { get; set; }
    public bool CrispAsrDetectSpeakers { get; set; }
    public string CrispAsrVad { get; set; } = "auto";
    public bool ForcedAlignerEndsFromIsolatedSpeech { get; set; }

    public bool WhisperAutoAdjustTimings { get; set; } = true;

    public bool WhisperPostProcessingAddPeriods { get; set; } = false;

    public bool WhisperPostProcessingMergeLines { get; set; } = true;

    public bool WhisperPostProcessingSplitLines { get; set; } = true;

    public bool WhisperPostProcessingFixCasing { get; set; } = false;

    public bool WhisperPostProcessingFixShortDuration { get; set; } = true;

    public bool WhisperPostProcessingRemoveNonSpeechLines { get; set; }

    public bool WhisperPostProcessingRemoveRepeatedLines { get; set; }

    public bool WhisperPostProcessingShowQualityReport { get; set; } = true;

    public bool WhisperPostProcessingChangeUnderlineToColor { get; set; }
    public string WhisperPostProcessingChangeUnderlineToColorColor { get; set; } = Colors.Red.FromColorToHex();

    /// <summary>
    /// Run "Fix common errors" with the profile below as the last post-processing step (#17520).
    /// </summary>
    public bool WhisperPostProcessingFixCommonErrors { get; set; }

    /// <summary>
    /// Name of the Fix common errors profile to use - empty means the last used FCE profile.
    /// </summary>
    public string WhisperPostProcessingFixCommonErrorsProfile { get; set; } = string.Empty;

    /// <summary>
    /// Run the saved Multiple replace rules (active categories) on the transcript (#17588).
    /// </summary>
    public bool WhisperPostProcessingMultipleReplace { get; set; }
}