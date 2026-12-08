namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

/// <summary>
/// Decides whether a space goes between two words returned by an online STT engine.
/// Chinese and Japanese are written without spaces, and providers such as Azure
/// MAI-Transcribe return them one character per "word" (issue #17467), so joining
/// every word with a space gave "大 家 好 ，". Korean is written with spaces between
/// words, so Hangul keeps them.
/// </summary>
public static class SttWordJoiner
{
    private const string NoSpaceBefore = ".,!?;:%)]}」』】）》〉…" + "，。！？、；：";
    private const string NoSpaceAfter = "“‘([{「『【（《〈¿¡";

    public static bool NeedsSpace(string previousText, string nextText)
    {
        if (string.IsNullOrEmpty(previousText) || string.IsNullOrEmpty(nextText))
        {
            return false;
        }

        return NeedsSpace(previousText[previousText.Length - 1], nextText[0]);
    }

    public static bool NeedsSpace(char previous, char next)
    {
        if (char.IsWhiteSpace(previous) || char.IsWhiteSpace(next))
        {
            return false;
        }

        if (NoSpaceBefore.Contains(next) || NoSpaceAfter.Contains(previous))
        {
            return false;
        }

        return !IsUnspacedScript(previous) && !IsUnspacedScript(next);
    }

    /// <summary>Han, kana, CJK symbols/punctuation and full-width forms - but not Hangul.</summary>
    internal static bool IsUnspacedScript(char c)
    {
        var v = (int)c;
        return v >= 0x2E80 && v <= 0x2EFF ||   // CJK Radicals Supplement
               v >= 0x3000 && v <= 0x303F ||   // CJK Symbols and Punctuation
               v >= 0x3040 && v <= 0x30FF ||   // Hiragana, Katakana
               v >= 0x31F0 && v <= 0x31FF ||   // Katakana Phonetic Extensions
               v >= 0x3400 && v <= 0x4DBF ||   // CJK Unified Ideographs Extension A
               v >= 0x4E00 && v <= 0x9FFF ||   // CJK Unified Ideographs
               v >= 0xF900 && v <= 0xFAFF ||   // CJK Compatibility Ideographs
               v >= 0xFE30 && v <= 0xFE4F ||   // CJK Compatibility Forms
               v >= 0xFF00 && v <= 0xFF60 ||   // Full-width ASCII forms and punctuation
               v >= 0xFF61 && v <= 0xFF9F;     // Half-width katakana
    }
}
