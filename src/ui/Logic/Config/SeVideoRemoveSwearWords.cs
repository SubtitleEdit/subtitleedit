using Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

namespace Nikse.SubtitleEdit.Logic.Config;

/// <summary>Video &gt; More &gt; Remove swear words in speech.</summary>
public class SeVideoRemoveSwearWords
{
    /// <summary>Two-letter code of the word list to use; empty finds the language from what is said.</summary>
    public string Language { get; set; }

    /// <summary>What a newly found word gets (a <see cref="SwearWordAction"/> name).</summary>
    public string Action { get; set; }

    public bool IncludeMildWords { get; set; }

    /// <summary>Run speech-to-text on the speech alone; slower, but hears more in a noisy film.</summary>
    public bool IsolateSpeech { get; set; }

    /// <summary>Let music and effects go on under a removed word, instead of leaving silence.</summary>
    public bool KeepBackground { get; set; }

    /// <summary>
    /// How much before the found time a word is cut. Speech-to-text only tells the time to within
    /// 80 ms, mostly late, so with nothing here the first sound of a word can still be heard.
    /// </summary>
    public int StartEarlierMilliseconds { get; set; }

    /// <summary>Name of the text-to-speech engine that clones the voice; empty picks one.</summary>
    public string VoiceEngine { get; set; }

    /// <summary>Speak the whole sentence anew, rather than only the replaced word.</summary>
    public bool SpeakWholeSentence { get; set; }

    public SeVideoRemoveSwearWords()
    {
        Language = string.Empty;
        Action = nameof(SwearWordAction.Mute);
        KeepBackground = true;
        StartEarlierMilliseconds = 60;
        VoiceEngine = string.Empty;
        SpeakWholeSentence = true;
    }
}
