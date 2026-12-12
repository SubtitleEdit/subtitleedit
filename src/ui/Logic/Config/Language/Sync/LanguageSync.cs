namespace Nikse.SubtitleEdit.Logic.Config.Language.Sync;

public class LanguageSync
{
    public string VisualSync { get; set; }
    public string TwoPointSync { get; set; }
    public string SubtitleLine { get; set; }
    public string FirstLine { get; set; }
    public string LastLine { get; set; }
    public string InvalidSyncTimes { get; set; }
    public string NeedTwoLines { get; set; }
    public string NewStart { get; set; }
    public string StartScene { get; set; }
    public string EndScene { get; set; }
    public string PlayTwoSecondsAndBack { get; set; }
    public string FindText { get; set; }
    public string ResolutionXDurationYFrameRateZ { get; set; }
    public string StartSceneMustComeBeforeEndScene { get; set; }
    public string GoToSubPos { get; set; }
    public string SpeedInPercentage { get; set; }
    public string FromDropFrameValue { get; set; }
    public string ToDropFrameValue { get; set; }
    public string AdjustAll { get; set; }
    public string AdjustSelectedLines { get; set; }
    public string AdjustSelectedLinesAndForward { get; set; }
    public string ToFrameRate { get;  set; }
    public string FromFrameRate { get;  set; }
    public string VideoXFrameRateY { get; set; }
    public string AdjustAllTimes { get; set; }
    public string ShowEarlier { get; set; }
    public string ShowLater { get; set; }
    public string SetSyncPoint { get; set; }
    public string SetSyncPointViaVideo { get; set; }
    public string SyncPointTimeCode { get; set; }
    public string SyncPoints { get; set; }
    public string SyncedLine { get; set; }
    public string PointSync { get; set; }
    public string PointSyncViaOther { get; set; }
    public string SyncPointCandidateAfterInfo { get; set; }
    public string GapAfter { get; set; }
    public string AdjustAllShortcuts { get; set; }
    public string AdjustAllShortcutsFrames { get; set; }
    public string OffsetInSeconds { get; set; }
    public string SpeedFactor { get; set; }
    public string ShowEarlierLaterDotDotDot { get; set; }

    public LanguageSync()
    {
        VisualSync = "Visual sync";
        TwoPointSync = "Two-point sync";
        SubtitleLine = "Subtitle line";
        FirstLine = "First line";
        LastLine = "Last line";
        InvalidSyncTimes = "The first line must come before the last line in both timings.";
        NeedTwoLines = "Two-point sync requires at least two subtitle lines.";
        NewStart = "New start";
        StartScene = "Start scene";
        EndScene = "End scene";
        PlayTwoSecondsAndBack = "Play 2 secs & back";
        FindText = "Find text";
        ResolutionXDurationYFrameRateZ = "Resolution: {0}, duration: {1}, frame rate: {2}";
        StartSceneMustComeBeforeEndScene = "Start scene must come before end scene";
        GoToSubPos = "Go to sub pos";
        SpeedInPercentage = "Speed in %";
        FromDropFrameValue = "From drop-frame value";
        ToDropFrameValue = "To drop-frame value";
        AdjustAll = "Adjust all";
        AdjustSelectedLines = "Adjust selected lines";
        AdjustSelectedLinesAndForward = "Adjust selected lines and forward";
        ToFrameRate = "To frame rate";
        FromFrameRate = "From frame rate";
        VideoXFrameRateY = "{0} - {1} fps";
        AdjustAllTimes = "Adjust all times (show earlier/later)";
        ShowEarlier = "Show earlier";
        ShowLater = "Show later";
        SetSyncPoint = "Set sync point";
        SetSyncPointViaVideo = "Set sync point via video...";
        SyncPointTimeCode = "Sync point time code";
        SyncPoints = "Sync points";
        SyncedLine = "Synced line";
        PointSync = "Point sync";
        PointSyncViaOther = "Point sync via other subtitle";
        SyncPointCandidateAfterInfo = "Lines followed by {0}+ seconds of silence are highlighted - they often make reliable sync points";
        GapAfter = "Gap after";
        AdjustAllShortcuts = "Keyboard shortcuts:\r\n\r\n• Shift + Left/Right: Move 10 ms\r\n• Ctrl + Left/Right: Move 100 ms\r\n• Alt + Left/Right: Move 500 ms";
        AdjustAllShortcutsFrames = "Keyboard shortcuts:\r\n\r\n• Shift + Left/Right: Move 1 frame\r\n• Ctrl + Left/Right: Move 10 frames\r\n• Alt + Left/Right: Move 1 second";
        OffsetInSeconds = "Offset in seconds";
        SpeedFactor = "Speed factor";
        ShowEarlierLaterDotDotDot = "Show earlier/later...";
    }
}