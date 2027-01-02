using System;

namespace Nikse.SubtitleEdit.Logic.Config.Language.Tools;

public class LanguageVideo
{
    public LanguageBurnIn BurnIn { get; set; } = new();
    public LanguageTransparentVideo VideoTransparent { get; set; } = new();
    public LanguageAudioToText AudioToText { get; set; } = new();
    public LanguageTextToSpeech TextToSpeech { get; set; } = new();
    public LanguageShotChanges ShotChanges { get; set; } = new();
    public LanguageChapters Chapters { get; set; } = new();
    public LanguageVideoOcr VideoOcr { get; set; } = new();
    public LanguageRemoveBurnedIn RemoveBurnedIn { get; set; } = new();
    public LanguageBackgroundMusic BackgroundMusic { get; set; } = new();
    public LanguageRemoveSwearWords RemoveSwearWords { get; set; } = new();
    public LanguageTranslateSpeech TranslateSpeech { get; set; } = new();
    public string GoToVideoPosition { get; set; }
    public string GoToVideoPositionDotDotDot { get; set; }
    public string GenerateBlankVideoDotDotDot { get; set; }
    public string GenerateBlankVideoTitle { get; set; }
    public string ReEncodeVideoForBetterSubtitlingTitle { get; set; }
    public string ReEncodeVideoForBetterSubtitlingDotDotDot { get; set; }
    public string OpenSecondarySubtitleOnVideoPlayerDotDotDot { get; set; }
    public string OpenSecondarySubtitleOnVideoPlayer { get; set; }
    public string RemoveSecondarySubtitleOnVideoPlayer { get; set; }
    public string EditSecondarySubtitleSettings { get; set; }
    public string EditSecondarySubtitleSettingsDotDotDot { get; set; }
    public string SecondarySubtitleRememberSettings { get; set; }
    public string SecondarySubtitleDoNotShowAgain { get; set; }
    public string SecondarySubtitleJustifyLines { get; set; }
    public string OpenRecentVideo { get; set; }
    public string ClearRecentVideos { get; set; }
    public string CutVideoTitle { get; set; }
    public string CutVideoDotDotDot { get; set; }
    public string RemuxVideoTitle { get; set; }
    public string RemuxVideoDotDotDot { get; set; }
    public string RemuxVideoInputVideo { get; set; }
    public string RemuxVideoMultipleTracksRequiresMkv { get; set; }
    public string RemuxVideoOutputFormat { get; set; }
    public string RemuxVideoOutputFile { get; set; }
    public string RemuxVideoRemuxing { get; set; }
    public string RemuxVideoFinalizing { get; set; }
    public string RemuxVideoCompleted { get; set; }
    public string RemuxVideoFailed { get; set; }
    public string RemuxVideoPleaseSelectBoth { get; set; }
    public string RemuxVideoAssRequiresMkv { get; set; }
    public string RemuxVideoSccRequiresMov { get; set; }
    public string RemuxVideoSccNotWithWebM { get; set; }
    public string DvdOutputType { get; set; }
    public string DvdIsoImage { get; set; }
    public string DvdBoth { get; set; }
    public string DvdVolumeLabel { get; set; }
    public string DvdIsoFileName { get; set; }
    public string DvdStandard { get; set; }
    public string DvdAspect { get; set; }
    public string DvdSize { get; set; }
    public string DvdChapters { get; set; }
    public string DvdCopyVideo { get; set; }
    public string DvdCopyVideoErrorX { get; set; }
    public string DvdNtscHint { get; set; }
    public string DvdPalHint { get; set; }
    public string CreateDvd { get; set; }
    public string DvdCreatedTitle { get; set; }
    public string DvdDiscUsage { get; set; }
    public string DvdFiles { get; set; }
    public string DvdImageContents { get; set; }
    public string DvdCreated { get; set; }
    public string RemuxVideoDvdHint { get; set; }
    public string RemuxVideoMpgMaxTwoCaptionTracks { get; set; }
    public string RemuxVideoMccRequiresMpg { get; set; }
    public string RemuxVideoMpgReencodeVideoX { get; set; }
    public string RemuxVideoFileHasNoAudioX { get; set; }
    public string RemuxVideoAddingClosedCaptions { get; set; }
    public string RemuxVideoSelectAudioTrack { get; set; }
    public string RemuxVideoSelectAudioTrackFor { get; set; }
    public string RemuxVideoSelectAudioTrackPrompt { get; set; }
    public string RemuxVideoVideoFile { get; set; }
    public string RemuxVideoAudioFile { get; set; }
    public string RemuxVideoAudioFiles { get; set; }
    public string RemuxVideoSubtitleFiles { get; set; }
    public string RemuxVideoSelectAudioTrackDotDotDot { get; set; }
    public string RemuxVideoFilesX { get; set; }
    public string RemuxVideoMixAudio { get; set; }
    public string RemuxVideoVolumePercent { get; set; }
    public string RemuxVideoVolumeX { get; set; }
    public string RemuxVideoFastStart { get; set; }
    public string RemuxVideoSubtitlesAs { get; set; }
    public string RemuxVideoSubtitlesAsTracks { get; set; }
    public string RemuxVideoSubtitlesAsCaptions { get; set; }
    public string RemuxVideoGenerateCea708 { get; set; }
    public string RemuxVideoMp4CaptionsHint { get; set; }
    public string RemuxVideoMp4MaxTwoCaptionTracks { get; set; }
    public string RemuxVideoMp4CaptionsNeedH264X { get; set; }
    public string RemuxVideoCaptionOffset { get; set; }
    public string RemuxVideoCaptionOffsetHint { get; set; }
    public string EmbedSubtitlesDotDotDot { get; set; }
    public string SyncAudioTrackDotDotDot { get; set; }
    public string SyncAudioTrackTitle { get; set; }
    public string SyncAudioTrackAudioTrack { get; set; }
    public string SyncAudioTrackOffset { get; set; }
    public string SyncAudioTrackHint { get; set; }
    public string SyncAudioTrackPreviewNeedsMpv { get; set; }
    public string SyncAudioTrackNoAudio { get; set; }
    public string SyncAudioTrackSaveVideoDotDotDot { get; set; }
    public string SyncAudioTrackSaving { get; set; }
    public string SyncToAudioDotDotDot { get; set; }
    public string SyncToAudioTitle { get; set; }
    public string SyncToAudioReference { get; set; }
    public string SyncToAudioReferenceAudio { get; set; }
    public string SyncToAudioReferenceSubtitle { get; set; }
    public string SyncToAudioPickReferenceSubtitle { get; set; }
    public string SyncToAudioNoReferenceSubtitle { get; set; }
    public string SyncToAudioMaxOffsetSeconds { get; set; }
    public string SyncToAudioTryFrameRates { get; set; }
    public string SyncToAudioResult { get; set; }
    public string SyncToAudioAnalyze { get; set; }
    public string SyncToAudioAnalyzing { get; set; }
    public string SyncToAudioResultOffsetX { get; set; }
    public string SyncToAudioResultFrameRateXToY { get; set; }
    public string SyncToAudioResultFrameRateUnchanged { get; set; }
    public string SyncToAudioResultConfidenceX { get; set; }
    public string SyncToAudioLowConfidence { get; set; }
    public string SyncToAudioNoWaveform { get; set; }
    public string SyncToAudioNoLines { get; set; }
    public string SyncToAudioNoSpeechFound { get; set; }
    public string SyncToAudioReferenceSubtitleEmpty { get; set; }
    public string SyncToAudioHint { get; set; }
    public string SyncToAudioAppliedX { get; set; }
    public string GenerateTimeCodes { get; set; }
    public string CheckeredImage { get; set; }
    public string PromptForFfmpegParamsAndGenerate { get; set; }
    public string CutVideoCutSegments { get; set; }
    public string CutVideoMergeSegments { get; set; }
    public string CutVideoSplitSegments { get; set; }
    public string CutVideoAlsoCutSubtitle { get; set; }
    public string CutVideoSubtitleFileGeneratedX { get; set; }
    public string CutVideoTransition { get; set; }
    public string CutVideoTransitionDurationSeconds { get; set; }
    public string CutVideoFadeInSeconds { get; set; }
    public string CutVideoFadeOutSeconds { get; set; }
    public string CutVideoPreviewTransition { get; set; }
    public string CutVideoPreviewTransitionTitle { get; set; }
    public string CutVideoPreviewNeedsJoin { get; set; }
    public string CutVideoTransitionInfoX { get; set; }
    public string CutVideoTransitionFade { get; set; }
    public string CutVideoTransitionFadeBlack { get; set; }
    public string CutVideoTransitionFadeWhite { get; set; }
    public string CutVideoTransitionFadeGrays { get; set; }
    public string CutVideoTransitionDissolve { get; set; }
    public string CutVideoTransitionWipeLeft { get; set; }
    public string CutVideoTransitionWipeRight { get; set; }
    public string CutVideoTransitionWipeUp { get; set; }
    public string CutVideoTransitionWipeDown { get; set; }
    public string CutVideoTransitionSlideLeft { get; set; }
    public string CutVideoTransitionSlideRight { get; set; }
    public string CutVideoTransitionSlideUp { get; set; }
    public string CutVideoTransitionSlideDown { get; set; }
    public string CutVideoTransitionSmoothLeft { get; set; }
    public string CutVideoTransitionSmoothRight { get; set; }
    public string CutVideoTransitionCircleOpen { get; set; }
    public string CutVideoTransitionCircleClose { get; set; }
    public string CutVideoTransitionRadial { get; set; }
    public string CutVideoTransitionPixelize { get; set; }
    public string CutVideoTransitionBlur { get; set; }
    public string CutVideoSegments { get; set; }
    public string CutVideoTransitions { get; set; }
    public string CutVideoCutType { get; set; }
    public string CutNoSegmentsAdded { get; set; }
    public string CutNoSegmentsAddedDetails { get; set; }
    public string CutDiscardSegments { get; set; }
    public string ImportCurrentSubtitle { get; set; }
    public string AddRemoveEmbeddedSubtitlesTitle { get; set; }
    public string AddRemoveEmbeddedSubtitlesMp4Title { get; set; }
    public string AddCurrentSubtitle { get; set; }
    public string EmbeddedTrackNoSubtitlesFoundMessage { get; set; }
    public string EmbeddedTrackNoTracksTitle { get; set; }
    public string EmbeddedTrackNoTracksMessage { get; set; }
    public string EmbeddedTrackUnableToGenerateTitle { get; set; }
    public string EmbeddedTrackUnableToGenerateMessage { get; set; }
    public string EmbeddedTrackPreviewUnavailableTitle { get; set; }
    public string EmbeddedTrackPreviewUnavailableMessage { get; set; }
    public string EmbeddedTrackGeneratingVideoXY { get; set; }
    public string EmbeddedTrackGeneratingVideo { get; set; }
    public string Mp4FilesFilter { get; set; }
    public string EmbeddedTracksPickVideoHint { get; set; }
    public string EmbeddedTracks { get; set; }
    public string ViewMatroskaTrackX { get; set; }
    public string ResolutionSeparator { get; set; }
    public string OpenFromUrlTitle { get; set; }
    public string OpenFromUrlOpenOnline { get; set; }
    public string OpenFromUrlOpenOnlineDescription { get; set; }
    public string OpenFromUrlOpenOnlineNote { get; set; }
    public string OpenFromUrlDownloadAndOpen { get; set; }
    public string OpenFromUrlDownloadAndOpenDescription { get; set; }
    public string OpenFromUrlDownloadAndOpenNote { get; set; }
    public string OpenFromUrlDownloadingTitle { get; set; }
    public string OpenFromUrlDownloadSubtitles { get; set; }
    public string OpenFromUrlDownloadVideo { get; set; }
    public string OpenFromUrlIncludeAutoGeneratedSubtitles { get; set; }
    public string OpenFromUrlCookiesFromBrowser { get; set; }
    public string OpenFromUrlCookiesFromBrowserHint { get; set; }
    public string OpenFromUrlBotCheckHint { get; set; }
    public string OpenFromUrlBotCheckHintWithBrowserX { get; set; }
    public string AssaStyleWillBeUsed { get; set; }
    public string PickOnlineSubtitleTitle { get; set; }
    public string OutputSettingsTitle { get; set; }
    public string OutputFileNameSuffix { get; set; }
    public string OutputFileNameExampleX { get; set; }
    public string OutputFileNameSuffixInvalid { get; set; }
    public string TtsCrispAsrSettingsTitle { get; set; }
    public string TtsDownloadEngineTitle { get; set; }
    public string IndexTts25LicenseTitle { get; set; }
    public string IndexTts25LicenseHeader { get; set; }
    public string IndexTts25LicenseIntro { get; set; }
    public string IndexTts25LicenseReadFullText { get; set; }
    public string IndexTts25LicenseModelPage { get; set; }
    public string IndexTts25LicenseAcceptCheckBox { get; set; }
    public string IndexTts25LicenseAcceptAndDownload { get; set; }
    public string IndexTts25LicenseDeclined { get; set; }
    public string IndexTts25SettingsTitle { get; set; }
    public string IndexTts25Emotion { get; set; }
    public string IndexTts25EmotionStrength { get; set; }
    public string PickOnlineSubtitleFetching { get; set; }
    public string OpenFromUrlLoadingVideo { get; set; }
    public string OpenFromUrlStillLoadingVideo { get; set; }
    public string PickOnlineSubtitleNoneFound { get; set; }
    public string ForcedAligner { get; set; }
    public string PostProcessing { get; set; }
    public string ToggleCurrentSubtitleWhilePlaying { get; set; }
    public string ToggleSubtitlesOnVideoPlayer { get; set; }
    public string SubtitlesOnVideoPlayerOn { get; set; }
    public string SubtitlesOnVideoPlayerOff { get; set; }
    public string CycleVideoFlip { get; set; }
    public string VideoFlipOff { get; set; }
    public string VideoFlipHorizontal { get; set; }
    public string VideoFlipVertical { get; set; }
    public string VideoFlipHorizontalAndVertical { get; set; }
    public string VideoFlipRequiresMpv { get; set; }
    public string OnlyMkvCanSupportEmbeddedSubtitleEditing { get; set; }
    public string ReEncodeInfo { get; set; }
    public string ReEncodeGeneratingVideoX { get; set; }
    public string ReEncodeGeneratingVideoXofY { get; set; }
    public string ReEncodeUnableToGenerateVideo { get; set; }
    public string ReEncodeOutputVideoFileNotGenerated { get; set; }
    public string ReEncodeGeneratingDone { get; set; }
    public string ReEncodeGeneratedFilesX { get; set; }
    public string ReEncodeFfmpegParameters { get; set; }
    public string AnalyzingVideoX { get; set; }
    public string AnalyzingVideoXofY { get; set; }
    public string BackgroundImageFileNotSelected { get; set; }
    public string BackgroundImageFileDoesNotExistX { get; set; }
    public string Voices { get; set; }
    public string Presets { get; set; }
    public string TalkerX { get; set; }
    public string BaseModel { get; set; }
    public string TurboModel { get; set; }
    public string TtsEngineNotInstalled { get; set; }
    public string TtsEngineUpdateAvailable { get; set; }
    public string TtsEngineTooOldUpdateRequired { get; set; }
    public string TtsEngineChatterboxCapable { get; set; }

    public LanguageVideo()
    {
        GoToVideoPosition = "Go to video position";
        GoToVideoPositionDotDotDot = "Go to video position...";
        GenerateBlankVideoTitle = "Generate blank video";
        GenerateBlankVideoDotDotDot = "Generate blank video...";
        ReEncodeVideoForBetterSubtitlingTitle = "Re-encode video for better subtitling";
        ReEncodeVideoForBetterSubtitlingDotDotDot = "Re-encode video for better subtitling...";
        OpenSecondarySubtitleOnVideoPlayer = "Second subtitle file (on video player)";
        OpenSecondarySubtitleOnVideoPlayerDotDotDot = "Open second subtitle file...";
        RemoveSecondarySubtitleOnVideoPlayer = "Remove second subtitle file";
        EditSecondarySubtitleSettings = "Edit second subtitle settings";
        EditSecondarySubtitleSettingsDotDotDot = "Edit second subtitle settings...";
        SecondarySubtitleRememberSettings = "Remember these settings";
        SecondarySubtitleDoNotShowAgain = "Do not show this dialog again";
        SecondarySubtitleJustifyLines = "Justify lines";
        OpenRecentVideo = "Open recent video";
        ClearRecentVideos = "Clear recent videos";
        CutVideoTitle = "Cut video";
        CutVideoDotDotDot = "Cut video...";
        RemuxVideoTitle = "Remux video";
        RemuxVideoDotDotDot = "Remux video...";
        RemuxVideoInputVideo = "Input video:";
        RemuxVideoMultipleTracksRequiresMkv = "Multiple audio or subtitle tracks require the MKV container. Output format has been automatically switched to .mkv.";
        RemuxVideoOutputFormat = "Output format:";
        RemuxVideoOutputFile = "Output file:";
        RemuxVideoRemuxing = "Remuxing video and audio...";
        RemuxVideoFinalizing = "Finalizing output file (moving index to the start)...";
        RemuxVideoCompleted = "Video remuxed successfully.";
        RemuxVideoFailed = "Failed to remux video.";
        RemuxVideoPleaseSelectBoth = "Please select both video and audio files.";
        RemuxVideoAssRequiresMkv = "ASS/SSA subtitles require the MKV container to preserve all formatting and styles.";
        RemuxVideoSccRequiresMov = "Output switched to .mov for a QuickTime CEA-608 track. To embed captions in MP4 instead, select .mp4 and choose CEA-608 in video (SEI) before adding the SCC file.";
        RemuxVideoSccNotWithWebM = "Scenarist (.scc) closed captions need the MOV container, which cannot hold the VP9/AV1 video of a .webm file. Remove the .scc file or convert it to another subtitle format.";
        DvdOutputType = "Output type";
        DvdIsoImage = "ISO image";
        DvdBoth = "VIDEO_TS + ISO";
        DvdVolumeLabel = "Volume label";
        DvdIsoFileName = "ISO filename";
        DvdStandard = "Video standard";
        DvdAspect = "Aspect ratio";
        DvdSize = "Disc capacity";
        DvdChapters = "Add chapters every 5 minutes";
        DvdCopyVideo = "Skip video encoding (requires DVD-compatible MPEG-2)";
        DvdCopyVideoErrorX = "Skipping video encoding requires DVD-compatible MPEG-2. Detected video codec: {0}. Clear the “Skip video encoding” checkbox to convert the video.";
        DvdNtscHint = "Creates a single DVD title. Add up to two subtitle files for Line 21 (CC1 and CC3). Audio is converted to stereo AC-3.";
        DvdPalHint = "Creates a single DVD title with stereo AC-3 audio. Remove subtitle files for PAL or select NTSC for Line 21 captions.";
        CreateDvd = "Create DVD";
        DvdCreatedTitle = "DVD created";
        DvdDiscUsage = "Disc usage";
        DvdFiles = "Output files";
        DvdImageContents = "Inside the ISO";
        DvdCreated = "DVD created. Open the output folder to view the result.";
        RemuxVideoDvdHint = "DVD Line 21 embeds CEA-608 in NTSC MPEG-2 video (29.97 fps). M2V is video only. Enable the caption fields when authoring the DVD.";
        RemuxVideoMpgMaxTwoCaptionTracks = "MPEG-2 video holds at most two closed caption tracks (CC1 and CC3) - remove subtitle files so that one or two are left.";
        RemuxVideoMccRequiresMpg = "Output switched to .mpg for MPEG-2 closed captions. To embed captions in MP4 instead, select .mp4 and choose CEA-608 in video (SEI) before adding the MCC file.";
        RemuxVideoFileHasNoAudioX = "\"{0}\" has no audio track, so it cannot be used as an audio source.";
        RemuxVideoMpgReencodeVideoX = "This output needs MPEG-2 video, and the video is {0}. Re-encode the video to MPEG-2? This takes longer and lowers the quality a little.";
        RemuxVideoAddingClosedCaptions = "Adding closed captions...";
        RemuxVideoSelectAudioTrack = "Select audio track";
        RemuxVideoSelectAudioTrackFor = "Select audio track for {0}";
        RemuxVideoSelectAudioTrackPrompt = "The file \"{0}\" contains {1} audio tracks. Please select the audio track to remux:";
        RemuxVideoVideoFile = "video";
        RemuxVideoAudioFile = "audio";
        RemuxVideoAudioFiles = "Audio files:";
        RemuxVideoSubtitleFiles = "Subtitle files (optional):";
        RemuxVideoSelectAudioTrackDotDotDot = "Select audio track...";
        RemuxVideoFilesX = "{0} files";
        RemuxVideoMixAudio = "Mix audio into one track";
        RemuxVideoVolumePercent = "Volume %:";
        RemuxVideoVolumeX = "Volume {0}%";
        RemuxVideoFastStart = "Optimize for web streaming (move index to front - slower)";
        RemuxVideoSubtitlesAs = "Subtitles as:";
        RemuxVideoSubtitlesAsTracks = "Subtitle tracks (mov_text)";
        RemuxVideoSubtitlesAsCaptions = "CEA-608 in video (SEI)";
        RemuxVideoGenerateCea708 = "Generate CEA-708 from CEA-608";
        RemuxVideoMp4CaptionsHint = "Captions replace existing captions in the H.264/H.265 video. The first file supplies CC1 and an optional second file supplies CC3. MCC files can also include CEA-708.";
        RemuxVideoMp4MaxTwoCaptionTracks = "Closed captions in the video hold at most two tracks (CC1 and CC3) - remove subtitle files so that one or two are left.";
        RemuxVideoMp4CaptionsNeedH264X = "Closed captions in an .mp4 file need H.264 or H.265 video, and the video is {0}. Choose subtitle tracks instead, or the .mpg output.";
        RemuxVideoCaptionOffset = "Caption offset:";
        RemuxVideoCaptionOffsetHint = "Taken off the caption times. Broadcast .scc/.mcc files often start at 01:00:00:00 while the video starts at zero - the offset is suggested when the first caption lies past the end of the video.";
        EmbedSubtitlesDotDotDot = "Add/remove embedded subtitles...";
        SyncAudioTrackDotDotDot = "Sync audio track...";
        SyncAudioTrackTitle = "Sync audio track";
        SyncAudioTrackAudioTrack = "Audio track";
        SyncAudioTrackOffset = "Offset (ms)";
        SyncAudioTrackHint = "Positive values play the audio later, negative values earlier. The saved video is a copy with only this track moved - nothing is re-encoded.";
        SyncAudioTrackPreviewNeedsMpv = "The live preview of the offset needs the mpv video player (Options > Settings > Video) - the saved video gets the offset all the same.";
        SyncAudioTrackNoAudio = "The video has no audio track.";
        SyncAudioTrackSaveVideoDotDotDot = "Save video...";
        SyncAudioTrackSaving = "Saving video...";
        SyncToAudioDotDotDot = "Sync subtitle to audio...";
        SyncToAudioTitle = "Sync subtitle to audio";
        SyncToAudioReference = "Sync against";
        SyncToAudioReferenceAudio = "Speech in the video's audio (from the waveform)";
        SyncToAudioReferenceSubtitle = "Another subtitle file that is already in sync";
        SyncToAudioPickReferenceSubtitle = "Pick the subtitle file to sync against";
        SyncToAudioNoReferenceSubtitle = "No file chosen";
        SyncToAudioMaxOffsetSeconds = "Max offset (seconds)";
        SyncToAudioTryFrameRates = "Also try frame rate conversions (23.976, 24, 25, 29.97, 30)";
        SyncToAudioResult = "Result";
        SyncToAudioAnalyze = "Analyze";
        SyncToAudioAnalyzing = "Analyzing...";
        SyncToAudioResultOffsetX = "Offset: {0}";
        SyncToAudioResultFrameRateXToY = "Frame rate: {0} → {1}";
        SyncToAudioResultFrameRateUnchanged = "Frame rate: unchanged";
        SyncToAudioResultConfidenceX = "Confidence: {0}%";
        SyncToAudioLowConfidence = "Low confidence - the subtitle may belong to another cut of the video, or the audio may be mostly music. Check a few lines before saving.";
        SyncToAudioNoWaveform = "The audio can only be used once the waveform has been generated - sync against another subtitle file, or generate the waveform first.";
        SyncToAudioNoLines = "The subtitle has no lines.";
        SyncToAudioNoSpeechFound = "No speech could be told from silence in the audio.";
        SyncToAudioReferenceSubtitleEmpty = "The reference subtitle has no lines.";
        SyncToAudioHint = "Finds one offset for the whole subtitle (and a frame rate mismatch, if any) by matching when text is shown against when someone speaks. A subtitle that is out of sync differently in different parts needs Point sync or Improve time codes instead.";
        SyncToAudioAppliedX = "Sync subtitle to audio: {0}";
        GenerateTimeCodes = "Generate time codes";
        CheckeredImage = "Checkered image";
        PromptForFfmpegParamsAndGenerate = "Prompt for ffmpeg parameters and generate";
        CutVideoCutSegments = "Cut segments";
        CutVideoMergeSegments = "Merge segments";
        CutVideoSplitSegments = "Save segments individually";
        CutVideoAlsoCutSubtitle = "Also cut subtitle";
        CutVideoSubtitleFileGeneratedX = "Subtitle file generated: {0}";
        CutVideoTransition = "Transition between segments";
        CutVideoTransitionDurationSeconds = "Duration (seconds)";
        CutVideoFadeInSeconds = "Fade from black at start (seconds)";
        CutVideoFadeOutSeconds = "Fade to black at end (seconds)";
        CutVideoPreviewTransition = "Preview transition";
        CutVideoPreviewTransitionTitle = "Transition preview";
        CutVideoPreviewNeedsJoin = "There is no join to preview - add at least two segments to merge, or a segment to cut out of the middle.";
        CutVideoTransitionInfoX = "Each transition overlaps the parts it joins, so the output gets {0} seconds shorter per join. A cut subtitle is re-timed to match.";
        CutVideoTransitionFade = "Fade";
        CutVideoTransitionFadeBlack = "Fade through black";
        CutVideoTransitionFadeWhite = "Fade through white";
        CutVideoTransitionFadeGrays = "Fade through gray";
        CutVideoTransitionDissolve = "Dissolve";
        CutVideoTransitionWipeLeft = "Wipe left";
        CutVideoTransitionWipeRight = "Wipe right";
        CutVideoTransitionWipeUp = "Wipe up";
        CutVideoTransitionWipeDown = "Wipe down";
        CutVideoTransitionSlideLeft = "Slide left";
        CutVideoTransitionSlideRight = "Slide right";
        CutVideoTransitionSlideUp = "Slide up";
        CutVideoTransitionSlideDown = "Slide down";
        CutVideoTransitionSmoothLeft = "Smooth left";
        CutVideoTransitionSmoothRight = "Smooth right";
        CutVideoTransitionCircleOpen = "Circle open";
        CutVideoTransitionCircleClose = "Circle close";
        CutVideoTransitionRadial = "Radial";
        CutVideoTransitionPixelize = "Pixelize";
        CutVideoTransitionBlur = "Blur";
        CutVideoSegments = "Segments";
        CutVideoTransitions = "Transitions";
        CutVideoCutType = "Cut type";
        CutNoSegmentsAdded = "No segments added";
        CutNoSegmentsAddedDetails = "Add one or more segments - e.g. via the waveform";
        CutDiscardSegments = "Are you sure you want to discard segments and close window? All segments will be lost.";

        ImportCurrentSubtitle = "Import current subtitle";
        AddRemoveEmbeddedSubtitlesTitle = "Add/remove embedded subtitles";
        AddRemoveEmbeddedSubtitlesMp4Title = "Add/remove embedded subtitles (MP4)";
        AddCurrentSubtitle = "Add current subtitle";
        EmbeddedTrackNoSubtitlesFoundMessage = "The selected subtitle file does not contain any subtitles.";
        EmbeddedTrackNoTracksTitle = "No tracks added";
        EmbeddedTrackNoTracksMessage = "Add one or more subtitle tracks, or load a video that already has embedded subtitles.";
        EmbeddedTrackUnableToGenerateTitle = "Unable to generate video";
        EmbeddedTrackUnableToGenerateMessage = "Output video file not generated: {0}{1}Parameters: {2}";
        EmbeddedTrackPreviewUnavailableTitle = "Preview not available";
        EmbeddedTrackPreviewUnavailableMessage = "Could not extract the selected subtitle stream. The codec may not be a text format that ffmpeg can convert to SRT (e.g. bitmap-based subtitles).";
        EmbeddedTrackGeneratingVideoXY = "Generating video... {0}%     {1}";
        EmbeddedTrackGeneratingVideo = "Generating video...";
        Mp4FilesFilter = "MP4 files";
        EmbeddedTracksPickVideoHint = "Choose a video file, or drop one here, to see its subtitle tracks.";
        EmbeddedTracks = "Tracks";
        ViewMatroskaTrackX = "View Matroska track - {0}";
        ResolutionSeparator = "×";
        OpenFromUrlTitle = "Open video file from URL";
        OpenFromUrlOpenOnline = "Open online";
        OpenFromUrlOpenOnlineDescription = "Stream the video directly. Fastest start.";
        OpenFromUrlOpenOnlineNote = "Speech-to-text and waveform spikes are not available in this mode.";
        OpenFromUrlDownloadAndOpen = "Download and open";
        OpenFromUrlDownloadAndOpenDescription = "Save the video locally, then open it.";
        OpenFromUrlDownloadAndOpenNote = "Required for speech-to-text and waveform spikes.";
        OpenFromUrlDownloadingTitle = "Downloading video";
        OpenFromUrlDownloadSubtitles = "Download subtitles";
        OpenFromUrlDownloadVideo = "Download video";
        OpenFromUrlIncludeAutoGeneratedSubtitles = "Include auto-generated subtitles (original language)";
        OpenFromUrlCookiesFromBrowser = "Cookies from browser";
        OpenFromUrlCookiesFromBrowserHint = "Send the cookies of a browser where you are signed in to YouTube - needed when YouTube asks to confirm you are not a bot.";
        OpenFromUrlBotCheckHint = "YouTube wants to confirm you are not a bot. Sign in to YouTube in your browser, then pick that browser in \"Cookies from browser\" in the \"Open video file from URL\" window and try again (Firefox works best). Turning off a VPN can also help.";
        OpenFromUrlBotCheckHintWithBrowserX = "YouTube still wants to confirm you are not a bot. Make sure you are signed in to YouTube in {0}. Chrome and Edge on Windows often block reading their cookies - close the browser first, or try Firefox.";
        PickOnlineSubtitleTitle = "Pick subtitle to download";
        PickOnlineSubtitleFetching = "Downloading subtitles...";
        OpenFromUrlLoadingVideo = "Loading online video...";
        OpenFromUrlStillLoadingVideo = "The online video is still not loaded - it may be unavailable.";
        PickOnlineSubtitleNoneFound = "No subtitles found for this URL.";
        ForcedAligner = "Forced aligner";
        PostProcessing = "Post-processing...";
        ToggleCurrentSubtitleWhilePlaying = "Toggle current subtitle while playing";
        ToggleSubtitlesOnVideoPlayer = "Toggle subtitles on video player";
        SubtitlesOnVideoPlayerOn = "Subtitles on video player: on";
        SubtitlesOnVideoPlayerOff = "Subtitles on video player: off";
        CycleVideoFlip = "Cycle video flip (mpv)";
        VideoFlipOff = "Video flip: off";
        VideoFlipHorizontal = "Video flip: horizontal (mirror)";
        VideoFlipVertical = "Video flip: vertical";
        VideoFlipHorizontalAndVertical = "Video flip: horizontal and vertical";
        VideoFlipRequiresMpv = "Video flip needs the mpv video player.";
        OnlyMkvCanSupportEmbeddedSubtitleEditing = "Only Matroska (.mkv, .webm) files are supported for editing embedded subtitles.";
        ReEncodeInfo = "Re-encoding can make subtitling smoother:" + Environment.NewLine +
                       "• Smaller resolution (high resolutions make subtitling slow)" + Environment.NewLine +
                       "• Re-encode the video to H.264 + yuv420p makes it more compatible" + Environment.NewLine +
                       "• Optimized for fast seeking";
        ReEncodeGeneratingVideoX = "Generating video... {0}%     {1}";
        ReEncodeGeneratingVideoXofY = "Generating video {0}/{1}... {2}%     {3}";
        ReEncodeUnableToGenerateVideo = "Unable to generate video";
        ReEncodeOutputVideoFileNotGenerated = "Output video file not generated: {0}" + Environment.NewLine + "Parameters: {1}";
        ReEncodeGeneratingDone = "Generating done";
        ReEncodeGeneratedFilesX = "Generated files ({0}):";
        ReEncodeFfmpegParameters = "ffmpeg parameters";
        AnalyzingVideoX = "Analyzing video... {0}%     {1}";
        AnalyzingVideoXofY = "Analyzing video {0}/{1}... {2}%     {3}";
        BackgroundImageFileNotSelected = "Background image file not selected";
        BackgroundImageFileDoesNotExistX = "Background image file does not exist: {0}";
        AssaStyleWillBeUsed = "Current ASSA style will be used" + Environment.NewLine + Environment.NewLine +
                              "Change subtitle format if" + Environment.NewLine +
                              "you want to set styles here";
        Voices = "Voices";
        Presets = "Presets";
        TalkerX = "Talker {0}";
        BaseModel = "Base model";
        TurboModel = "Turbo model";
        TtsEngineNotInstalled = "{0} not installed";
        TtsEngineUpdateAvailable = "{0} - update available";
        TtsEngineTooOldUpdateRequired = "{0} too old - update required";
        TtsEngineChatterboxCapable = "{0} (Chatterbox-capable)";
        OutputSettingsTitle = "Output settings";
        OutputFileNameSuffix = "File name suffix";
        OutputFileNameExampleX = "Example: {0}";
        OutputFileNameSuffixInvalid = "The file name suffix contains characters that are not allowed in file names.";
        TtsCrispAsrSettingsTitle = "{0} (CrispASR) settings";
        TtsDownloadEngineTitle = "TTS - Download engine";
        IndexTts25LicenseTitle = "IndexTTS 2.5 - model license";
        IndexTts25LicenseHeader = "The IndexTTS 2.5 model has its own license";
        IndexTts25LicenseIntro = "The audio.cpp engine is Apache-2.0, but the IndexTTS 2.5 model weights are licensed by bilibili under terms that are not open source. Please read the main points before downloading.";
        IndexTts25LicenseReadFullText = "Read the full license";
        IndexTts25LicenseModelPage = "Model page";
        IndexTts25LicenseAcceptCheckBox = "I have read and accept the bilibili Model Use License Agreement";
        IndexTts25LicenseAcceptAndDownload = "Accept and download";
        IndexTts25LicenseDeclined = "IndexTTS 2.5 cannot be used until the model license is accepted.";
        IndexTts25SettingsTitle = "IndexTTS 2.5 (audio.cpp) settings";
        IndexTts25Emotion = "Emotion";
        IndexTts25EmotionStrength = "Emotion strength";
    }
}