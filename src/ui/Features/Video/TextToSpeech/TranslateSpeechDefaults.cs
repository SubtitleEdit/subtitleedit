using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech;

/// <summary>What Text to Speech starts on when a video is dubbed into another language (Video &gt; More &gt; Translate speech).</summary>
internal static class TranslateSpeechDefaults
{
    /// <summary>
    /// Other codes for the same language: those ISO 639 replaced long ago, which Google Translate
    /// still uses, and the more exact ones OmniVoice has where translators name a group ("ar").
    /// </summary>
    private static readonly Dictionary<string, string> OtherCodes = new()
    {
        ["iw"] = "he", ["in"] = "id", ["ji"] = "yi", ["jw"] = "jv",
        ["ar"] = "arb", ["ku"] = "kmr", ["mg"] = "plt", ["ne"] = "npi", ["or"] = "ory", ["tl"] = "fil",
    };

    /// <summary>
    /// The engine to clone the voices of the video with. The usual default, FireRedTTS3, garbles
    /// speech when the voice was recorded in another language than the one it is to speak.
    /// CosyVoice3 is made for that but knows nine languages; OmniVoice knows the rest.
    /// </summary>
    public static ITtsEngine? PickEngine(IReadOnlyCollection<ITtsEngine> engines, string languageCode) =>
        FindLanguage(CosyVoice3Languages.All, languageCode) != null && engines.FirstOrDefault(p => p is CosyVoice3CrispAsr) is { } cosyVoice
            ? cosyVoice
            : engines.FirstOrDefault(p => p is OmniVoiceTtsCpp);

    /// <summary>
    /// An engine's own entry for a language code from auto-translate, or null. Engines go by code
    /// or by English name, and translators also write "zh-CN", "pt_BR" and the old "iw".
    /// </summary>
    public static TtsLanguage? FindLanguage(IReadOnlyCollection<TtsLanguage> languages, string languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return null;
        }

        var code = languageCode.Trim().Replace('_', '-');
        var language = code.Split('-')[0].ToLowerInvariant();
        var names = new List<string> { code, language, OtherCodes.GetValueOrDefault(language, language) };
        try
        {
            var culture = CultureInfo.GetCultureInfo(language);
            names.Add(culture.TwoLetterISOLanguageName);
            names.Add(culture.EnglishName);
        }
        catch (CultureNotFoundException)
        {
            // only the code itself to go by then
        }

        return names.Select(name => languages.FirstOrDefault(p => p.Code.Equals(name, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(p => p != null)
               ?? languages.FirstOrDefault(p => p.Code.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase));
    }
}
