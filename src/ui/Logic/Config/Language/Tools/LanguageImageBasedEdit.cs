using System;

namespace Nikse.SubtitleEdit.Logic.Config.Language;

public class LanguageImageBasedEdit
{
    public string EditImagedBaseSubtitle { get; set; }
    public string EditImagedBaseSubtitleX { get; set; }
    public string UnexportedChanges { get; set; }
    public string DiscardUnexportedChanges { get; set; }
    public string ResizeImagesDotDotDot { get;  set; }
    public string AdjustBrightnessDotDotDot { get; set; }
    public string AdjustAlphaDotDotDot { get; set; }
    public string CropImages { get; set; }
    public string SetText { get; set; }
    public string ScreenWidth { get; set; }
    public string ScreenHeight { get; set; }
    public string AlphaThresholdInfo { get; set; }
    public string ResetToDefaults { get; set; }
    public string AlphaAdjustmentInfo { get; set; }
    public string AdjustBrightness { get; set; }
    public string Contrast { get; set; }
    public string Gamma { get; set; }
    public string BrightnessAdjustmentInfo { get; set; }
    public string ResizeImages { get; set; }
    public string Percentage { get; set; }
    public string ResizeImagesInfo { get; set; }
    public string OriginalSizeXNewSizeY { get; set; }
    public string AdjustColorDotDotDot { get; set; }
    public string AdjustColor { get; set; }
    public string ColorAdjustmentInfo { get; set; }
    public string TopAlignLines { get; set; }
    public string BottomAlignLines { get; set; }
    public string BottomAlignLinesBaseline { get; set; }
    public string AppendSubtitleDotDotDot { get; set; }
    public string ShiftTimeCodes { get; set; }
    public string SortByStartTime { get; set; }
    public string VideoPreview { get; set; }
    public string PositionMap { get; set; }
    public string Letterbox { get; set; }
    public string LetterboxOff { get; set; }
    public string LetterboxCustom { get; set; }
    public string BarHeightPx { get; set; }
    public string TitleSafePercent { get; set; }
    public string MoveCaptions { get; set; }
    public string MoveCaptionsDotDotDot { get; set; }
    public string MoveCaptionsTo { get; set; }
    public string MoveCaptionsIntoBars { get; set; }
    public string MoveCaptionsIntoPicture { get; set; }
    public string MoveCaptionsOffset { get; set; }
    public string MoveCaptionsAlignBy { get; set; }
    public string MoveCaptionsAlignBaseline { get; set; }
    public string MoveCaptionsAlignKeepRelativePositions { get; set; }
    public string LetterboxBarHeightXPxYOfZCaptionsWillMove { get; set; }
    public string RemoveFadeInOut { get; set; }
    public string RemoveFadeInOutXLinesRemoved { get; set; }
    public string RemoveFadeInOutNothingFound { get; set; }
    public string PositionSummary { get; set; }
    public string XInActivePicture { get; set; }
    public string XInTopBar { get; set; }
    public string XInBottomBar { get; set; }
    public string NoImageSubtitlesLoaded { get; set; }
    public string ImageBasedFormatNotSupported { get; set; }
    public string FrameRateDeclaredInFile { get; set; }
    public string FrameRateDetectedFromTimeCodesX { get; set; }
    public string FrameRateFromVideo { get; set; }
    public string FrameRateCurrent { get; set; }
    public string FrameRateSetManually { get; set; }
    public string FrameRateUsageInfo { get; set; }
    public string UseVideoFrameRateXInsteadOfY { get; set; }

    public LanguageImageBasedEdit()
    {
        EditImagedBaseSubtitle = "Edit image-based subtitle";
        EditImagedBaseSubtitleX = "Edit image-based subtitle: {0}";
        UnexportedChanges = "Unexported changes";
        DiscardUnexportedChanges = "You have unexported changes. Close and discard them?";
        ResizeImagesDotDotDot = "Resize images...";
        AdjustBrightnessDotDotDot = "Adjust brightness...";
        AdjustAlphaDotDotDot = "Adjust alpha...";
        CropImages = "Crop images";
        SetText = "Set text";
        ScreenWidth = "Screen width";
        ScreenHeight = "Screen height";
        AlphaThresholdInfo = "Pixels with alpha below threshold become fully transparent";
        ResetToDefaults = "Reset to defaults";
        AlphaAdjustmentInfo = "Alpha adjustment: Add/subtract from alpha channel.\nPreview updates automatically and shows with checkered background to visualize transparency.";
        AdjustBrightness = "Adjust brightness";
        Contrast = "Contrast";
        Gamma = "Gamma";
        BrightnessAdjustmentInfo = "Adjust the sliders to modify brightness, contrast, and gamma.\nPreview updates automatically and shows the first selected subtitle.";
        ResizeImages = "Resize images";
        Percentage = "Percentage";
        ResizeImagesInfo = "Enter the percentage to resize images.\nPreview updates automatically.";
        OriginalSizeXNewSizeY = "Original: {0} \u00d7 {1} px\nNew: {2} \u00d7 {3} px";
        AdjustColorDotDotDot = "Adjust color...";
        AdjustColor = "Adjust color";
        ColorAdjustmentInfo = "Click the color swatch to pick a color. Bright subtitle pixels shift toward the chosen hue; dark outlines and shadows are preserved.\nPreview shows the first selected subtitle.";
        TopAlignLines = "Top align";
        BottomAlignLines = "Bottom align";
        BottomAlignLinesBaseline = "Bottom align (baseline)";
        AppendSubtitleDotDotDot = "Append subtitle...";
        ShiftTimeCodes = "Shift time codes by";
        SortByStartTime = "Sort by start time";
        VideoPreview = "Video";
        PositionMap = "Position map";
        Letterbox = "Letterbox";
        LetterboxOff = "Off (no letterbox)";
        LetterboxCustom = "Custom bar height";
        BarHeightPx = "Bar height (px)";
        TitleSafePercent = "Title-safe (%)";
        MoveCaptions = "Move captions";
        MoveCaptionsDotDotDot = "Move captions...";
        MoveCaptionsTo = "Move captions";
        MoveCaptionsIntoBars = "Into the letterbox bars (outside the picture)";
        MoveCaptionsIntoPicture = "Inside the picture (out of the bars)";
        MoveCaptionsOffset = "Offset from edge (px)";
        MoveCaptionsAlignBy = "Align by";
        MoveCaptionsAlignBaseline = "Text baseline (each caption on its own)";
        MoveCaptionsAlignKeepRelativePositions = "Keep relative positions (same offset for all)";
        LetterboxBarHeightXPxYOfZCaptionsWillMove = "Bar height: {0} px - {1} of {2} captions will move";
        RemoveFadeInOut = "Remove fade in/out";
        RemoveFadeInOutXLinesRemoved = "{0} fade lines merged into the lines they belong to";
        RemoveFadeInOutNothingFound = "No fade in/out lines found";
        PositionSummary = "{0}×{1} - {2} subtitles - bar height: {3} px";
        XInActivePicture = "{0} in picture";
        XInTopBar = "{0} in top bar";
        XInBottomBar = "{0} in bottom bar";
        NoImageSubtitlesLoaded = "No image subtitles loaded";
        ImageBasedFormatNotSupported = "Image based subtitle format not found/supported.";
        FrameRateDeclaredInFile = "Frame rate declared in the Blu-ray sup file";
        FrameRateDetectedFromTimeCodesX = "Frame rate detected from the Blu-ray sup time codes (the file declares {0})";
        FrameRateFromVideo = "Frame rate of the video";
        FrameRateCurrent = "Current frame rate";
        FrameRateSetManually = "Frame rate set manually";
        FrameRateUsageInfo = "Blu-ray sup, BDN XML, DOST and FCP exports are written at this frame rate. It does not change any times - use \"Change frame rate\" for that.";
        UseVideoFrameRateXInsteadOfY = "The video's frame rate is {0}, but the subtitle is set to {1}." + Environment.NewLine + Environment.NewLine + "Use the video's frame rate ({0})?";
    }
}