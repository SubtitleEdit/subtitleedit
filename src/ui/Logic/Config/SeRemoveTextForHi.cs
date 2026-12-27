using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Nikse.SubtitleEdit.UiLogic.RemoveTextForHearingImpaired;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SeRemoveTextForHi : IJsonOnDeserializing
{
    /// <summary>
    /// The user's changes to the built-in interjections of one language. Only the differences
    /// are stored, so improvements to the built-in lists still reach users who edited theirs.
    /// </summary>
    public class InterjectionLanguage
    {
        public string? LanguageCode { get; set; }
        public List<string> Added { get; set; } = new();
        public List<string> Removed { get; set; } = new();
        public List<string> SkipStartAdded { get; set; } = new();
        public List<string> SkipStartRemoved { get; set; } = new();

        // Full lists written by earlier versions - converted to Added/Removed on load.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Interjections { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? SkipStartList { get; set; }

        internal bool IsEmpty => Added.Count == 0 && Removed.Count == 0 &&
                                 SkipStartAdded.Count == 0 && SkipStartRemoved.Count == 0;
    }

    public bool IsRemoveBracketsOn { get; set; }
    public bool IsRemoveCurlyBracketsOn { get; set; }
    public bool IsRemoveParenthesesOn { get; set; }
    public bool IsRemoveQuestionMarksOn { get; set; }
    public bool IsRemoveCustomOn { get; set; }
    public string CustomStart { get; set; }
    public string CustomEnd { get; set; }
    public bool IsOnlySeparateLine { get; set; }

    public bool IsRemoveTextBeforeColonOn { get; set; }
    public bool IsRemoveTextBeforeColonUppercaseOn { get; set; }
    public bool IsRemoveTextBeforeColonSeparateLineOn { get; set; }

    public bool IsRemoveTextUppercaseLineOn { get; set; }

    // Comma-separated all-uppercase words kept by "remove if all uppercase" (issue #11563).
    public string UppercaseWhitelist { get; set; }

    public bool IsRemoveTextContainsOn { get; set; }
    public string TextContains { get; set; }

    public bool IsRemoveOnlyMusicSymbolsOn { get; set; }

    public bool IsRemoveInterjectionsOn { get; set; }
    public bool IsInterjectionsSeparateLineOn { get; set; }

    // User changes only - use GetInterjections for the list to apply.
    public List<InterjectionLanguage> Interjections { get; set; }

    void IJsonOnDeserializing.OnDeserializing()
    {
        // Older profiles only removed question marks through the custom delimiters.
        // A saved choice, if present, overrides this before deserialization finishes.
        IsRemoveQuestionMarksOn = false;
    }

    public SeRemoveTextForHi()
    {
        IsRemoveBracketsOn = true;
        IsRemoveCurlyBracketsOn = true;
        IsRemoveParenthesesOn = true;
        IsRemoveQuestionMarksOn = true;
        IsRemoveTextBeforeColonOn = true;

        CustomStart = "¶";
        CustomEnd = "¶";
        TextContains = string.Empty;
        UppercaseWhitelist = "YES, NO, WHY, HI, OK, TV";

        Interjections = [];
    }

    /// <summary>
    /// The built-in list with the user's changes applied, or null when there is neither a
    /// built-in list nor user changes for the language.
    /// </summary>
    public InterjectionList? GetInterjections(string? languageCode)
    {
        var code = languageCode ?? string.Empty;
        DefaultInterjections.All.TryGetValue(code, out var defaults);
        var user = Interjections?.FirstOrDefault(p => p.LanguageCode == code);
        if (defaults == null && user == null)
        {
            return null;
        }

        return new InterjectionList
        {
            Interjections = Apply(defaults?.Interjections, user?.Added, user?.Removed),
            SkipStartList = Apply(defaults?.SkipStartList, user?.SkipStartAdded, user?.SkipStartRemoved),
        };
    }

    /// <summary>
    /// Stores the edited lists for a language as differences from the built-in list.
    /// </summary>
    public void SetInterjections(string languageCode, IEnumerable<string> interjections, IEnumerable<string> skipStartList)
    {
        DefaultInterjections.All.TryGetValue(languageCode, out var defaults);
        var words = Distinct(interjections);
        var skip = Distinct(skipStartList);
        var defaultWords = defaults?.Interjections ?? [];
        var defaultSkip = defaults?.SkipStartList ?? [];

        Interjections ??= [];
        Interjections.RemoveAll(p => p.LanguageCode == languageCode);
        var language = new InterjectionLanguage
        {
            LanguageCode = languageCode,
            Added = words.Except(defaultWords, StringComparer.Ordinal).ToList(),
            Removed = defaultWords.Except(words, StringComparer.Ordinal).ToList(),
            SkipStartAdded = skip.Except(defaultSkip, StringComparer.Ordinal).ToList(),
            SkipStartRemoved = defaultSkip.Except(skip, StringComparer.Ordinal).ToList(),
        };

        if (!language.IsEmpty)
        {
            Interjections.Add(language);
        }
    }

    /// <summary>
    /// Converts full lists saved by earlier versions to differences from the built-in lists.
    /// Only English had a built-in list then, so a word counts as removed only when it was in
    /// that old English list and is missing from the saved one - words the user never saw are
    /// not treated as removed.
    /// </summary>
    public void MigrateFullInterjectionLists()
    {
        Interjections ??= [];
        foreach (var language in Interjections.ToList())
        {
            if (language.Interjections == null && language.SkipStartList == null)
            {
                continue;
            }

            var code = language.LanguageCode ?? string.Empty;
            DefaultInterjections.All.TryGetValue(code, out var defaults);
            var words = Distinct(language.Interjections ?? []);
            var skip = Distinct(language.SkipStartList ?? []);
            var previousDefaults = code == "en" ? PreviousEnglishDefaults : [];

            language.Added = language.Added.Union(words.Except(defaults?.Interjections ?? [], StringComparer.Ordinal), StringComparer.Ordinal).ToList();
            language.Removed = language.Removed.Union(previousDefaults
                .Where(p => !words.Contains(p, StringComparer.Ordinal) && (defaults?.Interjections.Contains(p, StringComparer.Ordinal) ?? false)), StringComparer.Ordinal).ToList();
            language.SkipStartAdded = language.SkipStartAdded.Union(skip.Except(defaults?.SkipStartList ?? [], StringComparer.Ordinal), StringComparer.Ordinal).ToList();
            language.Interjections = null;
            language.SkipStartList = null;

            if (language.IsEmpty)
            {
                Interjections.Remove(language);
            }
        }
    }

    private static List<string> Apply(List<string>? defaults, List<string>? added, List<string>? removed)
    {
        var result = (defaults ?? []).Where(p => removed == null || !removed.Contains(p, StringComparer.Ordinal)).ToList();
        foreach (var w in added ?? [])
        {
            if (!result.Contains(w, StringComparer.Ordinal))
            {
                result.Add(w);
            }
        }

        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    private static List<string> Distinct(IEnumerable<string> items)
    {
        return items
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    // The English list built in before the per-language lists were added.
    private static readonly List<string> PreviousEnglishDefaults =
        ["Ugh", "Oh", "Ah", "Whoa", "Gee", "Ouch", "Ow", "Hmm", "Uh", "Er", "Uh-huh"];
}
