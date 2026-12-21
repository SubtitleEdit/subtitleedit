using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Logic;

public partial class FindService : IFindService
{
    // F3 still uses the active pattern even when the dialog must not restore it.
    private Guid? _historyRevisionAtSearch;
    public string SearchText
    {
        get => field;
        set
        {
            field = value;
            _historyRevisionAtSearch = Se.Settings.Tools.RememberFindHistory ? Se.Settings.Tools.FindHistoryRevision : null;
        }
    } = string.Empty;

    public int CurrentLineNumber { get; set; } = -1;
    public int CurrentTextIndex { get; set; } = -1;
    // A failed F3 clears the active match but leaves the previous selection in the editor.
    private string _lastMatchedText = string.Empty;
    private StringComparison _lastMatchComparison;
    public string CurrentTextFound
    {
        get => field;
        set
        {
            field = value;
            if (!string.IsNullOrEmpty(value))
            {
                _lastMatchedText = value;
                _lastMatchComparison = CurrentFindMode == FindMode.CaseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            }
        }
    } = string.Empty;
    public bool CurrentMatchInOriginal { get; set; }
    public bool WholeWord { get; set; }
    public FindMode CurrentFindMode { get; set; } = FindMode.CaseInsensitive;
    public FindScope CurrentScope { get; set; } = FindScope.TextAndOriginal;

    private bool IncludeText => CurrentScope != FindScope.OriginalOnly;
    private bool IncludeOriginal => CurrentScope != FindScope.TextOnly;

    private List<string> _textLines = new List<string>();
    private List<string>? _originalTextLines;
    private const int MaxSearchHistoryItems = 10;

    // ReplaceAll/Count/FindAll call into regex mode once per line; caching the last-built Regex
    // avoids recompiling the same pattern for every line in the subtitle.
    private string? _cachedRegexPattern;
    private RegexOptions _cachedRegexOptions;
    private Regex? _cachedRegex;

    private string? _wholeWordPatternSearchText;
    private string? _wholeWordPattern;

    private Regex GetCachedRegex(string pattern, RegexOptions options = RegexOptions.None)
    {
        if (_cachedRegex == null || _cachedRegexPattern != pattern || _cachedRegexOptions != options)
        {
            // Timeout so a pattern with catastrophic backtracking cannot hang the UI thread; every
            // caller below treats RegexMatchTimeoutException like an invalid pattern - no match.
            _cachedRegex = new Regex(pattern, options, RegexUtils.UserPatternMatchTimeout);
            _cachedRegexPattern = pattern;
            _cachedRegexOptions = options;
        }

        return _cachedRegex;
    }

    // Use the live list so a service created before history was cleared cannot restore it.
    public IReadOnlyList<string> SearchHistory => Se.Settings.Tools.FindHistory.AsReadOnly();

    // A match selected by Find isn't a fresh user selection. Don't use it to bring back
    // a forgotten search, or turn a regex into the literal text it matched.
    public string GetSearchTextForDialog(string selectedText = "", bool trimSelection = false)
    {
        if (selectedText.Length > 0 && !string.Equals(selectedText, _lastMatchedText, _lastMatchComparison))
        {
            return trimSelection ? selectedText.Trim() : selectedText;
        }

        return _historyRevisionAtSearch == Se.Settings.Tools.FindHistoryRevision ? SearchText : string.Empty;
    }

    /// <summary>
    /// Whole word (not regex) ignores white space at the edges of the find text: a word copied with
    /// its trailing space, "você ", otherwise only matched where a space followed, so "você," "você."
    /// and "você" at a line end were skipped and Replace all reported a single replacement (#17499).
    /// Text that is nothing but white space is kept as is.
    /// </summary>
    public static string TrimWholeWordSearch(string searchText, bool wholeWord, FindMode findMode)
    {
        if (!wholeWord || findMode == FindMode.RegularExpression || string.IsNullOrEmpty(searchText))
        {
            return searchText;
        }

        var trimmed = searchText.Trim();
        return trimmed.Length == 0 ? searchText : trimmed;
    }

    /// <summary>
    /// Drops the same edge white space from the replacement that <see cref="TrimWholeWordSearch"/>
    /// dropped from the find text, so "você " -> "tu " does not leave "tu ," behind (#17499).
    /// </summary>
    public static string TrimWholeWordReplace(string searchText, string replaceText, bool wholeWord, FindMode findMode)
    {
        if (string.IsNullOrEmpty(replaceText))
        {
            return replaceText;
        }

        var trimmedSearch = TrimWholeWordSearch(searchText, wholeWord, findMode);
        if (trimmedSearch == searchText)
        {
            return replaceText;
        }

        if (char.IsWhiteSpace(searchText[0]))
        {
            replaceText = replaceText.TrimStart();
        }

        if (char.IsWhiteSpace(searchText[searchText.Length - 1]))
        {
            replaceText = replaceText.TrimEnd();
        }

        return replaceText;
    }

    public void Initialize(List<string> textLines, int currentLineNumber, bool wholeWord, FindMode findMode, List<string>? originalTextLines = null)
    {
        _textLines = textLines;
        _originalTextLines = originalTextLines;
        CurrentLineNumber = Math.Max(-1, Math.Min(currentLineNumber, textLines.Count - 1));
        WholeWord = wholeWord;
        CurrentFindMode = findMode;
        ResetSearchState();
    }

    public int FindNext(string searchText, List<string> textLines, int startLineIndex, int startTextIndex, List<string>? originalTextLines = null, bool startInOriginal = false)
    {
        // Adopt the caller's list BEFORE testing it: the guard used to read the field, i.e. the
        // previous search's lines, so a Find opened on an empty subtitle kept answering "not
        // found" for every later F3 no matter how many lines had been added since.
        _textLines = textLines;
        if (string.IsNullOrEmpty(searchText) || _textLines.Count == 0)
        {
            ResetSearchState();
            return -1;
        }

        searchText = TrimWholeWordSearch(searchText, WholeWord, CurrentFindMode);
        SearchText = RegexUtils.EscapeNewLines(searchText);
        _originalTextLines = originalTextLines;
        AddToSearchHistory(searchText);

        if (startLineIndex < 0)
        {
            startLineIndex = 0;
            startTextIndex = 0;
            startInOriginal = false;
        }
        else
        {
            if (startLineIndex >= _textLines.Count)
            {
                return NotFound();
            }

            // If we've reached the end of the current text, move on to the next column
            // (original text of the same line) or to the next line.
            if (startTextIndex >= GetLine(startLineIndex, startInOriginal).Length)
            {
                if (!startInOriginal && GetOriginalLine(startLineIndex) != null)
                {
                    startInOriginal = true;
                }
                else
                {
                    startLineIndex++;
                    startInOriginal = false;
                }

                startTextIndex = 0;
            }

            if (startLineIndex >= _textLines.Count)
            {
                return NotFound();
            }
        }

        var result = FindInList(searchText, startLineIndex, startTextIndex, startInOriginal);
        CurrentLineNumber = result.lineIndex;
        CurrentTextIndex = result.textIndex;
        CurrentTextFound = result.foundText;
        CurrentMatchInOriginal = result.inOriginal;

        return CurrentLineNumber;
    }

    /// <summary>
    /// Text of a line in the requested column - the main text, or the original text when
    /// an original subtitle is loaded (translator mode).
    /// </summary>
    private string GetLine(int lineIndex, bool original)
    {
        if (original)
        {
            return GetOriginalLine(lineIndex) ?? string.Empty;
        }

        return lineIndex >= 0 && lineIndex < _textLines.Count ? _textLines[lineIndex] : string.Empty;
    }

    /// <summary>
    /// Original text of a line, or null when no original subtitle is loaded or the current scope
    /// leaves the original column out. Returning null here is what makes every column-advance
    /// step treat the original as absent, so the scope needs no further handling in them.
    /// </summary>
    private string? GetOriginalLine(int lineIndex)
    {
        if (_originalTextLines == null || !IncludeOriginal || lineIndex < 0 || lineIndex >= _originalTextLines.Count)
        {
            return null;
        }

        return _originalTextLines[lineIndex];
    }

    private int NotFound()
    {
        ResetSearchState();
        return -1;
    }

    public int FindPrevious(string searchText, List<string> textLines, int startLineIndex, int startTextIndex, List<string>? originalTextLines = null, bool startInOriginal = false)
    {
        // Same as FindNext: adopt the caller's list before testing it.
        _textLines = textLines;
        if (string.IsNullOrEmpty(searchText) || _textLines.Count == 0)
        {
            ResetSearchState();
            return -1;
        }

        searchText = TrimWholeWordSearch(searchText, WholeWord, CurrentFindMode);
        SearchText = RegexUtils.EscapeNewLines(searchText);
        _originalTextLines = originalTextLines;
        AddToSearchHistory(searchText);

        if (startLineIndex < 0)
        {
            return NotFound();
        }
        else
        {
            if (startLineIndex >= _textLines.Count)
            {
                startLineIndex = _textLines.Count - 1;
                startInOriginal = GetOriginalLine(startLineIndex) != null;
                startTextIndex = GetLine(startLineIndex, startInOriginal).Length - 1;
            }

            // If we've reached the beginning of the current text, move back to the previous
            // column (main text of the same line) or to the previous line.
            if (startTextIndex < 0)
            {
                if (startInOriginal)
                {
                    startInOriginal = false;
                }
                else
                {
                    startLineIndex--;
                    startInOriginal = startLineIndex >= 0 && GetOriginalLine(startLineIndex) != null;
                }

                if (startLineIndex >= 0)
                {
                    startTextIndex = GetLine(startLineIndex, startInOriginal).Length - 1;
                }
            }

            if (startLineIndex < 0)
            {
                return NotFound();
            }
        }

        var result = FindInListReverse(searchText, startLineIndex, startTextIndex, startInOriginal);
        CurrentLineNumber = result.lineIndex;
        CurrentTextIndex = result.textIndex;
        CurrentTextFound = result.foundText;
        CurrentMatchInOriginal = result.inOriginal;

        return CurrentLineNumber;
    }

    public int Count(string searchText, IReadOnlyList<string> textLines, bool wholeWord, FindMode findMode, IReadOnlyList<string>? originalTextLines = null, FindScope scope = FindScope.TextAndOriginal)
    {
        if (string.IsNullOrEmpty(searchText) || textLines == null || textLines.Count == 0)
        {
            return 0;
        }

        searchText = TrimWholeWordSearch(searchText, wholeWord, findMode);
        var total = 0;
        if (scope != FindScope.OriginalOnly)
        {
            foreach (var line in textLines)
            {
                total += CountMatchesInLine(line, searchText, wholeWord, findMode);
            }
        }

        if (originalTextLines != null && scope != FindScope.TextOnly)
        {
            foreach (var line in originalTextLines)
            {
                total += CountMatchesInLine(line, searchText, wholeWord, findMode);
            }
        }

        return total;
    }

    public List<(int LineIndex, int TextIndex, string FoundText)> FindAll(string searchText)
    {
        var results = new List<(int LineIndex, int TextIndex, string FoundText)>();

        if (string.IsNullOrEmpty(searchText) || _textLines.Count == 0)
        {
            return results;
        }

        searchText = TrimWholeWordSearch(searchText, WholeWord, CurrentFindMode);

        for (int lineIndex = 0; lineIndex < _textLines.Count; lineIndex++)
        {
            var matches = GetAllMatchesInLine(_textLines[lineIndex], searchText, WholeWord, CurrentFindMode);
            foreach (var match in matches)
            {
                results.Add((lineIndex, match.Index, match.Value));
            }
        }

        return results;
    }

    /// <summary>
    /// Replaces every match in the lines from <paramref name="startLineIndex"/> up to (not
    /// including) <paramref name="stopAtLineIndex"/>. The range lets Replace all work like SE 4:
    /// first from the current line to the end, then - if the user agrees - from the top down to
    /// where it started, without touching the lines already done (#16453).
    /// </summary>
    public int ReplaceAll(string searchText, string replaceText, int startLineIndex = 0, int stopAtLineIndex = int.MaxValue)
    {
        if (string.IsNullOrEmpty(searchText) || _textLines.Count == 0)
        {
            return 0;
        }

        replaceText = TrimWholeWordReplace(searchText, replaceText, WholeWord, CurrentFindMode);
        searchText = TrimWholeWordSearch(searchText, WholeWord, CurrentFindMode);
        int totalReplacements = 0;
        var start = Math.Max(0, startLineIndex);

        if (IncludeText)
        {
            var stop = Math.Min(stopAtLineIndex, _textLines.Count);
            for (int lineIndex = start; lineIndex < stop; lineIndex++)
            {
                var replacedText = ReplaceInLine(_textLines[lineIndex], searchText, replaceText);
                if (replacedText.replaced)
                {
                    _textLines[lineIndex] = replacedText.newText;
                    totalReplacements += replacedText.replacementCount;
                }
            }
        }

        if (_originalTextLines != null && IncludeOriginal)
        {
            var stop = Math.Min(stopAtLineIndex, _originalTextLines.Count);
            for (int lineIndex = start; lineIndex < stop; lineIndex++)
            {
                var replacedText = ReplaceInLine(_originalTextLines[lineIndex], searchText, replaceText);
                if (replacedText.replaced)
                {
                    _originalTextLines[lineIndex] = replacedText.newText;
                    totalReplacements += replacedText.replacementCount;
                }
            }
        }

        if (totalReplacements > 0)
        {
            AddToSearchHistory(searchText);
            ResetSearchState();
        }

        return totalReplacements;
    }

    public void Reset()
    {
        _lastMatchedText = string.Empty;
        ResetSearchState();
    }

    public void RemoveFromSearchHistory(string searchText)
    {
        Se.Settings.Tools.FindHistory.Remove(searchText);
    }

    private void ResetSearchState()
    {
        CurrentLineNumber = -1;
        CurrentTextIndex = -1;
        CurrentTextFound = string.Empty;
        CurrentMatchInOriginal = false;
    }

    private void AddToSearchHistory(string searchText)
    {
        if (!Se.Settings.Tools.RememberFindHistory || string.IsNullOrEmpty(searchText))
        {
            return;
        }

        searchText = RegexUtils.EscapeNewLines(searchText);

        var history = Se.Settings.Tools.FindHistory;

        // Remove if already exists to move it to top
        history.Remove(searchText);

        // Add to beginning of list (most recent first)
        history.Insert(0, searchText);

        // Trim to max items
        while (history.Count > MaxSearchHistoryItems)
        {
            history.RemoveAt(history.Count - 1);
        }
    }

    // Within a line the main text is searched before the original text, so a search resuming
    // from a match in the original column skips the main text of that line - SE 4 did the same
    // via its "match in original" flag (issue #13053).
    private (int lineIndex, int textIndex, string foundText, bool inOriginal) FindInList(string searchText, int startLineIndex, int startTextIndex, bool startInOriginal)
    {
        for (var i = startLineIndex; i < _textLines.Count; i++)
        {
            var first = i == startLineIndex;
            var textIndex = first ? startTextIndex : 0;

            if (IncludeText && !(first && startInOriginal))
            {
                var match = FindInLine(_textLines[i], searchText, textIndex);
                if (match.found)
                {
                    return (i, match.index, match.foundText, false);
                }

                textIndex = 0;
            }

            var original = GetOriginalLine(i);
            if (original != null)
            {
                var match = FindInLine(original, searchText, textIndex);
                if (match.found)
                {
                    return (i, match.index, match.foundText, true);
                }
            }
        }

        return (-1, -1, string.Empty, false);
    }

    private (int lineIndex, int textIndex, string foundText, bool inOriginal) FindInListReverse(string searchText, int startLineIndex, int startTextIndex, bool startInOriginal)
    {
        for (var i = startLineIndex; i >= 0; i--)
        {
            if (i >= _textLines.Count)
            {
                continue;
            }

            var first = i == startLineIndex;
            var original = GetOriginalLine(i);

            // Reverse of the forward order: original text first, then the main text.
            if (original != null && (!first || startInOriginal))
            {
                var textIndex = first ? startTextIndex : original.Length - 1;
                var match = FindInLineReverse(original, searchText, textIndex);
                if (match.found)
                {
                    return (i, match.index, match.foundText, true);
                }
            }

            if (IncludeText)
            {
                var mainTextIndex = first && !startInOriginal ? startTextIndex : _textLines[i].Length - 1;
                var mainMatch = FindInLineReverse(_textLines[i], searchText, mainTextIndex);
                if (mainMatch.found)
                {
                    return (i, mainMatch.index, mainMatch.foundText, false);
                }
            }
        }

        return (-1, -1, string.Empty, false);
    }

    private (bool found, int index, string foundText) FindInLine(string line, string searchText, int startIndex = 0)
    {
        if (string.IsNullOrEmpty(line) || startIndex >= line.Length)
        {
            return (false, -1, string.Empty);
        }

        switch (CurrentFindMode)
        {
            case FindMode.CaseSensitive:
                return FindWithStringComparison(line, searchText, StringComparison.Ordinal, startIndex);

            case FindMode.CaseInsensitive:
                return FindWithStringComparison(line, searchText, StringComparison.OrdinalIgnoreCase, startIndex);

            case FindMode.RegularExpression:
                return FindWithRegex(line, searchText, startIndex);

            default:
                return (false, -1, string.Empty);
        }
    }

    private (bool found, int index, string foundText) FindInLineReverse(string line, string searchText, int startIndex)
    {
        if (string.IsNullOrEmpty(line) || startIndex < 0)
        {
            return (false, -1, string.Empty);
        }

        switch (CurrentFindMode)
        {
            case FindMode.CaseSensitive:
                return FindWithStringComparisonReverse(line, searchText, StringComparison.Ordinal, startIndex);

            case FindMode.CaseInsensitive:
                return FindWithStringComparisonReverse(line, searchText, StringComparison.OrdinalIgnoreCase, startIndex);

            case FindMode.RegularExpression:
                return FindWithRegexReverse(line, searchText, startIndex);

            default:
                return (false, -1, string.Empty);
        }
    }

    private (bool replaced, string newText, int replacementCount) ReplaceInLine(string line, string searchText, string replaceText, int startIndex = 0, int maxReplacements = -1)
    {
        if (string.IsNullOrEmpty(line))
        {
            return (false, line, 0);
        }

        replaceText = replaceText ?? string.Empty;

        switch (CurrentFindMode)
        {
            case FindMode.RegularExpression:
                return ReplaceWithRegex(line, searchText, replaceText, startIndex, maxReplacements);

            default:
                return ReplaceWithStringComparison(line, searchText, replaceText, startIndex, maxReplacements);
        }
    }

    private (bool replaced, string newText, int replacementCount) ReplaceWithRegex(string line, string searchText, string replaceText, int startIndex, int maxReplacements)
    {
        replaceText = RegexUtils.FixNewLine(replaceText);
        searchText = RegexUtils.FixNewLine(searchText); // \r\n / \r in the pattern -> \n to match the text (#11956)
        try
        {
            var regex = GetCachedRegex(searchText);

            if (startIndex > 0 && maxReplacements == 1)
            {
                // For single replacement starting at a specific index
                var beforePart = line.Substring(0, startIndex);
                var afterPart = line.Substring(startIndex);

                // Match/replace line-feed-normalized so a \n pattern matches the whole \r\n break,
                // not just the \n (which would leave a dangling \r). See below (#12484).
                var newAfterPart = RegexUtils.ReplaceNewLineSafe(regex, afterPart, replaceText, 1, 0);
                var totalReplacements = RegexUtils.CountNewLineSafe(regex, afterPart) > 0 ? 1 : 0;

                return (totalReplacements > 0, beforePart + newAfterPart, totalReplacements);
            }
            else
            {
                // Count against line-feed-normalized text so a \n pattern matches the whole \r\n
                // break. Replacing the raw line instead left the \r behind, turning "A\r\nB" into
                // "A\r B" when replacing \n with a space (#12484). Bail on no match so lines that
                // don't match keep their original text (and line endings) untouched.
                var totalReplacements = RegexUtils.CountNewLineSafe(regex, line);
                if (totalReplacements == 0)
                {
                    return (false, line, 0);
                }

                var newText = maxReplacements == -1
                    ? RegexUtils.ReplaceNewLineSafe(regex, line, replaceText)
                    : RegexUtils.ReplaceNewLineSafe(regex, line, replaceText, maxReplacements, 0);

                if (maxReplacements != -1 && totalReplacements > maxReplacements)
                {
                    totalReplacements = maxReplacements;
                }

                return (true, newText, totalReplacements);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
        {
            return (false, line, 0);
        }
    }

    private (bool replaced, string newText, int replacementCount) ReplaceWithStringComparison(string line, string searchText, string replaceText, int startIndex, int maxReplacements)
    {
        var comparison = CurrentFindMode == FindMode.CaseSensitive
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        if (WholeWord)
        {
            return ReplaceWholeWordWithStringComparison(line, searchText, replaceText, startIndex, maxReplacements, comparison);
        }

        // Single pass: the line is copied once into the builder instead of being rebuilt (two
        // Substrings and a concat) for every match, which was quadratic on lines with many hits.
        StringBuilder? result = null;
        int totalReplacements = 0;
        int copiedUpTo = 0;
        int currentIndex = startIndex;

        while (currentIndex < line.Length && (maxReplacements == -1 || totalReplacements < maxReplacements))
        {
            var index = line.IndexOf(searchText, currentIndex, comparison);
            if (index == -1)
            {
                break;
            }

            result ??= new StringBuilder(line.Length);
            result.Append(line, copiedUpTo, index - copiedUpTo).Append(replaceText);
            copiedUpTo = index + searchText.Length;
            totalReplacements++;
            currentIndex = copiedUpTo;

            // For single replacement, break after first replacement
            if (maxReplacements == 1)
            {
                break;
            }
        }

        if (result == null)
        {
            return (false, line, 0);
        }

        result.Append(line, copiedUpTo, line.Length - copiedUpTo);
        return (true, result.ToString(), totalReplacements);
    }

    private (bool replaced, string newText, int replacementCount) ReplaceWholeWordWithStringComparison(string line, string searchText, string replaceText, int startIndex, int maxReplacements, StringComparison comparison)
    {
        // Replace all calls this per line with the same search text - build the pattern once.
        if (_wholeWordPatternSearchText != searchText)
        {
            _wholeWordPattern = RegexUtils.BuildWholeWordPattern(searchText);
            _wholeWordPatternSearchText = searchText;
        }

        var pattern = _wholeWordPattern!;
        var options = comparison == StringComparison.OrdinalIgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None;

        try
        {
            var regex = GetCachedRegex(pattern, options);

            if (startIndex > 0 && maxReplacements == 1)
            {
                // For single replacement starting at a specific index
                var beforePart = line.Substring(0, startIndex);
                var afterPart = line.Substring(startIndex);

                var newAfterPart = regex.Replace(afterPart, EscapeReplacement(replaceText), 1);
                var totalReplacements = newAfterPart != afterPart ? 1 : 0;

                return (totalReplacements > 0, beforePart + newAfterPart, totalReplacements);
            }
            else
            {
                // Replace all or limited occurrences. One pass: the evaluator counts the
                // replacements (min(matches, maxReplacements)) that a second Matches() scan of
                // the line used to count, and returning the text as is inserts it literally,
                // like the escaped replacement pattern did. A line without a match - most of
                // them - is only scanned once.
                if (replaceText == null)
                {
                    throw new ArgumentNullException(nameof(replaceText));
                }

                if (!regex.IsMatch(line))
                {
                    return (false, line, 0);
                }

                var totalReplacements = 0;
                var newText = regex.Replace(line, _ =>
                {
                    totalReplacements++;
                    return replaceText;
                }, maxReplacements);

                return (newText != line, newText, totalReplacements);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
        {
            return (false, line, 0);
        }
    }

    /// <summary>
    /// Escapes a user-supplied replacement so Regex.Replace inserts it literally. Whole-word
    /// replace goes through a regex while plain replace splices the string in, so without this
    /// ticking "whole word" silently changed the meaning of the *replacement* field too - "$$"
    /// collapsed to "$", and "${x}" threw into a swallowed catch, quietly replacing nothing.
    /// </summary>
    private static string EscapeReplacement(string replaceText)
    {
        return string.IsNullOrEmpty(replaceText) ? replaceText : replaceText.Replace("$", "$$");
    }

    private (bool found, int index, string foundText) FindWithStringComparison(string line, string searchText, StringComparison comparison, int startIndex)
    {
        var searchLine = startIndex > 0 ? line.Substring(startIndex) : line;

        if (WholeWord)
        {
            var pattern = RegexUtils.BuildWholeWordPattern(searchText);
            var options = comparison == StringComparison.OrdinalIgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None;

            try
            {
                // Match the whole line from an offset rather than a slice of it: slicing
                // manufactures a word boundary at position 0, so resuming from a caret inside
                // a word matched that word's tail ("cat" inside "Bobcat") - while Count, which
                // evaluates the same pattern against the full line, reported no match.
                var match = GetCachedRegex(pattern, options).Match(line, Math.Min(startIndex, line.Length));
                if (match.Success)
                {
                    return (true, match.Index, match.Value);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
            {
                return (false, -1, string.Empty);
            }
        }
        else
        {
            var index = searchLine.IndexOf(searchText, comparison);
            if (index >= 0)
            {
                return (true, startIndex + index, searchText);
            }
        }

        return (false, -1, string.Empty);
    }

    private (bool found, int index, string foundText) FindWithStringComparisonReverse(string line, string searchText, StringComparison comparison, int startIndex)
    {
        var searchLine = line.Substring(0, Math.Min(startIndex + 1, line.Length));

        if (WholeWord)
        {
            var pattern = RegexUtils.BuildWholeWordPattern(searchText);
            var options = comparison == StringComparison.OrdinalIgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None;

            try
            {
                // Match the full line and take the last hit at or before the caret: truncating
                // the line fabricates a trailing word boundary, so a caret after "cat" inside
                // "cathedral" matched it as a whole word.
                var matches = GetCachedRegex(pattern, options).Matches(line);
                Match? lastBefore = null;
                foreach (Match m in matches)
                {
                    if (m.Index > startIndex)
                    {
                        break;
                    }

                    lastBefore = m;
                }

                if (lastBefore != null)
                {
                    return (true, lastBefore.Index, lastBefore.Value);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
            {
                return (false, -1, string.Empty);
            }
        }
        else
        {
            var index = searchLine.LastIndexOf(searchText, comparison);
            if (index >= 0)
            {
                return (true, index, searchText);
            }
        }

        return (false, -1, string.Empty);
    }

    private (bool found, int index, string foundText) FindWithRegex(string line, string searchText, int startIndex)
    {
        try
        {
            // The line is sliced at the caret on purpose: "^" then re-anchors at the resume
            // point, which is what lets a "(^|\n).{38,}($|\n)"-style pattern find the second
            // line of a paragraph in full (see FindServiceTests.RegexOverlappingNewlineBoundary).
            var searchLine = startIndex > 0 ? line.Substring(startIndex) : line;
            var originalLength = searchLine.Length;
            searchLine = NormalizeLineEndingsForRegex(searchLine, out var indexMap);
            var match = GetCachedRegex(RegexUtils.FixNewLine(searchText)).Match(searchLine);

            if (match.Success)
            {
                return (true, startIndex + MapNormalizedIndex(indexMap, match.Index, originalLength), match.Value);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
        {
            return (false, -1, string.Empty);
        }

        return (false, -1, string.Empty);
    }

    private (bool found, int index, string foundText) FindWithRegexReverse(string line, string searchText, int startIndex)
    {
        try
        {
            // Truncated at the caret on purpose, mirroring FindWithRegex: "$" then anchors at
            // the resume point so the search walks backwards line by line.
            var searchLine = line.Substring(0, Math.Min(startIndex + 1, line.Length));
            var originalLength = searchLine.Length;
            searchLine = NormalizeLineEndingsForRegex(searchLine, out var indexMap);

            // Advance by 1 after each match so overlapping matches are found
            // (e.g. two long lines sharing the \n between them).
            var regex = GetCachedRegex(RegexUtils.FixNewLine(searchText));
            Match? lastMatch = null;
            var pos = 0;
            while (pos < searchLine.Length)
            {
                var m = regex.Match(searchLine, pos);
                if (!m.Success) break;
                lastMatch = m;
                pos = m.Index + 1;
            }

            if (lastMatch != null)
            {
                return (true, MapNormalizedIndex(indexMap, lastMatch.Index, originalLength), lastMatch.Value);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
        {
            return (false, -1, string.Empty);
        }

        return (false, -1, string.Empty);
    }

    private int CountMatchesInLine(string line, string searchText, bool wholeWord, FindMode findMode)
    {
        if (string.IsNullOrEmpty(line))
        {
            return 0;
        }

        switch (findMode)
        {
            case FindMode.RegularExpression:
                try
                {
                    var searchLine = NormalizeLineEndingsForRegex(line);
                    return GetCachedRegex(RegexUtils.FixNewLine(searchText)).Matches(searchLine).Count;
                }
                catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
                {
                    return 0;
                }

            default:
                var matches = GetAllMatchesInLine(line, searchText, wholeWord, findMode);
                return matches.Count;
        }
    }

    private List<FindMatch> GetAllMatchesInLine(string line, string searchText, bool wholeWord, FindMode findMode)
    {
        var matches = new List<FindMatch>();

        if (string.IsNullOrEmpty(line))
        {
            return matches;
        }

        switch (findMode)
        {
            case FindMode.RegularExpression:
                try
                {
                    var searchLine = NormalizeLineEndingsForRegex(line, out var indexMap);
                    var regexMatches = GetCachedRegex(RegexUtils.FixNewLine(searchText)).Matches(searchLine);
                    foreach (Match match in regexMatches)
                    {
                        matches.Add(new FindMatch(MapNormalizedIndex(indexMap, match.Index, line.Length), match.Value));
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
                {
                    // Invalid regex pattern
                }
                break;

            default:
                var comparison = findMode == FindMode.CaseSensitive
                    ? StringComparison.Ordinal
                    : StringComparison.OrdinalIgnoreCase;

                if (wholeWord)
                {
                    var pattern = RegexUtils.BuildWholeWordPattern(searchText);
                    var options = findMode == FindMode.CaseInsensitive ? RegexOptions.IgnoreCase : RegexOptions.None;

                    try
                    {
                        var regexMatches = GetCachedRegex(pattern, options).Matches(line);
                        foreach (Match match in regexMatches)
                        {
                            matches.Add(new FindMatch(match.Index, match.Value));
                        }
                    }
                    catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException)
                    {
                        // Invalid regex pattern
                    }
                }
                else
                {
                    int startIndex = 0;
                    while (startIndex < line.Length)
                    {
                        var index = line.IndexOf(searchText, startIndex, comparison);
                        if (index == -1)
                        {
                            break;
                        }

                        matches.Add(new FindMatch(index, searchText));
                        startIndex = index + Math.Max(1, searchText.Length);
                    }
                }
                break;
        }

        return matches;
    }

    // A null indexMap means the line had no '\r', i.e. normalization was the identity mapping.
    private static int MapNormalizedIndex(List<int>? indexMap, int normalizedIndex, int originalLength)
    {
        if (indexMap == null)
        {
            return normalizedIndex < originalLength ? normalizedIndex : originalLength;
        }

        return normalizedIndex < indexMap.Count ? indexMap[normalizedIndex] : originalLength;
    }

    private static string NormalizeLineEndingsForRegex(string line)
    {
        if (!line.Contains('\r'))
        {
            return line;
        }

        var normalized = new StringBuilder(line.Length);
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '\r')
            {
                normalized.Append('\n');
                if (i + 1 < line.Length && line[i + 1] == '\n')
                {
                    i++;
                }
            }
            else
            {
                normalized.Append(line[i]);
            }
        }

        return normalized.ToString();
    }

    private static string NormalizeLineEndingsForRegex(string line, out List<int>? indexMap)
    {
        if (!line.Contains('\r'))
        {
            // The common case: nothing to normalize, so the mapping is the identity - a null
            // map signals that to MapNormalizedIndex without allocating a per-line List.
            indexMap = null;
            return line;
        }

        indexMap = new List<int>(line.Length);

        var normalized = new StringBuilder(line.Length);
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '\r')
            {
                normalized.Append('\n');
                indexMap.Add(i);
                if (i + 1 < line.Length && line[i + 1] == '\n')
                {
                    i++;
                }
            }
            else
            {
                normalized.Append(line[i]);
                indexMap.Add(i);
            }
        }

        return normalized.ToString();
    }
}