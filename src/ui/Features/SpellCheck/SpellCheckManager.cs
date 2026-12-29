using Nikse.SubtitleEdit.Features.Main;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace Nikse.SubtitleEdit.Features.SpellCheck;

/// <summary>
/// Interactive spell-check flow for the spell-check window: scans an observable collection of
/// subtitle line view-models and applies word changes back onto them. The framework-agnostic core
/// (Hunspell, word lists, word classification) lives in the <see cref="SpellChecker"/> base in
/// libuilogic so it can be shared with seconv. (#11744)
/// </summary>
public class SpellCheckManager : SpellChecker, ISpellCheckManager
{
    public delegate void SpellCheckWordChangedHandler(object sender, SpellCheckWordChangedEvent e);
    public event SpellCheckWordChangedHandler? OnWordChanged;
    public int NoOfChangedWords { get; set; }
    public int NoOfCorrectWords { get; set; }
    public int NoOfNames { get; set; }
    public int NoOfAddedWords { get; set; }

    private SpellCheckResult? _currentResult;

    public List<SpellCheckResult> CheckSpelling(ObservableCollection<SubtitleLineViewModel> subtitles, SpellCheckResult? startFrom = null, int? stopBeforeLineIndex = null)
        => CheckSpellingAsync(subtitles, startFrom, stopBeforeLineIndex, null).GetAwaiter().GetResult();

    Task<List<SpellCheckResult>> ISpellCheckManager.CheckSpellingAsync(ObservableCollection<SubtitleLineViewModel> subtitles,
        SpellCheckResult? startFrom, int? stopBeforeLineIndex, WordSpellCheckWorker? worker)
        => CheckSpellingAsync(subtitles, startFrom, stopBeforeLineIndex, worker);

    private async Task<List<SpellCheckResult>> CheckSpellingAsync(ObservableCollection<SubtitleLineViewModel> subtitles,
        SpellCheckResult? startFrom, int? stopBeforeLineIndex, WordSpellCheckWorker? worker)
    {
        var results = new List<SpellCheckResult>();

        var startLineIndex = startFrom?.LineIndex ?? 0;
        var startWordIndex = startFrom?.WordIndex ?? 0;
        if (startFrom != null)
        {
            startWordIndex++;
        }

        // When wrapping back to the top, scan only the lines above where this run started.
        var endLineIndex = stopBeforeLineIndex.HasValue
            ? Math.Min(stopBeforeLineIndex.Value, subtitles.Count)
            : subtitles.Count;

        for (var lineIndex = startLineIndex; lineIndex < endLineIndex; lineIndex++)
        {
            var p = subtitles[lineIndex];
            // Work on a snapshot until a replacement or misspelling needs the UI. Never
            // pass observable paragraphs to Word or raise change notifications on its STA.
            var index = startWordIndex;
            while (true)
            {
                var text = p.Text;
                var match = worker == null
                    ? ScanLine(text, index, null)
                    : await worker.RunAsync(() => ScanLine(text, index, worker));
                worker?.ThrowIfStopped();
                if (p.Text != text)
                {
                    // A pending result carries offsets into the original text only.
                    continue;
                }

                if (match.Word == null)
                {
                    break;
                }

                if (match.Replacement != null)
                {
                    ReplaceWord(match.Word.Text, match.Replacement, match.Word, p);
                    index = match.Index + 1;
                    continue;
                }

                _currentResult = new SpellCheckResult
                {
                    Paragraph = p,
                    LineIndex = lineIndex,
                    WordIndex = match.Index,
                    Word = match.Word,
                    Suggestions = match.Suggestions!,
                    IsCommonMisspelling = IsCommonMisspelling(match.Word.Text),
                };
                results.Add(_currentResult);
                return results;
            }

            startWordIndex = 0;
        }

        return results;
    }

    public void ChangeWord(string fromWord, string toWord, SpellCheckWord spellCheckWord, SubtitleLineViewModel p)
    {
        if (_currentResult == null)
        {
            return;
        }

        ReplaceWord(fromWord, toWord, spellCheckWord, p);
    }

    private void ReplaceWord(string fromWord, string toWord, SpellCheckWord spellCheckWord, SubtitleLineViewModel p)
    {
        var text = p.Text.Remove(spellCheckWord.Index, spellCheckWord.Length);
        text = text.Insert(spellCheckWord.Index, toWord);
        p.Text = text;

        NoOfChangedWords++;

        OnWordChanged?.Invoke(this, new SpellCheckWordChangedEvent
        {
            Paragraph = p,
            FromWord = fromWord,
            ToWord = toWord,
            Word = spellCheckWord,
        });
    }

    public void ChangeAllWord(string fromWord, string toWord, SpellCheckWord spellCheckWord, SubtitleLineViewModel p)
    {
        if (string.IsNullOrWhiteSpace(fromWord) || string.IsNullOrWhiteSpace(toWord))
        {
            return;
        }

        fromWord = fromWord.Trim();
        toWord = toWord.Trim();
        if (fromWord == toWord)
        {
            return;
        }

        if (!ChangeAllDictionary.ContainsKey(fromWord))
        {
            ChangeAllDictionary.Add(fromWord, toWord);
            // Mirror of RemoveChangeAllWord's UseAlwaysListRemove - without this the pair
            // lived for the session only and the on-disk list could never grow.
            WordLists?.UseAlwaysListAdd(fromWord, toWord);
        }

        ChangeWord(fromWord, toWord, spellCheckWord, p);
    }

    private (int Index, SpellCheckWord? Word, string? Replacement, List<string>? Suggestions) ScanLine(
        string text, int start, WordSpellCheckWorker? worker)
    {
        var words = SpellCheckWordLists.Split(text);
        for (var i = start; i < words.Count; i++)
        {
            worker?.ThrowIfStopped();
            if (!IsWordCorrect(words[i], text, words, i, out var replacement))
            {
                worker?.ThrowIfStopped();
                return (i, words[i], replacement, replacement == null ? GetSuggestions(words[i].Text) : null);
            }
        }

        return default;
    }

    private bool IsWordCorrect(SpellCheckWord spellCheckWord, string text, List<SpellCheckWord> words, int wordIndex, out string? replacement)
    {
        replacement = null;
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
            NoOfNames++;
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

        if (WordLists != null && WordLists.IsWordInUserPhrases(wordIndex, words))
        {
            return true;
        }

        var isCorrect = DoSpell(word) || IsEnglishInApostropheActuallyIng(word);

        // A word wrapped in single quotes used as quotation marks (e.g. 'Een ridder ...') keeps the
        // leading/trailing apostrophe attached during splitting, so retry without them. The apostrophe
        // is not a split char because it is part of contractions like 'n / don't. (#11975)
        if (!isCorrect)
        {
            var trimmed = word.Trim('\'');
            if (trimmed.Length > 0 && trimmed != word &&
                (DoSpell(trimmed) ||
                 IsName(trimmed, text) ||
                 (WordLists != null && WordLists.HasUserWord(trimmed))))
            {
                isCorrect = true;
            }
        }

        isCorrect = isCorrect || IsLowercaseOnlyWordAtSentenceStart(spellCheckWord, text);

        if (isCorrect)
        {
            NoOfCorrectWords++;
            return true;
        }

        // Change-all pairs only replace misspelled words. The pairs persist in <lang>_UseAlways.xml
        // (shared with SE4), so a stray pair like "and" -> "&" used to silently rewrite every
        // correctly spelled "and". ReplaceWord, not ChangeWord: ChangeWord's no-current-result guard
        // made a fresh run skip these (yet count them as correct) until the first flagged word.
        if (ChangeAllDictionary.ContainsKey(word) && NotSameSpecialEnding(words[wordIndex], ChangeAllDictionary[word], text))
        {
            replacement = ChangeAllDictionary[word];
            return false;
        }

        if (word.EndsWith('\'') && ChangeAllDictionary.ContainsKey(word.TrimEnd('\'')))
        {
            replacement = ChangeAllDictionary[word.TrimEnd('\'')] + word.Remove(0, word.TrimEnd('\'').Length);
        }

        return false;
    }
}
