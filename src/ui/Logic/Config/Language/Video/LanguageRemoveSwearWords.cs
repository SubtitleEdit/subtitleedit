namespace Nikse.SubtitleEdit.Logic.Config.Language.Tools;

public class LanguageRemoveSwearWords
{
    public string Title { get; set; }
    public string RemoveSwearWordsDotDotDot { get; set; }
    public string Intro { get; set; }
    public string FindSwearWords { get; set; }
    public string SpokenLanguage { get; set; }
    public string SpokenLanguageHint { get; set; }
    public string WordListDotDotDot { get; set; }
    public string WordListTitle { get; set; }
    public string WordListInfo { get; set; }
    public string SwearWord { get; set; }
    public string Replacement { get; set; }
    public string MildWord { get; set; }
    public string AddWord { get; set; }
    public string ResetToDefault { get; set; }
    public string ResetToDefaultQuestion { get; set; }
    public string IncludeMildWords { get; set; }
    public string IncludeMildWordsHint { get; set; }
    public string IsolateSpeech { get; set; }
    public string IsolateSpeechHint { get; set; }
    public string KeepBackground { get; set; }
    public string KeepBackgroundHint { get; set; }
    public string StartEarlier { get; set; }
    public string StartEarlierHint { get; set; }
    public string AudioTrack { get; set; }
    public string Mute { get; set; }
    public string Beep { get; set; }
    public string ReplaceWithClonedVoice { get; set; }
    public string ReplaceWithClonedVoiceHint { get; set; }
    public string ForAll { get; set; }
    public string Found { get; set; }
    public string Said { get; set; }
    public string Sentence { get; set; }
    public string Action { get; set; }
    public string ReplacementHint { get; set; }
    public string ClonedVoice { get; set; }
    public string SpeakWholeSentence { get; set; }
    public string SpeakWholeSentenceHint { get; set; }
    public string PlayOriginal { get; set; }
    public string PlayResult { get; set; }
    public string PlayResultHint { get; set; }
    public string AddMarkedAsWord { get; set; }
    public string AddMarkedAsWordHint { get; set; }
    public string MarkedByHand { get; set; }
    public string NothingFoundYet { get; set; }
    public string NothingFoundYetHint { get; set; }
    public string NoneFound { get; set; }
    public string NoneFoundHint { get; set; }
    public string XOfYSelected { get; set; }
    public string FoundXInLanguageY { get; set; }
    public string NoWordListForX { get; set; }
    public string NoSpeechHeard { get; set; }
    public string UpdateSubtitleTextHint { get; set; }
    public string UpdateSubtitleText { get; set; }
    public string SaveVideoDotDotDot { get; set; }
    public string NothingSelected { get; set; }
    public string ReadingAudio { get; set; }
    public string IsolatingSpeech { get; set; }
    public string Listening { get; set; }
    public string SeparatingSpeech { get; set; }
    public string MakingSpeech { get; set; }
    public string SavingVideo { get; set; }
    public string LanguageNotSupportedByEngineX { get; set; }
    public string MutedReplacementsX { get; set; }
    public string ClonedVoiceNoSpeechX { get; set; }
    public string ClonedVoiceStillSwearsX { get; set; }
    public string FailedX { get; set; }
    public string CannotOverwriteInput { get; set; }
    public string NoAudioTrack { get; set; }

    public LanguageRemoveSwearWords()
    {
        Title = "Remove swear words in speech";
        RemoveSwearWordsDotDotDot = "Remove swear words in speech...";
        Intro = "Find the swear words that are said in the video, choose what to do with each one, and save a new video.";
        FindSwearWords = "Find swear words";
        SpokenLanguage = "Spoken language";
        SpokenLanguageHint = "The language decides which word list is used. \"Auto\" finds it from what is said.";
        WordListDotDotDot = "Word list...";
        WordListTitle = "Swear word list";
        WordListInfo = "A * at the end of a word matches any ending. Mild words are only looked for when \"Include mild words\" is on.";
        SwearWord = "Swear word";
        Replacement = "Replacement";
        MildWord = "Mild";
        AddWord = "Add word";
        ResetToDefault = "Reset to default";
        ResetToDefaultQuestion = "Remove your changes to this list?";
        IncludeMildWords = "Include mild words";
        IncludeMildWordsHint = "Also look for words such as \"damn\" and \"hell\"";
        IsolateSpeech = "Isolate speech first";
        IsolateSpeechHint = "Remove music and sound effects before listening for words. Slower, but finds more in noisy videos.";
        KeepBackground = "Keep background sound";
        KeepBackgroundHint = "Music and sound effects go on where a word is removed. When off, there is silence.";
        StartEarlier = "Start earlier (ms)";
        StartEarlierHint = "Cut a little before each found word, so its first sound is not heard. You can also drag the edges in the waveform.";
        AudioTrack = "Audio track";
        Mute = "Mute";
        Beep = "Beep";
        ReplaceWithClonedVoice = "Replace";
        ReplaceWithClonedVoiceHint = "Say something else in the same voice, using voice cloning";
        ForAll = "For all:";
        Found = "Found words";
        Said = "Said";
        Sentence = "Sentence";
        Action = "Action";
        ReplacementHint = "What to say instead";
        ClonedVoice = "Cloned voice";
        SpeakWholeSentence = "Speak the whole sentence";
        SpeakWholeSentenceHint = "Usually sounds more natural than putting one new word into the sentence. When off, only the word is replaced.";
        PlayOriginal = "Play original";
        PlayResult = "Play result";
        PlayResultHint = "Make this change and listen to it";
        AddMarkedAsWord = "Add as swear word";
        AddMarkedAsWordHint = "Drag across a word in the waveform to mark it, then right-click it.";
        MarkedByHand = "(marked by hand)";
        NothingFoundYet = "No words yet";
        NothingFoundYetHint = "Click \"Find swear words\" to listen through the video.";
        NoneFound = "No swear words found";
        NoneFoundHint = "Try another language, include mild words, or isolate the speech first. You can also drag across a word in the waveform and right-click it to add it.";
        XOfYSelected = "{0} of {1} selected";
        FoundXInLanguageY = "Found: {0} ({1})";
        NoWordListForX = "There is no swear word list for \"{0}\". Choose the spoken language, or add words to a list.";
        NoSpeechHeard = "No speech was heard in this audio track.";
        UpdateSubtitleTextHint = "OK updates matching words in the open subtitle. Replace uses your text. Mute and Beep use ***. You can undo the changes.";
        UpdateSubtitleText = "Update subtitle text on OK";
        SaveVideoDotDotDot = "Save video...";
        NothingSelected = "Select at least one word first.";
        ReadingAudio = "Reading audio...";
        IsolatingSpeech = "Isolating speech...";
        Listening = "Listening for words...";
        SeparatingSpeech = "Separating speech from background...";
        MakingSpeech = "Making new speech...";
        SavingVideo = "Saving video...";
        LanguageNotSupportedByEngineX = "{0} cannot speak this language. Choose another voice engine.";
        MutedReplacementsX = "Some cloned speech could not be verified and was muted.\nNumber of muted replacements: {0}\nExamples\n{1}";
        ClonedVoiceNoSpeechX = "No speech was detected in the replacement for \"{0}\". Try another engine, or mute or beep the word.";
        ClonedVoiceStillSwearsX = "The cloned voice kept saying a swear word instead of \"{0}\". Try another engine, or mute or beep the word.";
        FailedX = "Could not remove swear words: {0}";
        CannotOverwriteInput = "Choose another file name - the video being read cannot be overwritten.";
        NoAudioTrack = "The video has no audio track.";
    }
}
