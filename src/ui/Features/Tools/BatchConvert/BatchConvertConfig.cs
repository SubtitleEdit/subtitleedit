using Avalonia.Media;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.UiLogic.AdjustDuration;
using Nikse.SubtitleEdit.Logic.Plugins;
using Nikse.SubtitleEdit.Features.Tools.ConvertActors;
using Nikse.SubtitleEdit.Features.Tools.MergeTwoSubtitles;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Tools.BatchConvert;

public class BatchConvertConfig
{
    public string OutputFolder { get; set; }
    public bool SaveInSourceFolder { get; set; }
    public bool Overwrite { get; set; }

    /// <summary>See <see cref="Nikse.SubtitleEdit.Logic.Config.SeBatchConvert.ForcedCues"/>.</summary>
    public string ForcedCues { get; set; } = Nikse.SubtitleEdit.Logic.Config.SeBatchConvert.ForcedCuesAll;
    public bool KeepSourceTimestamp { get; set; }
    public string TargetFormatName { get; set; }
    public string TargetEncoding { get; set; }
    public bool AssaUseSourceStylesIfPossible { get; set; }
    public string AssaHeader { get; set; }
    public string AssaFooter { get; set; }
    public bool AssaKeepSourceEmbeddedFonts { get; set; }
    public string EbuHeader { get; set; } = string.Empty;
    public byte EbuJustificationCode { get; set; } = 2;
    public int PacCodePage { get; set; } = Pac.CodePageLatin;
    public int PacSecondaryCodePage { get; set; } = -1;
    public string Cavena890TranslatedTitle { get; set; } = string.Empty;
    public string Cavena890OriginalTitle { get; set; } = string.Empty;
    public string Cavena890Translator { get; set; } = string.Empty;
    public string Cavena890Comment { get; set; } = string.Empty;

    /// <summary>"HH:MM:SS:FF", empty = the format's default (10:00:00:00).</summary>
    public string Cavena890StartOfMessage { get; set; } = string.Empty;
    public int DvbTeletextPageNumber { get; set; } = 888;
    public string DvbTeletextLanguageCode { get; set; } = "eng";
    public bool DvbTeletextHearingImpaired { get; set; }

    /// <summary>"Force CR+LF on save" (Settings) - text subtitle formats get CR+LF line breaks.</summary>
    public bool ForceCrLf { get; set; }
    public AddFormattingSettings AddFormatting { get; set; }
    public MarkupFixes FixMarkup { get; set; }
    public RemoveFormattingSettings RemoveFormatting { get; set; }
    public OffsetTimeCodesSettings OffsetTimeCodes { get; set; }
    public AdjustDurationSettings AdjustDuration { get; set; }
    public ChangeFrameRateSettings ChangeFrameRate { get; set; }
    public ChangeSpeedSettings ChangeSpeed { get; set; }
    public ChangeCasingSettings ChangeCasing { get; set; }
    public FixCommonErrorsSettings2 FixCommonErrors { get; set; }
    public RemoveLineBreaksSettings RemoveLineBreaks { get; set; }
    public DeleteLinesSettings DeleteLines { get; set; }
    public AutoTranslateSettings AutoTranslate { get; set; }
    public RemoveTextForHearingImpairedSettings RemoveTextForHearingImpaired { get; set; }
    public MergeLinesWithSameTimeCodesSettings MergeLinesWithSameTimeCodes { get; set; }
    public MergeLinesWithSameTextsSettings MergeLinesWithSameTexts { get; set; }
    public MultipleReplaceSettings MultipleReplace { get; set; }
    public RightToLeftSettings RightToLeft { get; set; }
    public BridgeGapsSettings BridgeGaps { get; set; }
    public ApplyMinGapSettings ApplyMinGap { get; set; }
    public SplitBreakLongLinesSettings SplitBreakLongLines { get; set; }
    public AssaChangeResolutionSettings AssaChangeResolution { get; set; }
    public AssaChangeStyleSettings AssaChangeStyle { get; set; }
    public AssaChangeStylePropertiesSettings AssaChangeStyleProperties { get; set; }
    public AssaEmbedFontsSettings AssaEmbedFonts { get; set; }
    public MergeShortLinesSettings MergeShortLines { get; set; }
    public ApplyDurationLimitsSettings ApplyDurationLimits { get; set; }
    public AutoBalanceLinesSettings AutoBalanceLines { get; set; }
    public SortBySettings SortBy { get; set; }
    public AdjustImageColorsSettings AdjustImageColors { get; set; }
    public BeautifyTimeCodesSettings2 BeautifyTimeCodes { get; set; }
    public SnapTimeCodesToFramesSettings SnapTimeCodesToFrames { get; set; }
    public ConvertColorsToDialogSettings ConvertColorsToDialog { get; set; }
    public RemoveUnicodeControlCharactersSettings RemoveUnicodeControlCharacters { get; set; }
    public ImproveTimeCodesSettings ImproveTimeCodes { get; set; }
    public RenumberSettings Renumber { get; set; }
    public MergeContinuationLinesSettings MergeContinuationLines { get; set; }
    public ConvertActorsSettings ConvertActors { get; set; }
    public RunPluginSettings RunPlugin { get; set; }
    public MergeTranslationWithOriginalSettings MergeTranslationWithOriginal { get; set; }

    public BatchConvertConfig()
    {
        OutputFolder = string.Empty;
        SaveInSourceFolder = true;
        Overwrite = false;
        KeepSourceTimestamp = false;
        AssaUseSourceStylesIfPossible = false;
        AssaHeader = string.Empty;
        AssaFooter = string.Empty;
        AssaKeepSourceEmbeddedFonts = false;
        TargetFormatName = SubRip.NameOfFormat;
        TargetEncoding = TextEncoding.Utf8WithBom;
        AddFormatting = new AddFormattingSettings();
        RemoveFormatting = new RemoveFormattingSettings();
        OffsetTimeCodes = new OffsetTimeCodesSettings();
        AdjustDuration = new AdjustDurationSettings();
        RemoveLineBreaks = new RemoveLineBreaksSettings();
        ChangeFrameRate = new ChangeFrameRateSettings();
        ChangeSpeed = new ChangeSpeedSettings();
        FixCommonErrors = new FixCommonErrorsSettings2();
        ChangeCasing = new ChangeCasingSettings();
        DeleteLines = new DeleteLinesSettings();
        AutoTranslate = new AutoTranslateSettings();
        RemoveTextForHearingImpaired = new RemoveTextForHearingImpairedSettings();
        MergeLinesWithSameTimeCodes = new MergeLinesWithSameTimeCodesSettings();
        MergeLinesWithSameTexts = new MergeLinesWithSameTextsSettings();
        MultipleReplace = new MultipleReplaceSettings();
        RightToLeft = new RightToLeftSettings();
        BridgeGaps = new BridgeGapsSettings();
        ApplyMinGap = new ApplyMinGapSettings();
        SplitBreakLongLines = new SplitBreakLongLinesSettings();
        AssaChangeResolution = new AssaChangeResolutionSettings();
        AssaChangeStyle = new AssaChangeStyleSettings();
        AssaChangeStyleProperties = new AssaChangeStylePropertiesSettings();
        AssaEmbedFonts = new AssaEmbedFontsSettings();
        MergeShortLines = new MergeShortLinesSettings();
        ApplyDurationLimits = new ApplyDurationLimitsSettings();
        AutoBalanceLines = new AutoBalanceLinesSettings();
        SortBy = new SortBySettings();
        AdjustImageColors = new AdjustImageColorsSettings();
        BeautifyTimeCodes = new BeautifyTimeCodesSettings2();
        SnapTimeCodesToFrames = new SnapTimeCodesToFramesSettings();
        ConvertColorsToDialog = new ConvertColorsToDialogSettings();
        RemoveUnicodeControlCharacters = new RemoveUnicodeControlCharactersSettings();
        ImproveTimeCodes = new ImproveTimeCodesSettings();
        Renumber = new RenumberSettings();
        MergeContinuationLines = new MergeContinuationLinesSettings();
        ConvertActors = new ConvertActorsSettings();
        RunPlugin = new RunPluginSettings();
        MergeTranslationWithOriginal = new MergeTranslationWithOriginalSettings();
    }

    public bool IsTargetFormatImageBased =>
        TargetFormatName == BatchConverter.FormatBluRaySup ||
        TargetFormatName == BatchConverter.FormatVobSub ||
        TargetFormatName == BatchConverter.FormatDostImage ||
        TargetFormatName == BatchConverter.FormatBdnXml ||
        TargetFormatName == BatchConverter.FormatBdnXml8Bit ||
        TargetFormatName == BatchConverter.FormatFcpImage ||
        TargetFormatName == BatchConverter.FormatImagesWithTimeCodesInFileName ||
        TargetFormatName == BatchConverter.FormatDCinemaInterop ||
        TargetFormatName == BatchConverter.FormatDCinemaSmpte2014;

    public class AddFormattingSettings
    {
        public bool IsActive { get; set; }
        public bool AddItalic { get; set; }
        public bool AddBold { get; set; }
        public bool AddUnderline { get; set; }
        public bool AddColor { get; set; }
        public Color AddColorValue { get; set; }
        public bool AddAlignment { get; set; }
        public string AddAlignmentValue { get; set; } = string.Empty;
    }

    public class RemoveFormattingSettings
    {
        public bool IsActive { get; set; }
        public bool RemoveAll { get; set; }
        public bool RemoveItalic { get; set; }
        public bool RemoveBold { get; set; }
        public bool RemoveUnderline { get; set; }
        public bool RemoveColor { get; set; }
        public bool RemoveFontName { get; set; }
        public bool RemoveFontSize { get; set; }
        public bool RemoveAlignment { get; set; }
    }

    public class OffsetTimeCodesSettings
    {
        public bool IsActive { get; set; }
        public bool Forward { get; set; }
        public long Milliseconds { get; set; }
    }

    public class AdjustDurationSettings
    {
        public bool IsActive { get; set; }
        public AdjustDurationType AdjustmentType { get; set; }
        public double Seconds { get; set; }
        public int Percentage { get; set; }
        public int FixedMilliseconds { get; set; }
        public double OptimalCharsPerSecond { get; set; }
        public double MaxCharsPerSecond { get; set; }

        public AdjustDurationSettings()
        {
            AdjustmentType = AdjustDurationType.Seconds;
            OptimalCharsPerSecond = 15;
            MaxCharsPerSecond = 25;
        }
    }

    public class ChangeFrameRateSettings
    {
        public bool IsActive { get; set; }
        public double FromFrameRate { get; set; }
        public double ToFrameRate { get; set; }
    }

    public class ChangeSpeedSettings
    {
        public bool IsActive { get; set; }
        public double SpeedPercent { get; set; }
    }

    public class ChangeCasingSettings
    {
        public bool IsActive { get; set; }
        public bool NormalCasing { get; set; }
        public bool NormalCasingFixNames { get; set; }
        public bool NormalCasingOnlyUpper { get; set; }
        public bool FixNamesOnly { get; set; }
        public bool AllUppercase { get; set; }
        public bool AllLowercase { get; set; }

        /// <summary>
        /// Comma/semicolon separated actors or styles; when set, only those lines change casing (#17072).
        /// </summary>
        public string OnlyActorsOrStyles { get; set; } = string.Empty;
    }

    public class FixCommonErrorsSettings2
    {
        public bool IsActive { get; set; }
        public FixCommonErrors.ProfileDisplayItem? Profile { get; set; }
    }

    public class RemoveLineBreaksSettings
    {
        public bool IsActive { get; set; }
        public bool OnlyShortLines { get; set; }
    }

    public class DeleteLinesSettings
    {
        public bool IsActive { get; set; }
        public int DeleteXFirst { get; set; }
        public int DeleteXLast { get; set; }
        public string DeleteContains { get; set; }
        public string DeleteActorsOrStyles { get; set; }

        public DeleteLinesSettings()
        {
            DeleteContains = string.Empty;
            DeleteActorsOrStyles = string.Empty;
        }
    }

    public class AutoTranslateSettings
    {
        public bool IsActive { get; set; }
        public TranslationPair SourceLanguage { get; internal set; }
        public TranslationPair TargetLanguage { get; internal set; }

        /// <summary>More languages to translate into besides <see cref="TargetLanguage"/> - each
        /// gives its own output file.</summary>
        public List<TranslationPair> ExtraTargetLanguages { get; internal set; }

        public IAutoTranslator Translator { get; internal set; }

        internal List<TranslationPair> GetTargetLanguages()
        {
            if (!IsActive)
            {
                return new List<TranslationPair>();
            }

            return ExtraTargetLanguages.Prepend(TargetLanguage)
                .Where(language => !string.Equals(language.Code, SourceLanguage?.Code, StringComparison.OrdinalIgnoreCase))
                .DistinctBy(language => language.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public AutoTranslateSettings()
        {
            SourceLanguage = new TranslationPair("English", "en");
            TargetLanguage = new TranslationPair("Spanish", "es");
            ExtraTargetLanguages = new List<TranslationPair>();
            Translator = new OllamaTranslate();
        }
    }

    public class RemoveTextForHearingImpairedSettings
    {
        public bool IsActive { get; set; }

        public RemoveTextForHearingImpairedSettings()
        {
        }
    }

    public class MergeLinesWithSameTimeCodesSettings
    {
        public bool IsActive { get; set; }
        public int MaxMillisecondsDifference { get; set; }
        public bool MergeDialog { get; set; }
        public bool AutoBreak { get; set; }

        public MergeLinesWithSameTimeCodesSettings()
        {
            MaxMillisecondsDifference = 250;
        }
    }

    public class MergeLinesWithSameTextsSettings
    {
        public bool IsActive { get; set; }
        public int MaxMillisecondsBetweenLines { get; set; }
        public bool IncludeIncrementingLines { get; set; }
        public bool IncludeRollUpCaptions { get; set; }

        public MergeLinesWithSameTextsSettings()
        {
            MaxMillisecondsBetweenLines = 100;
        }
    }

    public class MultipleReplaceSettings
    {
        public bool IsActive { get; set; }
    }

    public class RightToLeftSettings
    {
        public bool IsActive { get; set; }
        public bool FixViaUnicode { get; set; }
        public bool RemoveUnicode { get; set; }
        public bool ReverseStartEnd { get; set; }
    }

    public class BridgeGapsSettings
    {
        public bool IsActive { get; set; }
        public int BridgeGapsSmallerThanMsOrFrames { get; set; }
        public int MinGapMsOrFrames { get; set; }
        public int PercentForLeft { get; set; }

        /// <summary>The two gap values are frames (frame mode), converted at the batch frame rate.</summary>
        public bool UseFrames { get; set; }
    }

    public class ApplyMinGapSettings
    {
        public bool IsActive { get; set; }
        public int MinGapMs { get; set; }
    }

    public class SplitBreakLongLinesSettings
    {
        public bool IsActive { get; set; }
        public bool SplitLongLines { get; set; }
        public int SingleLineMaxLength { get; set; }
        public int MaxNumberOfLines { get; set; }
        public bool RebalanceLongLines { get; set; }
        public bool RebalanceOnlyLinesTooLong { get; set; }
        public int UnbreakLinesShorterThan { get; set; }
    }

    public class AssaChangeResolutionSettings
    {
        public bool IsActive { get; set; }
        public int TargetWidth { get; set; }
        public int TargetHeight { get; set; }
        public bool ChangeMargins { get; set; }
        public bool ChangeFontSize { get; set; }
        public bool ChangePosition { get; set; }
        public bool ChangeDrawing { get; set; }

        public AssaChangeResolutionSettings()
        {
            TargetWidth = 1920;
            TargetHeight = 1080;
            ChangeMargins = true;
            ChangeFontSize = true;
            ChangePosition = true;
            ChangeDrawing = true;
        }
    }

    public class AssaChangeStyleSettings
    {
        public bool IsActive { get; set; }
        public string FromStyle { get; set; }
        public string ToStyle { get; set; }
        public string ImportedStyleHeader { get; set; }
        public bool TrimUnusedStyles { get; set; }

        public AssaChangeStyleSettings()
        {
            FromStyle = string.Empty;
            ToStyle = string.Empty;
            ImportedStyleHeader = string.Empty;
        }
    }

    /// <summary>
    /// Sets fields on every style in the ASSA header, keeping the styles themselves. Requested for
    /// translated Arabic subtitles, where a source style with letter spacing makes the text hard to
    /// read and the block should sit on the right (issue #14150).
    /// </summary>
    public class AssaChangeStylePropertiesSettings
    {
        public bool IsActive { get; set; }
        public bool SetSpacing { get; set; }
        public decimal Spacing { get; set; }
        public bool SetAlignment { get; set; }
        public string Alignment { get; set; }

        public AssaChangeStylePropertiesSettings()
        {
            SetSpacing = true;
            Spacing = 0;
            Alignment = "an2";
        }
    }

    public class AssaEmbedFontsSettings
    {
        public bool IsActive { get; set; }

        /// <summary>Trim each embedded font to the glyphs the subtitle's text uses (see <see cref="FontTrimmer"/>).</summary>
        public bool TrimFonts { get; set; }
    }

    public class MergeShortLinesSettings
    {
        public bool IsActive { get; set; }
        public int MaxCharacters { get; set; }
        public int MaxMillisecondsBetweenLines { get; set; }
        public bool OnlyContinuationLines { get; set; }

        public MergeShortLinesSettings()
        {
            MaxCharacters = 55;
            MaxMillisecondsBetweenLines = 250;
            OnlyContinuationLines = true;
        }
    }

    public class ApplyDurationLimitsSettings
    {
        public bool IsActive { get; set; }
        public bool FixMinDurationMs { get; set; }
        public int MinDurationMs { get; set; }
        public bool FixMaxDurationMs { get; set; }
        public int MaxDurationMs { get; set; }

        public ApplyDurationLimitsSettings()
        {
            FixMinDurationMs = true;
            MinDurationMs = 1000;
            FixMaxDurationMs = true;
            MaxDurationMs = 8000;
        }
    }

    public class AutoBalanceLinesSettings
    {
        public bool IsActive { get; set; }
    }

    public class SortBySettings
    {
        public bool IsActive { get; set; }
        public string SortBy { get; set; }
        public bool Descending { get; set; }

        public SortBySettings()
        {
            SortBy = "Number";
        }
    }

    // "2" suffix to avoid clashing with libse's BeautifyTimeCodesSettings (the profile store).
    public class BeautifyTimeCodesSettings2
    {
        public bool IsActive { get; set; }
        public bool SnapToShotChanges { get; set; }
        public bool UseFixedFrameRate { get; set; }
        public double FixedFrameRate { get; set; }

        public BeautifyTimeCodesSettings2()
        {
            SnapToShotChanges = true;
            FixedFrameRate = 23.976;
        }
    }

    public class SnapTimeCodesToFramesSettings
    {
        public bool IsActive { get; set; }
        public bool UseFixedFrameRate { get; set; }
        public double FixedFrameRate { get; set; }

        public SnapTimeCodesToFramesSettings()
        {
            FixedFrameRate = 23.976;
        }
    }

    public class ConvertColorsToDialogSettings
    {
        public bool IsActive { get; set; }
        public bool RemoveColorTags { get; set; }
        public bool AddNewLines { get; set; }
        public bool ReBreakLines { get; set; }

        public ConvertColorsToDialogSettings()
        {
            RemoveColorTags = true;
        }
    }

    public class RemoveUnicodeControlCharactersSettings
    {
        public bool IsActive { get; set; }
    }

    public class ImproveTimeCodesSettings
    {
        public bool IsActive { get; set; }
    }

    public class RunPluginSettings
    {
        public bool IsActive { get; set; }
        public string PluginName { get; set; } = string.Empty;

        /// <summary>Resolved when the run starts; null when the plugin is missing, disabled or not batch-capable.</summary>
        public InstalledPlugin? Plugin { get; set; }
    }

    /// <summary>
    /// Merges the translated subtitle with its original text into one bilingual subtitle, like
    /// Tools → Merge two subtitles. Only runs together with <see cref="BatchConvertConfig.AutoTranslate"/>.
    /// The styles are used when the target format is Advanced Sub Station Alpha; other formats get
    /// the original text above the translation.
    /// </summary>
    public class MergeTranslationWithOriginalSettings
    {
        public bool IsActive { get; set; }
        public SsaStyle StyleOriginal { get; set; }
        public SsaStyle StyleTranslation { get; set; }

        public MergeTranslationWithOriginalSettings()
        {
            StyleOriginal = MergeTwoSubtitlesHelper.BuildSsaStyle(MergeTwoSubtitlesHelper.StyleName1, "Arial", 20, false, false,
                Colors.White, Colors.Black, 2, 1, alignTop: true);
            StyleTranslation = MergeTwoSubtitlesHelper.BuildSsaStyle(MergeTwoSubtitlesHelper.StyleName2, "Arial", 20, false, false,
                Colors.White, Colors.Black, 2, 1, alignTop: false);
        }
    }

    public class RenumberSettings
    {
        public bool IsActive { get; set; }
        public int StartNumber { get; set; }

        public RenumberSettings()
        {
            StartNumber = 1;
        }
    }

    public class MergeContinuationLinesSettings
    {
        public bool IsActive { get; set; }
        public int MaxMillisecondsBetweenLines { get; set; }
        public int MaxCharacters { get; set; }

        public MergeContinuationLinesSettings()
        {
            MaxMillisecondsBetweenLines = 250;
            MaxCharacters = 86;
        }
    }

    public class ConvertActorsSettings
    {
        public bool IsActive { get; set; }
        public ConvertActorType FromType { get; set; }
        public ConvertActorType ToType { get; set; }
        public bool SetColor { get; set; }
        public Color Color { get; set; }
        public bool ChangeCasing { get; set; }
        public int CasingIndex { get; set; }
        public bool OnlyNames { get; set; }

        public ConvertActorsSettings()
        {
            FromType = ConvertActorType.InlineSquareBrackets;
            ToType = ConvertActorType.Actor;
            Color = Colors.Yellow;
        }
    }

    public class AdjustImageColorsSettings
    {
        public bool IsActive { get; set; }
        public bool AdjustBrightness { get; set; }
        public double Brightness { get; set; }
        public double Contrast { get; set; }
        public double Gamma { get; set; }
        public bool AdjustAlpha { get; set; }
        public double AlphaAdjustment { get; set; }
        public double TransparencyThreshold { get; set; }
        public bool AdjustColor { get; set; }
        public Color ColorValue { get; set; }

        public AdjustImageColorsSettings()
        {
            Gamma = 100; // 1.0
            ColorValue = Colors.White;
        }
    }
}