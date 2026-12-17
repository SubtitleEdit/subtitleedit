namespace Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;

public partial class OcrFixEngine
{
    // Each group starts with the OCR reading followed by its possible restorations.
    // Only try the selected language's alphabet, even with a multilingual dictionary.
    private static readonly Dictionary<string, string[]> MissingAccentGroups = new(StringComparer.Ordinal)
    {
        ["da"] = ["aå", "oø"],
        ["no"] = ["aå", "oø"],
        ["nb"] = ["aå", "oø"],
        ["nn"] = ["aå", "oø"],
        ["sv"] = ["aåä", "oö"],
        ["de"] = ["aä", "oö", "uü"],
        ["fr"] = ["aàâ", "cç", "eéèêë", "iîï", "oô", "uùûü", "yÿ"],
        ["es"] = ["aá", "eé", "ií", "nñ", "oó", "uúü"],
        ["pl"] = ["aą", "cć", "eę", "lł", "nń", "oó", "sś", "zźż"],
        ["cs"] = ["aá", "cč", "dď", "eéě", "ií", "nň", "oó", "rř", "sš", "tť", "uúů", "yý", "zž"],
        ["sk"] = ["aáä", "cč", "dď", "eé", "ií", "lĺľ", "nň", "oóô", "rŕ", "sš", "tť", "uú", "yý", "zž"],
        ["ro"] = ["aăâ", "iî", "sș", "tț"],
        ["tr"] = ["cç", "gğ", "iı", "oö", "sş", "uü"],
    };

    // Both readings can pass spell check. Require the surrounding phrase before
    // overriding a dictionary word, and leave explicit user choices alone.
    private bool TryFixNordicPhrase(OcrFixLineResult line, int index, out string corrected)
    {
        var parts = line.Words;
        var word = parts[index].Word;
        corrected = (_twoLetterIsoLanguageName, word) switch
        {
            ("da", "modes") when PreviousWord() is "Vi" or "vi" => "mødes",
            ("da", "gor") when PreviousWord() is "Det" or "det" => "gør",
            ("sv", "År") when IsSwedishQuestion() => "Är",
            _ => string.Empty,
        };

        return corrected.Length > 0 && IsStandaloneWord(line, index) && !IsPartOfDottedName(line, index) &&
               !_wordSkipList.Contains(word) && !_spellCheckWordLists.HasUserWord(word) &&
               !_spellCheckWordLists.HasName(word) && !_spellCheckWordLists.HasNameExtended(word, line.GetText()) &&
               _spellCheckManager.IsWordCorrect(corrected);

        string PreviousWord()
        {
            if (index < 2 || parts[index - 1].Word != " ")
            {
                return string.Empty;
            }

            var previous = parts[index - 2];
            return string.IsNullOrEmpty(previous.FixedWord) ? previous.Word : previous.FixedWord;
        }

        bool IsSwedishQuestion()
        {
            // Only a cue opening or a new speaker can start the question.
            var dash = false;
            for (var i = index - 1; i >= 0; i--)
            {
                var part = parts[i];
                if (part.LinePartType == OcrFixLinePartType.Tag)
                {
                    continue;
                }

                if (part.LinePartType == OcrFixLinePartType.Whitespace)
                {
                    if (part.Word.AsSpan().ContainsAny('\r', '\n'))
                    {
                        if (!dash)
                        {
                            return false;
                        }

                        break;
                    }

                    continue;
                }

                if (dash || part.Word is not ("-" or "–" or "—"))
                {
                    return false;
                }

                dash = true;
            }

            // Ignore formatting without changing the original tokens. A wrapped
            // question can continue on the next line, but not across speakers.
            var words = 0;
            var separated = false;
            for (var i = index + 1; i < parts.Count; i++)
            {
                var part = parts[i];
                if (part.LinePartType == OcrFixLinePartType.Tag)
                {
                    continue;
                }

                if (part.LinePartType == OcrFixLinePartType.Whitespace)
                {
                    separated = true;
                    continue;
                }

                if (part.LinePartType == OcrFixLinePartType.Word)
                {
                    if ((words < 2 && !separated) || (words == 0 && part.Word != "du"))
                    {
                        return false;
                    }

                    words++;
                }
                else
                {
                    // The tokenizer groups adjacent punctuation, including
                    // a speaker dash immediately followed by an opening quote.
                    var punctuation = part.Word.AsSpan();
                    if (words == 1 && separated && part.Word is "”" or "“" or "\"" or "«" or "»")
                    {
                        continue;
                    }

                    // A dash between adjacent digits belongs to a range, not a speaker.
                    if (part.Word is "–" or "—" && i + 1 < parts.Count &&
                        char.IsDigit(parts[i - 1].Word[^1]) && char.IsDigit(parts[i + 1].Word[0]))
                    {
                        continue;
                    }

                    if (words < 2 || punctuation.ContainsAny("-–—.…"))
                    {
                        return false;
                    }

                    if (punctuation.ContainsAny('!', '?'))
                    {
                        return punctuation.Contains('?');
                    }
                }

                separated = false;
            }

            return false;
        }
    }

    private static bool IsPartOfDottedName(OcrFixLineResult line, int index)
    {
        var parts = line.Words;
        return (index >= 2 && parts[index - 1].Word == "." && parts[index - 2].LinePartType == OcrFixLinePartType.Word) ||
               (index + 2 < parts.Count && parts[index + 1].Word == "." && parts[index + 2].LinePartType == OcrFixLinePartType.Word);
    }

    private bool TryRestoreMissingAccent(string word, out string restored)
    {
        restored = word;
        // Avoid fragments, acronyms and long compounds. The length cap also bounds
        // the number of dictionary probes for an unknown word.
        if (word.Length is < 3 or > 16 || !MissingAccentGroups.TryGetValue(_twoLetterIsoLanguageName, out var groups))
        {
            return false;
        }

        for (var i = 0; i < word.Length; i++)
        {
            if (!char.IsLetter(word[i]) || (i > 0 && char.IsUpper(word[i])))
            {
                return false;
            }
        }

        string? match = null;
        bool HasConflictingMatch(int index, int length, char replacement)
        {
            var candidate = string.Concat(word.AsSpan(0, index), replacement.ToString(), word.AsSpan(index + length));
            if (!_spellCheckManager.IsWordCorrect(candidate))
            {
                return false;
            }

            match ??= candidate;
            return match != candidate;
        }

        for (var i = 0; i < word.Length; i++)
        {
            var letter = word[i];
            var lower = char.ToLowerInvariant(letter);
            foreach (var group in groups)
            {
                if (group[0] != lower)
                {
                    continue;
                }

                foreach (var accent in group.AsSpan(1))
                {
                    var replacement = char.IsUpper(letter) ? char.ToUpperInvariant(accent) : accent;
                    if (HasConflictingMatch(i, 1, replacement))
                    {
                        return false;
                    }
                }
            }

            if (_twoLetterIsoLanguageName is "da" or "no" or "nb" or "nn" &&
                word.AsSpan(i).StartsWith("ae", StringComparison.OrdinalIgnoreCase) &&
                HasConflictingMatch(i, 2, letter == 'A' ? 'Æ' : 'æ'))
            {
                return false;
            }

            if (_twoLetterIsoLanguageName == "de" && word.AsSpan(i).StartsWith("ss", StringComparison.Ordinal) &&
                HasConflictingMatch(i, 2, 'ß'))
            {
                return false;
            }
        }

        if (match == null)
        {
            return false;
        }

        // Avoid changing names such as Vulkan and Subtitle Edit. Restrict changes
        // to capitalized words to the initial Nordic letters and Polish Ł.
        if (char.IsUpper(word[0]) && (word[0] == match[0] || !"ÆØÅŁ".Contains(match[0])))
        {
            return false;
        }

        // Short plain words are often abbreviations or loanwords (e.g. beta).
        var plain = word.All(char.IsAscii);
        if (plain && word.Length < 5 && word[0] == match[0])
        {
            return false;
        }

        // Danish Hunspell accepts speculative compounds ("logfiler" -> "løgfiler").
        // Require independent evidence for an internal o -> ø in an unmarked word.
        if (_twoLetterIsoLanguageName == "da" && plain && match.Contains('ø') &&
            !_wordSplitList.Contains(match, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        restored = match;
        return true;
    }
}
