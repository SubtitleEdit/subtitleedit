using Nikse.SubtitleEdit.UiLogic.Ocr;
using System.Collections.Generic;
using System.Linq;
using System;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SeOcr
{
    public string Engine { get; set; }
    public string NOcrDatabase { get; set; }

    /// <summary>
    /// Selected binary image-compare database. Was never persisted, so the picker reverted
    /// to the alphabetically first database and trained characters went into the wrong one.
    /// </summary>
    public string BinaryOcrDatabase { get; set; }
    public string NOcrBinaryOcrFallbackDatabase { get; set; }
    public string BinaryOcrNOcrFallbackDatabase { get; set; }
    public int NOcrMaxWrongPixels { get; set; }
    public int NOcrPixelsAreSpace { get; set; }
    public bool NOcrDrawUnknownText { get; set; }
    public int BinaryOcrPixelsAreSpace { get; set; }
    public double BinaryOcrMaxErrorPercent { get; set; }
    public List<string> OllamaModels { get; set; }
    public string OllamaModel { get; set; }
    public string OllamaUrl { get; set; }
    public string OllamaLanguage { get; set; }
    public int OllamaOcrTimeoutMinutes { get; set; }
    public SeOpenAiCompatibleOcr OpenAiCompatible { get; set; } = new();
    public string LlamaCppUrl { get; set; }

    /// <summary>
    /// When true, OCR posts to the user's own llama-server at <see cref="LlamaCppUrl"/> instead of
    /// downloading and starting the bundled one (#15854).
    /// </summary>
    public bool LlamaCppUseRemoteServer { get; set; }
    public string LlamaCppOcrModel { get; set; }
    public string LlamaCppOcrPrompt { get; set; }
    public int LlamaCppOcrTimeoutMinutes { get; set; }
    public string CrispEmbedBackend { get; set; }
    public string CrispEmbedModel { get; set; }
    public int CrispEmbedOcrTimeoutMinutes { get; set; }
    public string GoogleVisionApiKey { get; set; }
    public string GoogleVisionLanguage { get; set; }

    /// <summary>
    /// Apple Vision's chosen recognition language, as the BCP-47 tag the framework uses
    /// ("en-US", "pt-BR"). macOS only.
    /// </summary>
    public string AppleVisionLanguage { get; set; }
    [Obsolete("Use Se.Settings.Providers.MistralApiKey - kept only so old settings files can be migrated.")]
    public string MistralApiKey { get; set; } = string.Empty;
    public bool IsNewLetterItalic { get; set; }
    public bool SubmitOnFirstLetter { get; set; }
    public bool PromptForBlankOcrText { get; set; }
    public int NOcrNoOfLinesToAutoDraw { get; set; }
    public int NOcrZoomFactor { get; set; }
    public string NOcrLineAlgorithm { get; set; }

    /// <summary>
    /// Slant, as a fraction of glyph height, used to straighten italic letters before matching
    /// them again when they match nothing upright. 0 disables the retry.
    /// </summary>
    public double ItalicFactor { get; set; }
    public string PaddleOcrMode { get; set; }
    public string PaddleOcrLastLanguage { get; set; }
    public string TesseractLastLanguage { get; set; }
    public int TesseractEngineMode { get; set; }
    public string GoogleVisionOcrLastLanguage { get; set; }
    public string GoogleLensOcrLastLanguage { get; set; }
    public bool DoTryToGuessUnknownWords { get; set; }
    public bool DoPromptForUnknownWords { get; set; }
    public bool DoAutoBreak { get; set; }
    public bool CaptureAssaPosition { get; set; }
    public bool DoFixOcrErrors { get; set; }
    public bool UseBuiltInOcrReplaceList { get; set; }
    public bool UseUserOcrReplaceList { get; set; }
    public string LastLanguageDictionaryFile { get; set; }

    /// <summary>
    /// The dictionary last used for each language (two-letter code -> dictionary file name
    /// without path), so picking "en_US" once is not undone by the next switch to English.
    /// </summary>
    public Dictionary<string, string> LastDictionaryFilePerLanguage { get; set; } = new();
    public decimal TextBoxFontSize { get; set; }
    public bool TextBoxFontBold { get; set; }
    public string TextBoxFontName { get; set; }

    /// <summary>
    /// Version 1 (#10668): before June 2026 the OCR window saved its text box font on every
    /// close, and that font was the alphabetically first system font - on a Windows machine with
    /// Hebrew fonts that drew Latin OCR text as Hebrew letters. Since then a non-empty
    /// <see cref="TextBoxFontName"/> means "picked via Set font...", so the stale value kept
    /// overriding the appearance font. Left null (not set in the constructor) so a settings file
    /// without it is migrated.
    /// </summary>
    public int? TextBoxFontMigrationVersion { get; set; }

    internal const int CurrentTextBoxFontMigrationVersion = 1;

    /// <summary>
    /// Clears <see cref="TextBoxFontName"/> once when it is the old automatic value (the first
    /// system font); a font the user picked stays.
    /// </summary>
    public static void MigrateTextBoxFont(SeOcr ocr, string? firstSystemFont)
    {
        if (ocr.TextBoxFontMigrationVersion.GetValueOrDefault() >= CurrentTextBoxFontMigrationVersion)
        {
            return;
        }

        if (!string.IsNullOrEmpty(ocr.TextBoxFontName) &&
            !string.IsNullOrEmpty(firstSystemFont) &&
            string.Equals(ocr.TextBoxFontName, firstSystemFont, StringComparison.OrdinalIgnoreCase))
        {
            ocr.TextBoxFontName = string.Empty;
        }

        ocr.TextBoxFontMigrationVersion = CurrentTextBoxFontMigrationVersion;
    }
    public bool UseWordSplitList { get; set; }

    /// <summary>
    /// Image pre-processing (OCR window "Pre-processing" dialog). Was never persisted, so
    /// e.g. "One color" + darkness threshold had to be set again every time OCR was opened.
    /// </summary>
    public bool PreProcessingCropTransparentColors { get; set; }
    public bool PreProcessingInverseColors { get; set; }
    public bool PreProcessingBinarize { get; set; }
    public bool PreProcessingRemoveBorders { get; set; }
    public int PreProcessingBorderSize { get; set; }
    public bool PreProcessingToOneColor { get; set; }
    public int PreProcessingOneColorDarknessThreshold { get; set; }
    public string NOcrTrainFonts { get; set; }
    public string NOcrTrainMergedLetters { get; set; }
    public string NOcrTrainFontSizes { get; set; }
    public string NOcrTrainBaseDatabase { get; set; }
    public int NOcrTrainSegmentCount { get; set; }
    public bool NOcrTrainBold { get; set; }
    public bool NOcrTrainItalic { get; set; }
    public bool VobSubUseCustomColors { get; set; }
    public string VobSubColorBackground { get; set; }
    public string VobSubColorPattern { get; set; }
    public string VobSubColorEmphasis1 { get; set; }
    public string VobSubColorEmphasis2 { get; set; }

    public SeOcr()
    {
        // macOS gets Apple Vision out of the box: it is the only engine there that works with no
        // download, no runtime and no key, so a fresh install can OCR immediately. Everywhere
        // else nOCR stays the default. This is the default for NEW settings only - a saved
        // engine is the user's choice and is never overwritten.
        Engine = System.OperatingSystem.IsMacOS()
            ? Features.Ocr.Engines.AppleVisionOcr.StaticName
            : "nOCR";
        DoFixOcrErrors = true;
        UseBuiltInOcrReplaceList = true;
        UseUserOcrReplaceList = true;
        DoTryToGuessUnknownWords = true;
        DoAutoBreak = true;

        NOcrDatabase = "Latin";
        BinaryOcrDatabase = "Latin";
        NOcrBinaryOcrFallbackDatabase = string.Empty;
        BinaryOcrNOcrFallbackDatabase = string.Empty;
        NOcrMaxWrongPixels = 25;
        NOcrPixelsAreSpace = 0; // auto, see NOcrSpaceDetector
        NOcrDrawUnknownText = true;
        NOcrNoOfLinesToAutoDraw = 60;
        NOcrZoomFactor = 4;
        NOcrLineAlgorithm = "Random";
        ItalicFactor = 0.2; // SE 4's default

        BinaryOcrPixelsAreSpace = 12;
        BinaryOcrMaxErrorPercent = 7.5;

        OllamaModels = ["glm-ocr"];
        OllamaLanguage = "English";
        OllamaModel = OllamaModels.First();
        OllamaUrl = "http://localhost:11434/api/chat";
        OllamaOcrTimeoutMinutes = 5;

        LlamaCppUrl = "http://127.0.0.1:8080/v1/chat/completions";
        LlamaCppOcrModel = string.Empty;
        LlamaCppOcrPrompt = SeOcrDefaults.LlamaCppOcrPrompt;
        LlamaCppOcrTimeoutMinutes = 5;

        CrispEmbedBackend = "GLM-OCR";
        CrispEmbedModel = "glm-ocr-q8_0.gguf"; // the CrispEmbed registry's default GLM-OCR quant
        CrispEmbedOcrTimeoutMinutes = 5;

        GoogleVisionApiKey = string.Empty;
        GoogleVisionLanguage = "en";
        AppleVisionLanguage = "en-US";

        PaddleOcrMode = "mobile";
        PaddleOcrLastLanguage = "en";
        TesseractLastLanguage = "eng";
        TesseractEngineMode = 3; // Default, based on what is available (tesseract --oem)

        GoogleVisionOcrLastLanguage = "en";
        GoogleLensOcrLastLanguage = "en";

        
        LastLanguageDictionaryFile = string.Empty;

        TextBoxFontSize = 14;
        TextBoxFontName = string.Empty;

        UseWordSplitList = false;

        PreProcessingBorderSize = 2;
        PreProcessingOneColorDarknessThreshold = 128;

        CaptureAssaPosition = false;

        PromptForBlankOcrText = true;

        NOcrTrainFonts = string.Empty;
        NOcrTrainMergedLetters = string.Empty;
        NOcrTrainFontSizes = "30, 40";
        NOcrTrainBaseDatabase = "Latin";
        NOcrTrainSegmentCount = 100;

        VobSubUseCustomColors = false;
        VobSubColorBackground = "#00000000";
        VobSubColorPattern = "#FF000000";
        VobSubColorEmphasis1 = "#FFFFFFFF";
        VobSubColorEmphasis2 = "#FF000000";
    }
}