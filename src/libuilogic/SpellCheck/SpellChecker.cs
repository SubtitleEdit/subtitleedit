using System.Globalization;
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.Core.Dictionaries;
using Nikse.SubtitleEdit.Core.Interfaces;
using WeCantSpell.Hunspell;

namespace Nikse.SubtitleEdit.UiLogic.SpellCheck;

/// <summary>
/// Framework-agnostic spell-checking core: Hunspell (pure-managed WeCantSpell) plus the names /
/// user-word / skip / change-all lists and the word-classification rules. Lives in libuilogic so both
/// the UI's interactive <see cref="SpellCheckManager"/> (which adds the SubtitleLineViewModel-bound
/// flow) and seconv can use it. (#11744)
/// </summary>
public class SpellChecker : ISpellChecker, IDoSpell
{
    public int NoOfSkippedWords { get; set; }
    public IWordSpellChecker? WordSpellChecker { get; set; }

    private static readonly Regex EmailRegex = new(@"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$", RegexOptions.Compiled);
    private static readonly Regex UrlRegex = new(@"^(http:\/\/www\.|https:\/\/www\.|http:\/\/|https:\/\/)?[a-z0-9]+([\-\.]{1}[a-z0-9]+)*\.[a-z]{2,5}(:[0-9]{1,5})?(\/.*)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex HashtagRegex = new(@"^#[a-zA-Z0-9_]+$", RegexOptions.Compiled);

    private static readonly Regex NumberRegex = new(@"^-?(?:\d+|\d{1,3}(?:,\d{3})+)?(?:\.\d+)?$", RegexOptions.Compiled);
    private static readonly Regex PercentageRegex = new(@"^-?(?:\d+|\d{1,3}(?:,\d{3})+)?(?:\.\d+)?%$", RegexOptions.Compiled);
    private static readonly Regex CurrencyRegex = new(@"^[$£€]?-?(?:\d+|\d{1,3}(?:,\d{3})+)?(?:\.\d+)?$", RegexOptions.Compiled);

    private static readonly HashSet<string> AllowedTokens = new() { "&", "—", "–", "…" };

    private WordList? _hunspellWeCantSpell;
    // Finnish via libvoikko when the "fi_FI.voikko" pseudo dictionary is selected; null otherwise.
    private VoikkoSpellChecker? _voikko;

    // Dictionary answers per word. A subtitle repeats its words many times (OCR fix also asks
    // about a line's words more than once, plus spelling variants of the unknown ones), and a
    // Hunspell check - a miss in particular - costs far more than a lookup. The dictionaries
    // only change in Initialize, which clears this.
    private readonly ConcurrentDictionary<string, bool> _dictionaryAnswers = new(StringComparer.Ordinal);
    private const int MaxDictionaryAnswers = 200_000;
    protected SpellCheckWordLists? WordLists;
    // Case-insensitive so per-word membership tests need no ToUpperInvariant allocation -
    // IsWordCorrect runs per word per grid cell repaint with live spell check on.
    protected readonly HashSet<string> SkipAllList = new(StringComparer.OrdinalIgnoreCase);
    protected readonly Dictionary<string, string> ChangeAllDictionary = new();
    private string _twoLetterLanguageCode = string.Empty;
    private HashSet<string> _abbreviations = new(StringComparer.OrdinalIgnoreCase);

    public List<SpellCheckDictionaryDisplay> GetDictionaryLanguages(string dictionaryFolder)
    {
        var list = new List<SpellCheckDictionaryDisplay>();
        if (!Directory.Exists(dictionaryFolder))
        {
            return list;
        }

        foreach (var dic in Directory.GetFiles(dictionaryFolder, "*.dic"))
        {
            var fileName = Path.GetFileNameWithoutExtension(dic);
            if (fileName.StartsWith("hyph", StringComparison.Ordinal))
            {
                continue;
            }

            var name = TryGetDictionaryCulture(fileName, out var ci)
                ? ci.DisplayName + " [" + fileName + "]"
                : "[" + fileName + "]";

            list.Add(new SpellCheckDictionaryDisplay
            {
                DictionaryFileName = dic,
                Name = name,
            });
        }

        // Finnish via Voikko is listed as a pseudo dictionary (a marker path rather than a .dic) so
        // every dictionary picker gets it for free. Only listed when libvoikko and a dictionary can
        // actually be loaded - from the user's Voikko folder, the app bundle, or the system.
        if (VoikkoSpellChecker.IsAvailable(dictionaryFolder))
        {
            list.Add(new SpellCheckDictionaryDisplay
            {
                DictionaryFileName = VoikkoSpellChecker.GetMarkerFile(dictionaryFolder),
                Name = "Finnish (Voikko) [fi_FI]",
            });
        }

        return list;
    }

    // Resolves a dictionary file name (e.g. "sl_SI", "de_DE_frami", "be-official") to a culture for
    // display. Dictionary file names sometimes carry a trailing variant segment ("frami", "official")
    // that CultureInfo would otherwise surface as an ugly upper-case variant like "German (Germany,
    // FRAMI)". Keep the language, an optional 4-letter script (e.g. sr-Latn) and an optional 2-letter /
    // 3-digit region, and drop everything from the first variant segment on.
    private static bool TryGetDictionaryCulture(string fileName, out CultureInfo culture)
    {
        var segments = fileName.Replace('_', '-').Split('-', StringSplitOptions.RemoveEmptyEntries);
        var kept = new List<string>();
        foreach (var segment in segments)
        {
            if (kept.Count == 0)
            {
                kept.Add(segment); // language subtag
                continue;
            }

            var isScript = segment.Length == 4 && segment.All(char.IsLetter);
            var isRegion = (segment.Length == 2 && segment.All(char.IsLetter)) ||
                           (segment.Length == 3 && segment.All(char.IsDigit));
            if (!isScript && !isRegion)
            {
                break; // first variant / unrecognized segment ends the useful part
            }

            kept.Add(segment);
        }

        try
        {
            culture = CultureInfo.GetCultureInfo(string.Join('-', kept));
            return true;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception.Message);
            culture = CultureInfo.InvariantCulture;
            return false;
        }
    }

    public bool Initialize(string dictionaryFile, string twoLetterLanguageCode)
    {
        SkipAllList.Clear();

        // Change-all pairs are per language (<lang>_UseAlways.xml, re-applied below) - switching
        // dictionary mid-session used to keep the previous language's pairs active. (#15767)
        ChangeAllDictionary.Clear();
        _twoLetterLanguageCode = twoLetterLanguageCode ?? string.Empty;

        // The Voikko marker path need not exist (bundled / system dictionary); TryCreate validates.
        if (!IsVoikkoDictionary(dictionaryFile) && !File.Exists(dictionaryFile))
        {
            return false;
        }

        _voikko?.Dispose();
        _voikko = null;
        _hunspellWeCantSpell = null;
        _dictionaryAnswers.Clear();
        if (IsVoikkoDictionary(dictionaryFile))
        {
            var dictionaryFolder = Path.GetDirectoryName(Path.GetDirectoryName(dictionaryFile)) ?? string.Empty;
            _voikko = VoikkoSpellChecker.TryCreate(dictionaryFolder, out var error);
            if (_voikko == null)
            {
                SpellCheckConfig.LogError("Voikko: " + error);
                return false;
            }
        }
        else
        {
            var affixFile = Path.ChangeExtension(dictionaryFile, ".aff");
            _hunspellWeCantSpell = LoadHunspell(dictionaryFile, affixFile);
        }

        var language = SpellCheckDictionaryDisplay.GetFiveLetterLanguageName(Path.GetFileNameWithoutExtension(dictionaryFile));
        _abbreviations = AbbreviationList.Load(Path.GetDirectoryName(dictionaryFile) ?? string.Empty, language ?? _twoLetterLanguageCode);
        LoadWordLists(string.IsNullOrEmpty(twoLetterLanguageCode) ? null : language ?? "en_US");
        return true;
    }

    public void SetWordLanguage(WordSpellCheckLanguage language)
    {
        if (WordSpellChecker == null)
        {
            return;
        }

        WordSpellChecker.CurrentLanguage = language;
        SkipAllList.Clear();
        ChangeAllDictionary.Clear();
        // Word supplies a localized display name and a Windows language ID, but no .dic file.
        CultureInfo? culture = null;
        try
        {
            culture = CultureInfo.GetCultureInfo(language.LanguageId);
        }
        catch (CultureNotFoundException ex)
        {
            SpellCheckConfig.LogError(ex.Message);
        }

        _twoLetterLanguageCode = culture?.TwoLetterISOLanguageName ?? string.Empty;
        LoadWordLists(culture?.Name.Replace('-', '_'));
    }

    private static SpellCheckWordLists? ReadWordLists(string? language)
    {
        if (string.IsNullOrEmpty(language))
        {
            return null;
        }

        try
        {
            return new SpellCheckWordLists(language);
        }
        catch (Exception exception)
        {
            SpellCheckConfig.LogError("Error loading word lists for " + language + ": " + exception.Message);
            return null;
        }
    }

    public void ReloadWordLists()
    {
        // A separate spell-check dialog can write to disk while live checking keeps the
        // same dictionary. Keep session-only ignores and replacements intact.
        if (WordLists != null)
        {
            WordLists = ReadWordLists(WordLists.LanguageName) ?? WordLists;
        }
    }

    private void LoadWordLists(string? language)
    {
        WordLists = ReadWordLists(language);
        // Apply the persisted "use always" pairs - they were loaded from
        // <lang>_UseAlways.xml and then never consumed by anything.
        if (WordLists != null)
        {
            foreach (var pair in WordLists.GetUseAlwaysList())
            {
                ChangeAllDictionary[pair.Key] = pair.Value;
            }
        }
    }

    public List<string> GetSuggestions(string word)
    {
        IEnumerable<string> suggestions;
        if (WordSpellChecker != null)
        {
            suggestions = WordSpellChecker.GetSuggestions(word);
        }
        else if (_voikko != null)
        {
            suggestions = _voikko.Suggest(word);
        }
        else if (_hunspellWeCantSpell == null)
        {
            return new List<string>();
        }
        else if (word.Contains(TypographicApostrophe))
        {
            // Suggest from the straight-apostrophe form the dictionary knows, then give the
            // suggestions back in the typographic style the user writes in. (#17405)
            suggestions = _hunspellWeCantSpell.Suggest(ToStraightApostrophe(word))
                .Select(s => s.Replace('\'', TypographicApostrophe))
                .Distinct();
        }
        else
        {
            suggestions = _hunspellWeCantSpell.Suggest(word);
        }

        // A removed word is not a fix: "wasje" must not suggest the removed "watje".
        return suggestions.Where(s => !IsRemovedWord(s)).ToList();
    }

    public void AddIgnoreWord(string word)
    {
        if (string.IsNullOrWhiteSpace(word))
        {
            return;
        }

        NoOfSkippedWords++;

        if (!SkipAllList.Contains(word))
        {
            SkipAllList.Add(word);
        }

        var lowerWord = word.ToLowerInvariant();
        if (!SkipAllList.Contains(lowerWord))
        {
            SkipAllList.Add(lowerWord);
        }

        var upperWord = word.ToUpperInvariant();
        if (!SkipAllList.Contains(upperWord))
        {
            SkipAllList.Add(upperWord);
        }

        if (word.Length > 1)
        {
            var titleWord = char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();
            if (!SkipAllList.Contains(titleWord))
            {
                SkipAllList.Add(titleWord);
            }
        }
    }

    public bool AddToNames(string word)
    {
        return WordLists?.AddName(word) == true;
    }

    public bool AdToUserDictionary(string word)
    {
        return WordLists?.AddUserWord(word) == true;
    }

    /// <summary>
    /// Reverses <see cref="AddIgnoreWord"/> by removing the word and the case variants it added.
    /// Used by spell-check Undo. Counters are restored separately from a snapshot.
    /// </summary>
    public void RemoveIgnoreWord(string word)
    {
        if (string.IsNullOrWhiteSpace(word))
        {
            return;
        }

        SkipAllList.Remove(word);
        SkipAllList.Remove(word.ToLowerInvariant());
        SkipAllList.Remove(word.ToUpperInvariant());
        if (word.Length > 1)
        {
            SkipAllList.Remove(char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant());
        }
    }

    /// <summary>
    /// Reloads the persisted "use always" pairs, e.g. after the list was edited in its editor window.
    /// Session-only pairs (when the list is not remembered) are dropped too.
    /// </summary>
    public void ReloadUseAlwaysList()
    {
        ChangeAllDictionary.Clear();
        if (WordLists == null)
        {
            return;
        }

        WordLists.ReloadUseAlwaysList();
        foreach (var pair in WordLists.GetUseAlwaysList())
        {
            ChangeAllDictionary[pair.Key] = pair.Value;
        }
    }

    public void RemoveChangeAllWord(string fromWord)
    {
        if (string.IsNullOrEmpty(fromWord))
        {
            return;
        }

        ChangeAllDictionary.Remove(fromWord);
        WordLists?.UseAlwaysListRemove(fromWord);
    }

    public void RemoveFromNames(string word)
    {
        WordLists?.RemoveName(word);
    }

    public void RemoveFromUserDictionary(string word)
    {
        WordLists?.RemoveUserWord(word);
    }

    public bool IsWordCorrect(string word)
    {
        if (string.IsNullOrWhiteSpace(word))
        {
            return true;
        }

        if (AllowedTokens.Contains(word))
        {
            return true;
        }

        if (IsRemovedWord(word))
        {
            return false;
        }

        if (WordSpellChecker != null)
        {
            if (WordSpellChecker.DoSpell(word))
            {
                return true;
            }
        }
        else if (CheckWithDictionary(word))
        {
            return true;
        }

        return IsEnglishInApostropheActuallyIng(word);
    }

    /// <summary>
    /// English-only convenience rule: words spelled with a dropped "g" such as
    /// "runnin'" or "doin'" are accepted as if they ended in "ing" ("running", "doing").
    /// Controlled by the Tools setting "Treat words ending in 'in'' as 'ing'".
    /// </summary>
    protected bool IsEnglishInApostropheActuallyIng(string word)
    {
        if (!SpellCheckConfig.TreatInApostropheAsIng())
        {
            return false;
        }

        if (!_twoLetterLanguageCode.StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (word.Length > 3 &&
            word.EndsWith("in'", StringComparison.OrdinalIgnoreCase) &&
            char.IsLetter(word[word.Length - 4]))
        {
            // drop the trailing apostrophe and append "g": "runnin'" -> "running"
            return DoSpell(word.Substring(0, word.Length - 1) + "g");
        }

        return false;
    }

    public bool IsWordCorrect(SpellCheckWord spellCheckWord, string text)
    {
        var word = spellCheckWord.Text;

        if (SkipAllList.Contains(word) ||
            (word.StartsWith('\'') || word.EndsWith('\'')) && SkipAllList.Contains(word.Trim('\'')))
        {
            NoOfSkippedWords++;
            return true;
        }

        if (IsEmailUrlOrHashTag(word))
        {
            return true;
        }

        if (IsNumber(word))
        {
            return true;
        }

        if (IsName(word, text))
        {
            return true;
        }

        if (IsPartOfHtmlOrAssaTag(spellCheckWord, text))
        {
            return true;
        }

        if (WordLists != null && WordLists.HasUserWord(word))
        {
            return true;
        }

        if (WordLists != null && WordLists.IsWordInUserPhrases(spellCheckWord, text))
        {
            return true;
        }

        var isCorrect = IsWordCorrect(word);

        // A word wrapped in single quotes used as quotation marks (e.g. 'Een ridder ...') keeps the
        // leading/trailing apostrophe attached during splitting, so retry without them. The apostrophe
        // is not a split char because it is part of contractions like 'n / don't. (#11975)
        if (!isCorrect)
        {
            var trimmed = word.Trim('\'');
            if (trimmed.Length > 0 && trimmed != word &&
                (IsWordCorrect(trimmed) ||
                 IsName(trimmed, text) ||
                 (WordLists != null && WordLists.HasUserWord(trimmed))))
            {
                isCorrect = true;
            }
        }

        return isCorrect || IsLowercaseOnlyWordAtSentenceStart(spellCheckWord, text);
    }

    /// <summary>
    /// Some dictionaries mark lowercase words with KEEPCASE, so Hunspell rejects the capitalized form -
    /// e.g. the Dutch month names ("oktober/Kc"). That is right mid-sentence, but the first word of a
    /// sentence must be capitalized, so accept "Oktober" there when "oktober" is a correct word. (#15047)
    /// </summary>
    protected bool IsLowercaseOnlyWordAtSentenceStart(SpellCheckWord spellCheckWord, string text)
    {
        var word = spellCheckWord.Text.Trim('\'');
        if (word.Length < 2 || !char.IsUpper(word[0]) || char.IsUpper(word[1]))
        {
            return false;
        }

        return IsAtSentenceStart(spellCheckWord.Index, text, _abbreviations) &&
               DoSpell(char.ToLower(word[0]) + word.Substring(1));
    }

    internal static bool IsAtSentenceStart(int index, string text, HashSet<string>? abbreviations = null)
    {
        var i = Math.Min(index, text.Length) - 1;
        while (i >= 0)
        {
            var ch = text[i];
            if (ch == '>' || ch == '}')
            {
                // skip html / ASSA tag
                var start = text.LastIndexOf(ch == '>' ? '<' : '{', i);
                if (start < 0)
                {
                    return false;
                }

                i = start - 1;
            }
            else if (char.IsWhiteSpace(ch) || "-‐–—'\"“”‘’„«»¿¡([♪♫#".Contains(ch))
            {
                i--;
            }
            else
            {
                return ".!?…:".Contains(ch) && !(ch == '.' && EndsWithAbbreviation(text, i, abbreviations));
            }
        }

        return true;
    }

    /// <summary>
    /// True when the period at <paramref name="periodIndex"/> ends an abbreviation ("bijv.", "o.a.")
    /// and not a sentence, so the following word is not a sentence start.
    /// </summary>
    private static bool EndsWithAbbreviation(string text, int periodIndex, HashSet<string>? abbreviations)
    {
        var start = periodIndex;
        while (start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] == '.'))
        {
            start--;
        }

        var token = text.Substring(start, periodIndex - start + 1);
        if (token.Length < 2 || token.EndsWith("..", StringComparison.Ordinal))
        {
            return false; // lone period or ellipsis
        }

        return token.IndexOf('.') < token.Length - 1 || // inner period, e.g. "o.a."
               (abbreviations != null && abbreviations.Contains(token));
    }

    public bool DoSpell(string word)
    {
        if (IsRemovedWord(word))
        {
            return false;
        }

        if (WordSpellChecker != null)
        {
            return WordSpellChecker.DoSpell(word);
        }

        return CheckWithDictionary(word);
    }

    /// <summary>
    /// A word removed from the dictionary in Options > Word lists (the &lt;removed&gt; section of
    /// "&lt;lang&gt;_user.xml") is misspelled whatever Hunspell says - this also gates the OCR fix
    /// rules that only fire on unknown words.
    /// </summary>
    private bool IsRemovedWord(string word)
    {
        return WordLists != null && WordLists.IsRemovedWord(word);
    }

    private bool CheckWithDictionary(string word)
    {
        if (_voikko == null && _hunspellWeCantSpell == null)
        {
            return false;
        }

        if (_dictionaryAnswers.TryGetValue(word, out var correct))
        {
            return correct;
        }

        correct = CheckWithDictionaryEngine(word);
        if (!correct && word.Contains(TypographicApostrophe))
        {
            correct = CheckWithDictionaryEngine(ToStraightApostrophe(word));
        }

        if (_dictionaryAnswers.Count >= MaxDictionaryAnswers)
        {
            _dictionaryAnswers.Clear();
        }

        _dictionaryAnswers[word] = correct;
        return correct;
    }

    private bool CheckWithDictionaryEngine(string word)
    {
        return _voikko != null ? _voikko.Spell(word) : _hunspellWeCantSpell!.Check(word);
    }

    /// <summary>
    /// The typographic apostrophe (U+2019) used instead of the straight one, e.g. Italian "dell’artista".
    /// Dictionaries without an "ICONV ’ '" line (such as it_IT, unlike en_US) only know the straight
    /// apostrophe, and WeCantSpell - unlike native Hunspell - does not map it on its own. (#17405)
    /// </summary>
    private const char TypographicApostrophe = '\u2019';

    private static string ToStraightApostrophe(string word)
    {
        return word.Replace(TypographicApostrophe, '\'');
    }

    /// <summary>
    /// Loads a Hunspell dictionary via WeCantSpell, working around an upstream parser bug: a trailing
    /// "# comment" on a COMPOUNDRULE line is read as part of the rule, so the rule never matches. The
    /// Dutch nl_NL.aff comments most of its number rules that way, which flagged "achtenzestig" etc.
    /// as misspelled (#14788, aarondandy/WeCantSpell.Hunspell#118). Native Hunspell ignores the comment.
    /// </summary>
    internal static WordList LoadHunspell(string dictionaryFile, string affixFile)
    {
        // Parsing a Hunspell dictionary takes tens of milliseconds and more (en_US is 640 KB),
        // and it happened for every SpellChecker - per file in a seconv batch, per opening of
        // spell check. The last one parsed is kept and handed out again while both files are
        // unchanged; a WordList is read-only after loading and safe for concurrent checks.
        var key = GetHunspellCacheKey(dictionaryFile, affixFile);
        lock (HunspellCacheLock)
        {
            if (_hunspellCache != null && _hunspellCache.Value.Key == key)
            {
                return _hunspellCache.Value.WordList;
            }
        }

        var wordList = ParseHunspell(dictionaryFile, affixFile);
        lock (HunspellCacheLock)
        {
            _hunspellCache = (key, wordList);
        }

        return wordList;
    }

    private static readonly object HunspellCacheLock = new();
    private static (string Key, WordList WordList)? _hunspellCache;

    private static string GetHunspellCacheKey(string dictionaryFile, string affixFile)
    {
        var dictionary = new FileInfo(dictionaryFile);
        var affix = new FileInfo(affixFile);
        return string.Join("|",
            dictionary.FullName, dictionary.Length, dictionary.LastWriteTimeUtc.Ticks,
            affix.FullName, affix.Length, affix.LastWriteTimeUtc.Ticks);
    }

    private static WordList ParseHunspell(string dictionaryFile, string affixFile)
    {
        var affixBytes = NormalizeEncodingName(StripCompoundRuleComments(File.ReadAllBytes(affixFile)));
        using var dictionaryStream = File.OpenRead(dictionaryFile);
        using var affixStream = new MemoryStream(affixBytes, writable: false);
        return WordList.CreateFromStreams(dictionaryStream, affixStream);
    }

    /// <summary>
    /// Cuts "&lt;whitespace&gt;#..." off every COMPOUNDRULE line. Works on bytes so the .aff keeps
    /// whatever encoding its SET line declares (all supported encodings are ASCII supersets).
    /// </summary>
    internal static byte[] StripCompoundRuleComments(byte[] affix)
    {
        var keyword = "COMPOUNDRULE"u8;
        var output = new MemoryStream(affix.Length);
        var lineStart = 0;
        while (lineStart < affix.Length)
        {
            var lineEnd = Array.IndexOf(affix, (byte)'\n', lineStart);
            if (lineEnd < 0)
            {
                lineEnd = affix.Length;
            }

            var line = affix.AsSpan(lineStart, lineEnd - lineStart);
            var contentEnd = line.Length;
            if (line.StartsWith(keyword))
            {
                var hash = line.IndexOf((byte)'#');
                if (hash > 0 && (line[hash - 1] == (byte)' ' || line[hash - 1] == (byte)'\t'))
                {
                    contentEnd = hash;
                    while (contentEnd > 0 && (line[contentEnd - 1] == (byte)' ' || line[contentEnd - 1] == (byte)'\t'))
                    {
                        contentEnd--;
                    }
                }
            }

            output.Write(line[..contentEnd]);
            if (contentEnd < line.Length && line[^1] == (byte)'\r')
            {
                output.WriteByte((byte)'\r'); // keep CRLF line endings untouched
            }

            if (lineEnd < affix.Length)
            {
                output.WriteByte((byte)'\n');
            }

            lineStart = lineEnd + 1;
        }

        return output.ToArray();
    }

    private static readonly Regex WindowsCodePageNameRegex = new(@"^(?:microsoft-)?cp(\d{3,4})$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Rewrites a "SET microsoft-cp1251" / "SET cp1251" line to "SET windows-1251". Native Hunspell
    /// knows those names, but WeCantSpell.Hunspell does not and silently falls back to ISO-8859-1, so
    /// no word of e.g. the Macedonian dictionary ever matched. (#17378)
    /// </summary>
    internal static byte[] NormalizeEncodingName(byte[] affix)
    {
        var lineStart = 0;
        if (affix.AsSpan().StartsWith("﻿"u8))
        {
            lineStart = 3;
        }

        while (lineStart < affix.Length)
        {
            var lineEnd = Array.IndexOf(affix, (byte)'\n', lineStart);
            if (lineEnd < 0)
            {
                lineEnd = affix.Length;
            }

            var line = affix.AsSpan(lineStart, lineEnd - lineStart);
            if (line.StartsWith("SET"u8) && line.Length > 3 && (line[3] == (byte)' ' || line[3] == (byte)'\t'))
            {
                // The SET value is plain ASCII whatever the rest of the file is encoded in.
                var value = Encoding.ASCII.GetString(line[4..]).Trim();
                var match = WindowsCodePageNameRegex.Match(value);
                if (!match.Success)
                {
                    return affix;
                }

                var crlf = line[^1] == (byte)'\r' ? "\r" : string.Empty;
                var newLine = Encoding.ASCII.GetBytes("SET windows-" + match.Groups[1].Value + crlf);
                var output = new byte[lineStart + newLine.Length + affix.Length - lineEnd];
                affix.AsSpan(0, lineStart).CopyTo(output);
                newLine.CopyTo(output, lineStart);
                affix.AsSpan(lineEnd).CopyTo(output.AsSpan(lineStart + newLine.Length));
                return output;
            }

            lineStart = lineEnd + 1;
        }

        return affix;
    }

    public static bool IsVoikkoDictionary(string dictionaryFile)
    {
        return dictionaryFile.EndsWith(".voikko", StringComparison.OrdinalIgnoreCase);
    }

    protected static bool IsPartOfHtmlOrAssaTag(SpellCheckWord spellCheckWord, string text)
    {
        if (text.Contains('<') || text.Contains('{'))
        {
            var index = spellCheckWord.Index;
            while (index >= 0)
            {
                var c = text[index];
                if (c == '<')
                {
                    var nextIdx = text.IndexOf('>', index);
                    if (nextIdx > index)
                    {
                        return true;
                    }
                    break;
                }
                else if (c == '{')
                {
                    var nextIdx = text.IndexOf('}', index);
                    if (nextIdx > index)
                    {
                        return true;
                    }
                    break;
                }

                if (c == '>' || c == '}')
                {
                    break;
                }

                index--;
            }
        }

        return false;
    }

    protected static bool IsEmailUrlOrHashTag(string word)
    {
        // Each regex structurally requires its anchor character ('@', '.', '#'), so an ordinary
        // word without one can never match - skip the (relatively expensive) regex for it. This
        // runs once per word during spell check, and most words are none of these three.
        return (word.Contains('@') && EmailRegex.IsMatch(word)) ||
               (word.Contains('.') && UrlRegex.IsMatch(word)) ||
               (word.StartsWith('#') && HashtagRegex.IsMatch(word));
    }

    protected static bool IsNumber(string word)
    {
        // Same trick as IsEmailUrlOrHashTag above: this runs once per word during spell check,
        // and an ordinary word can never match any of the three patterns. Every match must
        // start with a digit, '-', '.', '%' (PercentageRegex accepts a bare "%"), or a
        // currency sign; the empty string is only reachable through NumberRegex below.
        if (word.Length > 0)
        {
            var c = word[0];
            if (!char.IsDigit(c) && c != '-' && c != '.' && c != '%' && c != '$' && c != '£' && c != '€')
            {
                return false;
            }
        }

        return NumberRegex.IsMatch(word) || PercentageRegex.IsMatch(word) || CurrencyRegex.IsMatch(word);
    }

    protected bool IsName(string word, string text)
    {
        if (WordLists == null)
        {
            return false;
        }

        if (WordLists.HasName(word))
        {
            return true;
        }

        return WordLists.HasNameExtended(word, text);
    }

    protected bool IsCommonMisspelling(string word) //TODO: some auto corrections?
    {
        return false;
    }

    /// <summary>
    /// Do not allow changing "Who is lookin' at X" with "lokin" word to "lokin'" via repalce word.
    /// </summary>
    protected static bool NotSameSpecialEnding(SpellCheckWord spellCheckWord, string replaceWord, string text)
    {
        if (spellCheckWord.Index + spellCheckWord.Length + 1 >= text.Length)
        {
            return true;
        }

        var wordPlusOne = text.Substring(spellCheckWord.Index, spellCheckWord.Length + 1).TrimStart();
        if (replaceWord.EndsWith('\'') && !replaceWord.EndsWith("''", StringComparison.Ordinal) && wordPlusOne == replaceWord)
        {
            return false;
        }

        if (replaceWord.EndsWith('"') && !replaceWord.EndsWith("\"\"", StringComparison.Ordinal) && wordPlusOne == replaceWord)
        {
            return false;
        }

        return true;
    }
}
