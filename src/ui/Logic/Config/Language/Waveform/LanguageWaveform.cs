namespace Nikse.SubtitleEdit.Logic.Config.Language.Waveform;

public class LanguageWaveform
{
    public string GuessTimeCodes { get; set; }
    public string GuessTimeCodesScanBlockSize { get; set; }
    public string GuessTimeCodesScanBlockAverageMin { get; set; }
    public string GuessTimeCodesScanBlockAverageMax { get; set; }
    public string GuessTimeCodesSplitLongSubtitlesAt { get; set; }
    public string SpeechToTextSelectedLinesDotDotDot { get; set; }
    public string SpeechToTextNewSelectionDotDotDot { get; set; }
    public string VideoOcrNewSelectionDotDotDot { get; set; }
    public string SeekSilence { get; set; }
    public string MinSilenceDurationSeconds { get; set; }
    public string MaxSilenceVolume { get; set; }
    public string GuessTimeCodesDotDotDot { get; set; }
    public string SeekSilenceDotDotDot { get; set; }
    public string ExtractAudioDotDotDot { get; set; }
    public string ReplaceAudio { get; set; }
    public string NoAudioInSelection { get; set; }
    public string ReplacementTooLong { get; set; }
    public string ReplacementFailed { get; set; }
    public string CloneVoiceTo { get; set; }
    public string CloneVoiceNameTitle { get; set; }
    public string CloneVoiceExtractFailed { get; set; }
    public string LineXHasNoDuration { get; set; }
    public string AudioClipsSkippedLinesX { get; set; }
    public string ToggleShotChange { get; set; }
    public string ResetWaveformZoomAndSpeed { get; set; }
    public string ShowOriginalSubtitle { get; set; }
    public string LockOriginalToTranslation { get; set; }
    public string EditOriginalTiming { get; set; }
    public string EditOriginalTimingToolbarHint { get; set; }
    public string EditOriginalTimingReadOnly { get; set; }
    public string TimelineGroupTracksBy { get; set; }
    public string TimelineGroupTracksByToolbarHint { get; set; }
    public string TimelineEditingHint { get; set; }
    public string TimelineAddTrack { get; set; }
    public string TimelineShowThumbnails { get; set; }
    public string TimelineThumbnailHeight { get; set; }
    public string ShowTimelineTracks { get; set; }
    public string ShowSpeechOnly { get; set; }
    public string IsolatingSpeechForWaveformX { get; set; }
    public string IsolatingSpeechForWaveformFailed { get; set; }
    public string SpeechOnlyWaveformReady { get; set; }
    public string ShowOnlyWaveform { get; set; }
    public string ShowOnlySpectrogram { get; set; }
    public string ShowWaveformAndSpectrogram { get; set; }
    public string SpectrogramClassicViridis { get; set; }
    public string SpectrogramClassicPlasma { get; set; }
    public string SpectrogramClassicInferno { get; set; }
    public string SpectrogramClassicTurbo { get; set; }
    public string SpectrogramNeon { get; set; }
    public string SpectrogramGlassline { get; set; }
    public string SpectrogramEmber { get; set; }
    public string WaveformDrawStyleFancy { get; set; }
    public string WaveformDrawStyleRibbon { get; set; }
    public string WaveformDrawStylePens { get; set; }
    public string SetVideoPositionAndPauseAndSelectSubtitle { get; set; }
    public string SetVideopositionAndPauseAndSelectSubtitleAndCenter { get; set; }
    public string SetVideoPositionAndPause { get; set; }
    public string SetVideopositionAndPauseAndCenter { get; set; }
    public string SetVideoposition { get; set; }

    public LanguageWaveform()
    {
        GuessTimeCodes = "Guess time codes";
        GuessTimeCodesDotDotDot = "Guess time codes...";
        GuessTimeCodesScanBlockSize = "Scan block size (ms):";
        GuessTimeCodesScanBlockAverageMin = "Scan block average minimum (% of max):";
        GuessTimeCodesScanBlockAverageMax = "Scan block average maximum (% of max):";
        GuessTimeCodesSplitLongSubtitlesAt = "Split long subtitles at (ms):";

        SpeechToTextSelectedLinesDotDotDot = "Speech to text selected lines...";
        SpeechToTextNewSelectionDotDotDot = "Speech to text for new selection...";
        VideoOcrNewSelectionDotDotDot = "OCR burned-in text for new selection...";
        SeekSilence = "Seek silence";
        SeekSilenceDotDotDot = "Seek silence...";
        ExtractAudioDotDotDot = "Extract audio...";
        ReplaceAudio = "Replace audio";
        NoAudioInSelection = "There is no audio in the selected range.";
        ReplacementTooLong = "The new speech is too long for the selection. Shorten the text or select a longer range.";
        ReplacementFailed = "Could not verify the new speech. Try different wording or another voice engine.";
        CloneVoiceTo = "Clone voice to";
        CloneVoiceNameTitle = "Name of new voice";
        CloneVoiceExtractFailed = "Could not extract audio for the selected line.";
        LineXHasNoDuration = "Line {0} has no duration (the end time is not after the start time), so there is no audio to extract.";
        AudioClipsSkippedLinesX = "No audio could be extracted for these lines, so they were skipped: {0}";
        MinSilenceDurationSeconds = "Min. silence duration (seconds):";
        MaxSilenceVolume = "Max. silence volume (0.0 - 1.0):";
        ToggleShotChange = "Toggle shot change";
        ResetWaveformZoomAndSpeed = "Reset waveform zoom & speed";
        ShowOriginalSubtitle = "Show original subtitle";
        LockOriginalToTranslation = "Lock original to translation";
        EditOriginalTiming = "Edit original subtitle timing";
        EditOriginalTimingToolbarHint = "This button appears when the original subtitle column is visible. Use it to switch between editing the timing of the translation and the original.";
        EditOriginalTimingReadOnly = "The original subtitle is read-only - turn on File > Edit original subtitle to edit its timing";
        TimelineGroupTracksBy = "Group subtitle tracks by";
        TimelineGroupTracksByToolbarHint = "This button appears when “{0}” is enabled. Use it to group tracks by layer, actor or style.";
        TimelineEditingHint = "Click a track to target waveform selections. Click its label again to clear it. Drag in empty space and press Enter to insert. Drag a subtitle vertically to change tracks or double-click it to edit text.";
        TimelineAddTrack = "Add track...";
        TimelineShowThumbnails = "Show video thumbnails";
        TimelineThumbnailHeight = "Video thumbnail height (px)";
        ShowTimelineTracks = "Show subtitle tracks above waveform";
        ShowSpeechOnly = "Show speech only (slow to generate)";
        IsolatingSpeechForWaveformX = "Isolating speech for the waveform... {0}";
        IsolatingSpeechForWaveformFailed = "Could not isolate the speech for the waveform - see the tools log";
        SpeechOnlyWaveformReady = "The waveform now shows speech only";
        ShowOnlyWaveform = "Show only waveform";
        ShowOnlySpectrogram = "Show only spectrogram";
        ShowWaveformAndSpectrogram = "Show waveform and spectrogram";
        SpectrogramClassicViridis = "Viridis";
        SpectrogramClassicPlasma = "Plasma";
        SpectrogramClassicInferno = "Inferno";
        SpectrogramClassicTurbo = "Turbo";
        SpectrogramNeon = "Neon";
        SpectrogramGlassline = "Harmonic Traces";
        SpectrogramEmber = "Mel Bands";
        WaveformDrawStyleFancy = "Fancy";
        WaveformDrawStyleRibbon = "Ribbon";
        WaveformDrawStylePens = "Pens";

        SetVideoPositionAndPauseAndSelectSubtitle = "Set video position, pause, and select subtitle";
        SetVideopositionAndPauseAndSelectSubtitleAndCenter = "Set video position, pause, select subtitle, and center";
        SetVideoPositionAndPause = "Set video position and pause";
        SetVideopositionAndPauseAndCenter = "Set video position, pause, and center";
        SetVideoposition = "Set video position";
    }
}