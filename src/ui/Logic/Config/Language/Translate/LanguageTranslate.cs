namespace Nikse.SubtitleEdit.Logic.Config.Language.Translate;

public class LanguageTranslate
{
    public string SaveProfile { get; set; } = "Save profile";
    public string SaveProfileAs { get; set; } = "Save profile as...";
    public string RenameProfile { get; set; } = "Rename profile...";
    public string TranslateViaCopyPaste { get; set; }
    public string Provider { get; set; }
    public string OpenWebsite { get; set; }
    public string ProviderCharacterLimit { get; set; }
    public string MaxBlockSize { get; set; }
    public string LineSeparator { get; set; }
    public string BlockCopyInfo { get; set; }
    public string BlockCopyGetFromClipboard { get; set; }
    public string ReCopyTextToClipboard { get; set; }
    public string BlockXOfY { get; set; }
    public string TextInClipboardIsSameAsSourceText { get; set; }
    public string BlockCountMismatch { get; set; }
    public string RetryWithBlockSize { get; set; }
    public string AlignAnyway { get; set; }
    public string TextInClipboardIsSameAsPreviousBlock { get; set; }
    public string LineMerge { get; set; }
    public string DelayInSecondsBetweenRequests { get; set; }
    public string MaxBytesPerRequest { get; set; }
    public string RetriesOnBusyServer { get; set; }
    public string MaxSecondsBetweenRetries { get; set; }
    public string RetryingInXSeconds { get; set; }
    public string KeepMusicLinesUntranslated { get; set; }
    public string PromptText { get; set; }
    public string ResetPromptToDefault { get; set; }
    public string TranslateEachLineSeparately { get; set; }
    public string TranslationError { get; set; }
    public string TranslationFailedMessage { get; set; }
    public string TranslationFailedHint { get; set; }
    public string ShowTechnicalDetails { get; set; }
    public string HideTechnicalDetails { get; set; }
    public string TechnicalDetails { get; set; }
    public string PleaseSelectATargetLanguage { get; set; }
    public string ReadyToTranslate { get; set; }
    public string Translating { get; set; }
    public string TranslationComplete { get; set; }
    public string UnchangedTranslationsX { get; set; }
    public string UnchangedLinesHint { get; set; }
    public string SelectAllUnchangedLines { get; set; }
    public string RetryUnchangedLines { get; set; }
    public string TranslateInPlaceNoOriginal { get; set; }
    public string TranslationCancelled { get; set; }
    public string SwapLanguages { get; set; }
    public string EngineSettings { get; set; }
    public string EngineSettingsSubtitle { get; set; }
    public string CrispAsrSwitchBuildInfo { get; set; }
    public string XIsAlreadyDownloadedReDownload { get; set; }
    public string AdvancedSettingsSubtitle { get; set; }
    public string Context { get; set; }
    public string Synopsis { get; set; }
    public string SynopsisHint { get; set; }
    public string Glossary { get; set; }
    public string GlossaryHint { get; set; }
    public string ImportGlossary { get; set; }
    public string ExportGlossary { get; set; }
    public string GlossaryFiles { get; set; }
    public string GlossaryTabSeparated { get; set; }
    public string GlossaryCommaSeparated { get; set; }
    public string GlossaryText { get; set; }
    public string GlossaryTbx { get; set; }
    public string GlossaryReplaceQuestion { get; set; }
    public string GlossaryNoTermsFound { get; set; }
    public string GlossaryNothingToExport { get; set; }
    public string GlossaryXTermsImported { get; set; }
    public string GlossaryXTermsExported { get; set; }
    public string PreviousLinesAsContext { get; set; }
    public string FollowingLinesAsContext { get; set; }
    public string MaxContextCharacters { get; set; }
    public string ZeroMeansNoLimit { get; set; }
    public string WholeSubtitleAsContext { get; set; }
    public string LinesPerBatch { get; set; }
    public string KeepLineBreaks { get; set; }
    public string SamplingParameters { get; set; }
    public string MinusOneMeansDefault { get; set; }
    public string TopP { get; set; }
    public string TopK { get; set; }
    public string RepeatPenalty { get; set; }
    public string MaxTokensPerReply { get; set; }
    public string ServerContextSizeTokens { get; set; }
    public string ExtraServerParameters { get; set; }
    public string ExtraServerParametersHint { get; set; }
    public string UseOnlyExtraServerParameters { get; set; }
    public string UseOnlyExtraServerParametersHint { get; set; }
    public string ExtraRequestJson { get; set; }
    public string ExtraRequestJsonHint { get; set; }
    public string ServerRunningAtX { get; set; }
    public string CustomPromptHint { get; set; }
    public string EditTranslationHint { get; set; }
    public string PostProcessDictionary { get; set; }
    public string PostProcessDictionaryHint { get; set; }
    public string PostProcessSummary { get; set; }
    public string PostProcessNoDictionary { get; set; }
    public string PostProcessOriginal { get; set; }
    public string PostProcessCurrent { get; set; }
    public string PostProcessRevert { get; set; }
    public string PostProcessNextMatch { get; set; }
    public string PostProcessEditDictionary { get; set; }
    public string PostProcessFixedX { get; set; }
    public string PostProcessToCheckX { get; set; }
    public string PostProcessAccept { get; set; }
    public string PostProcessAlternatives { get; set; }
    public string PostProcessFixBadge { get; set; }
    public string PostProcessCheckBadge { get; set; }
    public string PostProcessEngineTranslationX { get; set; }
    public string LlamaCppDownloadEngineAndModelPrompt { get; set; }
    public string LlamaCppDownloadModelPrompt { get; set; }
    public string MicrosoftTranslatorRegionHint { get; set; }

    public LanguageTranslate()
    {
        TranslateViaCopyPaste = "Auto-translate via copy/paste";
        Provider = "Provider";
        OpenWebsite = "Open website";
        ProviderCharacterLimit = "{0:N0} characters";
        MaxBlockSize = "Max block size";
        LineSeparator = "Line separator";
        BlockCopyInfo = "Go to translator/AI and paste text (already in clipboard), copy result back to clipboard and click the button below.";
        BlockCopyGetFromClipboard = "Get text from clipboard (from translator/AI)";
        ReCopyTextToClipboard = "Re-copy text to clipboard (for translator/AI)";
        BlockXOfY = "Block {0} of {1}";
        TextInClipboardIsSameAsSourceText = "The text in clipboard is the same as the source text, please try again.";
        BlockCountMismatch = "Received {0} translated segments for {1} subtitles. The translation may be incomplete or the separators may have changed. Aligning the text could put dialogue on the wrong subtitles.";
        RetryWithBlockSize = "Retry with {0} characters";
        AlignAnyway = "Align anyway";
        TextInClipboardIsSameAsPreviousBlock = "The text in clipboard is the translation of the previous block - copy the translation of this block, then try again.";
        LineMerge = "Line merge";
        DelayInSecondsBetweenRequests = "Delay in seconds between requests";
        MaxBytesPerRequest = "Max bytes per request";
        RetriesOnBusyServer = "Retries when the server is busy";
        MaxSecondsBetweenRetries = "Max seconds between retries";
        RetryingInXSeconds = "Server busy ({0}) - retrying in {1} seconds ({2}/{3})...";
        KeepMusicLinesUntranslated = "Do not translate lines in music symbols (♪ ... ♪)";
        PromptText = "Prompt text";
        ResetPromptToDefault = "Reset prompt to default";
        TranslateEachLineSeparately = "Translate each line separately";
        TranslationError = "Translation error";
        TranslationFailedMessage = "{0} translation failed.";
        TranslationFailedHint = "This may be due to a network issue, an invalid API key, or API usage limits.\nPlease check your connection and API settings, then try again.";
        ShowTechnicalDetails = "Show technical details";
        HideTechnicalDetails = "Hide technical details";
        TechnicalDetails = "Technical details";
        PleaseSelectATargetLanguage = "Please select a target language";
        ReadyToTranslate = "Ready to translate";
        Translating = "Translating...";
        TranslationComplete = "Translation complete";
        UnchangedTranslationsX = "Unchanged lines: {0}";
        UnchangedLinesHint = "Click to go to the next unchanged line. Right-click to select or retry all unchanged lines.";
        SelectAllUnchangedLines = "Select all unchanged lines";
        RetryUnchangedLines = "Retry all unchanged lines";
        TranslateInPlaceNoOriginal = "Translate in place (do not create original)";
        TranslationCancelled = "Translation cancelled";
        SwapLanguages = "Swap source and target languages";
        EngineSettings = "Translation engine settings";
        EngineSettingsSubtitle = "Translation engine";
        CrispAsrSwitchBuildInfo = "\"{0}\" shares the CrispASR engine with speech-to-text, so the version you pick is used there too. Downloaded models are kept.\n\nSelect a version to download:";
        XIsAlreadyDownloadedReDownload = "{0} is already downloaded. Re-download?";
        AdvancedSettingsSubtitle = "Batch, context and sampling options for the advanced llama.cpp engine";
        Context = "Context";
        Synopsis = "Synopsis";
        SynopsisHint = "Optional description of the content (genre, setting, tone) - included in every request";
        Glossary = "Glossary";
        GlossaryHint = "One per line: source term = translation (a tab works too)";
        ImportGlossary = "Import glossary";
        ExportGlossary = "Export glossary";
        GlossaryFiles = "Glossary files";
        GlossaryTabSeparated = "Tab-separated";
        GlossaryCommaSeparated = "Comma-separated";
        GlossaryText = "Text (source = translation)";
        GlossaryTbx = "TBX (TermBase eXchange)";
        GlossaryReplaceQuestion = "Replace the current glossary?" + System.Environment.NewLine + System.Environment.NewLine + "No adds the imported terms to it.";
        GlossaryNoTermsFound = "No terms found in the file.";
        GlossaryNothingToExport = "The glossary is empty.";
        GlossaryXTermsImported = "{0} terms imported";
        GlossaryXTermsExported = "{0} terms exported";
        PreviousLinesAsContext = "Previous lines as context";
        FollowingLinesAsContext = "Following lines as context";
        MaxContextCharacters = "Max context characters";
        ZeroMeansNoLimit = "0 = no limit (whole subtitle: half the server context)";
        WholeSubtitleAsContext = "Send whole subtitle as context (as much as fits)";
        LinesPerBatch = "Lines per batch";
        KeepLineBreaks = "Keep line breaks";
        SamplingParameters = "Sampling parameters";
        MinusOneMeansDefault = "-1 = model/server default";
        TopP = "Top-p";
        TopK = "Top-k";
        RepeatPenalty = "Repeat penalty";
        MaxTokensPerReply = "Max tokens per reply";
        ServerContextSizeTokens = "Server context size (tokens)";
        ExtraServerParameters = "Extra server parameters";
        ExtraServerParametersHint = "Additional llama-server command-line arguments, e.g. \"-ngl 30 --no-mmap\" - applied when the local server starts";
        UseOnlyExtraServerParameters = "Use only these parameters";
        UseOnlyExtraServerParametersHint = "Start llama-server with the parameters above instead of Subtitle Edit's own tuning - only the model, host and port are still set";
        ExtraRequestJson = "Extra request JSON";
        ExtraRequestJsonHint = "A JSON object merged into every request last, so its fields win over the ones above - e.g. {\"top_k\": 40} or a provider's reasoning switch; a null value removes a field. \"messages\" and \"response_format\" cannot be set";
        ServerRunningAtX = "Server running at {0}";
        CustomPromptHint = "Custom instructions ({0} = source language, {1} = target language); empty = built-in prompt";
        EditTranslationHint = "Click the selected row's translation to edit it (Enter saves, Escape cancels)";
        PostProcessDictionary = "Post-processing dictionary";
        PostProcessDictionaryHint = "Check short cues after each translation run. Fixes are applied automatically; for context-dependent cues the first suggestion is applied and marked for checking.";
        PostProcessSummary = "{0} fixed · {1} to check";
        PostProcessNoDictionary = "No dictionary for the selected languages";
        PostProcessOriginal = "Engine translation";
        PostProcessCurrent = "Fixed translation";
        PostProcessRevert = "Revert to engine translation";
        PostProcessNextMatch = "Next dictionary match";
        PostProcessEditDictionary = "Edit dictionary...";
        PostProcessFixedX = "{0} fixed";
        PostProcessToCheckX = "{0} to check";
        PostProcessAccept = "Looks good";
        PostProcessAlternatives = "Alternatives";
        PostProcessFixBadge = "Dictionary fix";
        PostProcessCheckBadge = "Check in context";
        PostProcessEngineTranslationX = "Engine translation: {0}";
        LlamaCppDownloadEngineAndModelPrompt = "llama.cpp requires the llama-server engine and a translation model to be downloaded. Download now?";
        LlamaCppDownloadModelPrompt = "llama.cpp requires the selected translation model to be downloaded. Download now?";
        MicrosoftTranslatorRegionHint = "Only for a regional or multi-service Azure resource, e.g. westeurope (see Keys and Endpoint in the Azure portal) - leave empty for a global resource";
    }
}
