namespace Nikse.SubtitleEdit.Logic.Config.Language;

public class LanguageTranslateSpeech
{
    public string Title { get; set; }
    public string TranslateSpeechDotDotDot { get; set; }
    public string UseOpenSubtitleQuestion { get; set; }
    public string UseOpenTranslationQuestion { get; set; }
    public string UseOpenSubtitle { get; set; }
    public string ListenToVideo { get; set; }
    public string DubUntranslatedLinesQuestion { get; set; }
    public string NoSpeechFound { get; set; }

    public LanguageTranslateSpeech()
    {
        Title = "Translate speech";
        TranslateSpeechDotDotDot = "Translate speech...";
        UseOpenSubtitleQuestion = "Does the open subtitle have what is said in the video?\n\nIf so, it can be translated right away. Otherwise, speech-to-text listens to the video first, and its text replaces the open subtitle.";
        UseOpenTranslationQuestion = "The open subtitle is already translated. Speak that translation?\n\nOtherwise, speech-to-text listens to the video first, and its text replaces the open subtitle.";
        UseOpenSubtitle = "Use open subtitle";
        ListenToVideo = "Listen to video";
        DubUntranslatedLinesQuestion = "Some lines have no translation. Text to speech will read those lines in their original wording. Continue anyway?";
        NoSpeechFound = "Speech-to-text found no speech in the video.";
    }
}
