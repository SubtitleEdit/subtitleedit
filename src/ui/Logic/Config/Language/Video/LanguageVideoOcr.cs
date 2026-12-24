namespace Nikse.SubtitleEdit.Logic.Config.Language.Tools;

public class LanguageVideoOcr
{
    public string Title { get; set; }
    public string ScanArea { get; set; }
    public string ScanAreaInfo { get; set; }
    public string BottomThird { get; set; }
    public string BottomHalf { get; set; }
    public string FullFrame { get; set; }
    public string Engine { get; set; }
    public string Scan { get; set; }
    public string FramesPerSecond { get; set; }
    public string TimeRanges { get; set; }
    public string TimeRangesWatermark { get; set; }
    public string TimeRangesHint { get; set; }
    public string KeepExistingLines { get; set; }
    public string InsertPreviewTime { get; set; }
    public string InsertIntoCurrentSubtitle { get; set; }
    public string InvalidTimeRangeX { get; set; }
    public string TextBrightnessMinimum { get; set; }
    public string PostProcessing { get; set; }
    public string TextSimilarityPercent { get; set; }
    public string MaxGapMs { get; set; }
    public string MinDurationMs { get; set; }
    public string AddAssaPositionTag { get; set; }
    public string StartOcr { get; set; }
    public string ExtractingFramesX { get; set; }
    public string AnalyzingFramesXY { get; set; }
    public string NoLinesFoundMessage { get; set; }
    public string OcrStoppedEarlyMessage { get; set; }
    public string LinesFoundX { get; set; }
    public string RefiningTimingXY { get; set; }
    public string EditLineX { get; set; }
    public string DownloadDictionaryHint { get; set; }
    public string FramesPerSecondHint { get; set; }
    public string TextBrightnessMinimumHint { get; set; }
    public string TextSimilarityPercentHint { get; set; }
    public string MaxGapHint { get; set; }
    public string MinDurationHint { get; set; }
    public string DictionaryHint { get; set; }
    public string PreviewPosition { get; set; }
    public string UnableToReadVideoTitle { get; set; }
    public string UnableToReadVideoMessage { get; set; }
    public string AbortOcrTitle { get; set; }
    public string AbortOcrMessage { get; set; }
    public string TestOcr { get; set; }
    public string TestOcrRunning { get; set; }
    public string TestOcrResultX { get; set; }
    public string TestOcrNoTextFound { get; set; }
    public string EngineSettings { get; set; }
    public string EngineBuiltIn { get; set; }
    public string EngineExternalServer { get; set; }
    public string EngineCloudApi { get; set; }
    public string EngineNothingToInstall { get; set; }
    public string EngineModelsMissing { get; set; }
    public string Website { get; set; }

    public LanguageVideoOcr()
    {
        Title = "OCR burned-in subtitle";
        ScanArea = "Scan area";
        ScanAreaInfo = "Drag on the video frame to select where the subtitles are";
        BottomThird = "Bottom third";
        BottomHalf = "Bottom half";
        FullFrame = "Full frame";
        Engine = "OCR engine";
        Scan = "Scan";
        FramesPerSecond = "Frames per second";
        TimeRanges = "Time ranges";
        TimeRangesWatermark = "Whole video";
        KeepExistingLines = "Keep existing lines";
        TimeRangesHint = "Only scan these parts of the video, e.g. \"16:00-32:00; 36:00-41:00\". Times are m:ss or h:mm:ss, and an empty side means the start or end of the video (\"36:00-\"). Empty scans the whole video.";
        InsertPreviewTime = "Insert preview position as range start/end";
        InsertIntoCurrentSubtitle = "Insert into current subtitle";
        InvalidTimeRangeX = "Invalid time range: \"{0}\"{1}{1}{2}";
        TextBrightnessMinimum = "Text brightness minimum (0=off)";
        PostProcessing = "Post-processing";
        TextSimilarityPercent = "Merge lines with similarity (%)";
        MaxGapMs = "Max gap between lines (ms)";
        MinDurationMs = "Minimum duration (ms)";
        AddAssaPositionTag = "Add ASSA position tag (e.g. {\\an8})";
        StartOcr = "Start OCR";
        ExtractingFramesX = "Extracting image frames... {0}%";
        AnalyzingFramesXY = "Analyzing frames... {0}/{1}";
        NoLinesFoundMessage = "No text was found in the scan area - try adjusting the scan area, engine, or brightness minimum.";
        OcrStoppedEarlyMessage = "The OCR engine stopped before all frames were read, so the lines found so far are kept and the rest are missing.{0}{0}{1}";
        LinesFoundX = "{0} lines found";
        RefiningTimingXY = "Refining timing... {0}/{1}";
        EditLineX = "Edit line {0}";
        DownloadDictionaryHint = "Download a spell check dictionary...";
        FramesPerSecondHint = "How many frames per second are scanned. 5 covers normal subtitles; higher catches very short lines and tightens grouping, but costs more OCR time.";
        TextBrightnessMinimumHint = "Pixels darker than this do not count as subtitle text: frame grouping follows the bright text, frames without any bright pixels are skipped, and the Paddle engine reads frames with everything darker blacked out. Set to 0 for dark subtitle text.";
        TextSimilarityPercentHint = "How similar (in percent) two consecutive OCR results must be to count as the same subtitle and merge into one line.";
        MaxGapHint = "Longest pause between two similar OCR results that still merges them into one subtitle - bridges one-frame flickers. Too high can merge a line that is shown twice in a row.";
        MinDurationHint = "Lines on screen shorter than this are dropped as OCR blips.";
        DictionaryHint = "Spell check dictionary used by the OCR fix engine and the word coloring: known words show green, unknown words red.";
        PreviewPosition = "Preview position";
        UnableToReadVideoTitle = "Unable to read video";
        UnableToReadVideoMessage = "Could not read video info from: {0}";
        AbortOcrTitle = "Abort OCR?";
        AbortOcrMessage = "Do you want to abort the running OCR?";
        TestOcr = "Test current frame";
        TestOcrRunning = "Testing OCR on current frame...";
        TestOcrResultX = "Test result: {0}";
        TestOcrNoTextFound = "Test: no text found in the scan area";
        EngineSettings = "OCR engine settings";
        EngineBuiltIn = "Built into the operating system";
        EngineExternalServer = "External server (installed and managed outside Subtitle Edit)";
        EngineCloudApi = "Cloud API (requires an API key)";
        EngineNothingToInstall = "Nothing to install";
        EngineModelsMissing = "Engine installed, models missing";
        Website = "Website";
    }
}
