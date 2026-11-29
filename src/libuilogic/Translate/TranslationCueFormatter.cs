using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;

namespace Nikse.SubtitleEdit.UiLogic.Translate;

/// <summary>
/// Gives a post-processing dictionary replacement the layout of the draft cue it replaces:
/// its line breaks, and for right-to-left targets next to a Latin speaker label, the
/// direction marks that keep punctuation, numbers, and paths in reading order.
/// </summary>
internal sealed class TranslationCueFormatter
{
    private static readonly Regex SlashRunCandidates = new(
        @"(?<![\p{L}\p{N}_/\\])[-A-Za-z0-9._~+:/\\]*[/\\](?:[-A-Za-z0-9._~+:/\\]*[A-Za-z0-9/\\])?(?![\p{L}\p{N}_/\\{}])");
    private static readonly Regex SlashNumbers = new(@"(?<![\p{L}\p{N}_./\\])\p{Nd}+(?:[ \t\u00a0\u202f]*[/⁄][ \t\u00a0\u202f]*\p{Nd}+)+(?![\p{L}\p{N}_./\\])");
    private const string NumberSpacing = @"[ \t\u00a0\u2007\u2009\u202f]";
    private const string DecimalNumber = @"\p{Nd}+(?:[.,\u066b\u066c\u00a0\u2007\u2009\u202f]\p{Nd}+)*";
    private const string SlashNumber = DecimalNumber + "(?:" + NumberSpacing + "*[/⁄]" + NumberSpacing + "*" + DecimalNumber + ")*";
    private const string NumberAffix = @"[\p{Sc}%٪]";
    private static readonly Regex AffixedNumber = new(
        @"(?<![\p{L}\p{N}_.,/⁄\\])(?:[+\-−]?" + NumberAffix + NumberSpacing + @"*[+\-−]?" + SlashNumber +
        @"|[+\-−]?" + SlashNumber + NumberSpacing + "*" + NumberAffix + @")(?![\p{N}_/⁄\\])");
    private static readonly Regex StandaloneBackslash = new(@"(?<!\S)\\(?!\S)");
    private static readonly Regex AssTextEscape = new(@"\\(?=[Nnh])");
    private const string BracketOpenings = "([{﹛<⟨〈";
    private const string BracketClosings = ")]}﹜>⟩〉";
    private const string RtlQuoteOpenings = "«‹“‘\"'";
    private const string RtlQuoteClosings = "»›”’\"'";
    private static readonly Regex LineBreaks = new(@"(\r\n|[\r\n\u2028\u2029])");
    private const string DialogueDashes = "-–—";
    private const string Slashes = "/\\⁄";
    private const string TerminalPunctuationNeedingDirection = "?!.,:;،…‥⋯";
    private const string ClosingBidiDelimiters = "'\"’”»›)]}﹜>⟩〉";
    private static readonly Regex WrapTokens = new(@"[\S\u00A0\u2007\u202F]+");
    private const string OpeningPunctuation = "([{﹛⟨<«‹“‘„‚¿¡「『（［｛〈《【〔〖〘〚｢";
    private const string ClosingPunctuation = ".,;:!?؟،؛۔।॥…‥⋯%‰)]}﹜⟩>»›”’」』）］｝〉》】〕〗〙〛｣、。・，．？！：；､｡";
    private const string DirectionalMarks = "\u061c\u200e\u200f";
    private const int ShortCjkWrapUnits = 12;
    private const string CjkPhraseEnd = "。！？、，」』）】〉》〕］｝｣｡";
    private const string JapaneseNonStarters = "ぁぃぅぇぉっゃゅょゎゕゖァィゥェォッャュョヮヵヶｧｨｩｪｫｯｬｭｮーｰ々ゝゞヽヾ";

    private readonly bool _japaneseTarget;
    private readonly bool _germanTarget;
    private readonly bool _hebrewTarget;
    private readonly bool _arabicScriptTarget;
    private bool RtlTarget => _hebrewTarget || _arabicScriptTarget;

    public TranslationCueFormatter(string targetCode)
    {
        CjkTarget = UsesUnspacedCjk(targetCode);
        _japaneseTarget = targetCode == "ja";
        _germanTarget = targetCode == "de";
        _hebrewTarget = targetCode == "he";
        _arabicScriptTarget = IsArabicScriptLanguage(targetCode);
    }

    public bool CjkTarget { get; }

    /// <summary>
    /// Wraps a replacement like the draft cue it replaces.
    /// </summary>
    public string Format(string draft, string replacement) => ProtectAssEscapes(RestoreLineBreaks(draft, replacement));

    /// <summary>
    /// Wraps a replacement like the draft dialogue and puts the speaker label back in front.
    /// For a right-to-left target, the dialogue also gets direction marks, because the
    /// Latin label sets the paragraph direction.
    /// </summary>
    public string FormatLabeled(string label, string draft, string replacement) =>
        label + ProtectAssEscapes(KeepRtlDialogueInReadingOrder(RestoreLineBreaks(draft, replacement)));

    // libass treats these sequences as line breaks or a hard space. A word joiner
    // preserves the literal backslash and letter in a path without creating a gap.
    private static string ProtectAssEscapes(string text) => text.Contains('\\')
        ? SlashRunCandidates.Replace(text, match => IsLatinSlashRun(match.Value)
            ? AssTextEscape.Replace(match.Value, "\\\u2060")
            : match.Value)
        : text;

    private string KeepRtlDialogueInReadingOrder(string wrapped)
    {
        if (!RtlTarget || (wrapped.AsSpan().IndexOfAny(TerminalPunctuationNeedingDirection) < 0 &&
            wrapped.AsSpan().IndexOfAny(BracketOpenings + RtlQuoteOpenings + DialogueDashes + Slashes) < 0 &&
            !wrapped.Any(IsNumberAffix)))
        {
            return wrapped;
        }

        var lines = LineBreaks.Split(wrapped);
        Func<char, bool> isRtlWordCharacter = _hebrewTarget ? IsHebrewWordCharacter : IsArabicWordCharacter;
        var hasRtlDialogue = wrapped.Any(isRtlWordCharacter);
        for (var i = 0; i < lines.Length; i += 2)
        {
            var line = lines[i];
            var trimmed = line.AsSpan().TrimEnd();
            var start = trimmed.TrimStart();
            if (start.IsEmpty || (start[0] is '\u2067' or '\u2068' && trimmed[^1] == '\u2069'))
            {
                continue;
            }

            var hasForwardSlash = trimmed.IndexOfAny("/⁄") >= 0;
            var affixedNumbers = GetAffixedNumbers(line);
            if (!line.Any(isRtlWordCharacter))
            {
                var rtlAmounts = affixedNumbers.Where(match => match.Value.Any(c => IsArabicIndicDigit(c) || IsRtlCurrencySymbol(c))).ToList();
                var isolated = rtlAmounts.Count > 0 ? IsolateDirectionalRuns(line, [], [], rtlAmounts) : line;
                lines[i] = hasRtlDialogue && hasForwardSlash ? KeepSpacedSlashNumbersInOrder(isolated) : isolated;
                continue;
            }

            var suffix = GetPunctuationSuffix(trimmed);
            var needsPunctuationDirection = suffix.IndexOfAny(TerminalPunctuationNeedingDirection) >= 0;
            var pairs = GetRtlDelimiterPairs(line);
            var slashRuns = line.AsSpan().IndexOfAny(Slashes) >= 0
                ? SlashRunCandidates.Matches(line).Where(match => IsLatinSlashRun(match.Value)).ToList()
                : [];
            if (hasForwardSlash)
            {
                slashRuns.AddRange(GetSpacedSlashNumbers(line));
            }

            var needsSlashDirection = hasForwardSlash || slashRuns.Count > 0 ||
                trimmed[^1] == '\\' || (line.Contains('\\') && StandaloneBackslash.IsMatch(line));
            // An RTL isolate keeps punctuation and embedded LTR runs in reading order
            // even when the Latin speaker label sets the paragraph direction.
            if (pairs.Count > 0 || affixedNumbers.Count > 0 || needsSlashDirection || ContainsLatinContraction(line) ||
                ContainsDialogueDash(trimmed) ||
                (needsPunctuationDirection && suffix.IndexOfAny(ClosingBidiDelimiters) >= 0))
            {
                var isolated = IsolateDirectionalRuns(line, pairs, slashRuns, affixedNumbers);
                if (hasForwardSlash)
                {
                    isolated = KeepSpacedSlashNumbersInOrder(isolated);
                }

                lines[i] = isolated.Insert(isolated.AsSpan().TrimEnd().Length, "\u2069").Insert(0, "\u2067");
            }
            else if (needsPunctuationDirection)
            {
                lines[i] = line.Insert(trimmed.Length, "\u200f");
            }
        }

        return string.Concat(lines);
    }

    // A bare ASS escape, possibly followed by ordinary text, is not a path.
    private static bool IsLatinSlashRun(string value) =>
        value.Any(char.IsAsciiLetter) &&
        (value[0] != '\\' || value[1] is not ('N' or 'n' or 'h') || value.AsSpan(2).Contains('\\'));

    private static IEnumerable<Match> GetSpacedSlashNumbers(string text) =>
        SlashNumbers.Matches(text).Where(IsSpacedSlashNumber);

    private static bool IsSpacedSlashNumber(Match match) => match.Value.Any(char.IsWhiteSpace);

    // Spaces break the numeric bidi run. Keep its separator LTR next to Arabic-Indic
    // digits so a spaced fraction or date has the same component order as its compact form.
    private static string KeepSpacedSlashNumbersInOrder(string line) =>
        SlashNumbers.Replace(line, match => IsSpacedSlashNumber(match) &&
            match.Value.Any(IsArabicIndicDigit)
            ? match.Value.Replace("/", "\u200e/\u200e").Replace("⁄", "\u200e⁄\u200e")
            : match.Value);

    private static bool IsNumberAffix(char c) => c is '%' or '٪' || char.GetUnicodeCategory(c) == UnicodeCategory.CurrencySymbol;

    private static bool IsArabicIndicDigit(char c) => c is >= '\u0660' and <= '\u0669';

    private static bool IsRtlCurrencySymbol(char c) => c is '؋' or '﷼';

    private static List<Match> GetAffixedNumbers(string text) => text.Any(IsNumberAffix) ? AffixedNumber.Matches(text).ToList() : [];

    private static string IsolateDirectionalRuns(string line, List<(int Start, int End)> pairs, List<Match> slashRuns,
        List<Match> affixedNumbers)
    {
        const char ltr = '\u2066';
        const char rtl = '\u2067';
        const char endIsolate = '\u2069';
        var runs = new List<(int Start, int End, char Direction)>();
        foreach (var pair in pairs)
        {
            var content = line[(pair.Start + 1)..pair.End];
            if (content.Any(c => IsLatinWordCharacter(c) || char.IsDigit(c)) &&
                !content.Any(c => IsHebrewWordCharacter(c) || IsArabicWordCharacter(c)))
            {
                runs.Add((pair.Start, pair.End, ltr));
            }
        }

        runs.AddRange(slashRuns.Select(match => (match.Index, match.Index + match.Length - 1, ltr)));
        foreach (var match in affixedNumbers)
        {
            // Arabic-Indic digits with the Arabic percent sign follow RTL percent
            // placement. Currency and other percentages keep their written order.
            var direction = match.Value.Contains('٪') && match.Value.Any(IsArabicIndicDigit) ? rtl : ltr;
            var end = match.Index + match.Length - 1;
            if (!runs.Any(run => run.Start < match.Index && match.Index <= run.End && run.End < end ||
                                 match.Index < run.Start && run.Start <= end && end < run.End))
            {
                runs.Add((match.Index, end, direction));
                for (var i = match.Index; i <= end; i++)
                {
                    if (IsRtlCurrencySymbol(line[i]))
                    {
                        // Keep the Arabic glyph in its authored position relative to the amount.
                        runs.Add((i, i, rtl));
                    }
                }
            }
        }

        if (runs.Count == 0)
        {
            return line;
        }

        var insertions = new List<(int Index, char Mark, int RunLength)>();
        foreach (var run in runs)
        {
            var parent = runs.Where(other => other != run && other.Start <= run.Start && run.End <= other.End)
                .DefaultIfEmpty().MinBy(other => other.End - other.Start);
            if (parent.Direction == run.Direction || (run.Start > 0 && run.End + 1 < line.Length &&
                line[run.Start - 1] == run.Direction && line[run.End + 1] == endIsolate))
            {
                continue;
            }

            var length = run.End - run.Start + 1;
            insertions.Add((run.Start, run.Direction, length));
            insertions.Add((run.End + 1, endIsolate, length));
        }

        // Work from the original character offsets, including where two runs meet.
        var result = new StringBuilder(line);
        foreach (var insertion in insertions.OrderByDescending(item => item.Index)
            .ThenBy(item => item.Mark == endIsolate).ThenBy(item => item.RunLength))
        {
            result.Insert(insertion.Index, insertion.Mark);
        }

        return result.ToString();
    }

    private static ReadOnlySpan<char> GetPunctuationSuffix(ReadOnlySpan<char> line)
    {
        var start = line.Length;
        while (start > 0)
        {
            var c = line[start - 1];
            if (!TerminalPunctuationNeedingDirection.Contains(c) && !ClosingBidiDelimiters.Contains(c) && !char.IsWhiteSpace(c))
            {
                break;
            }

            start--;
        }

        return line[start..];
    }

    private string RestoreLineBreaks(string draft, string replacement)
    {
        if (!TranslationPostProcessDictionary.HasLineBreak(draft))
        {
            return replacement;
        }

        var layout = LineBreaks.Split(draft);
        var units = GetWrapUnitStarts(replacement);
        if (CjkTarget && units.Count <= ShortCjkWrapUnits && units.Any(start => IsCjkAt(replacement, start)))
        {
            var phraseStarts = units.Skip(1).Where(start => IsCjkPhraseBoundary(replacement, start)).ToList();
            // A short phrase fits on one line. Keep breaks where punctuation gives
            // us readable boundaries without splitting the phrase just to fill lines.
            units = [units[0], .. phraseStarts];
        }

        var lineCount = Math.Min((layout.Length + 1) / 2, units.Count);
        if (lineCount <= 1)
        {
            return replacement;
        }

        // Keep each break after the original number of wrap units when possible,
        // leaving at least one unit of text on each remaining line.
        var result = new StringBuilder();
        var unitIndex = 0;
        var start = 0;
        for (var line = 0; line < lineCount - 1; line++)
        {
            var unitsOnLine = GetWrapUnitStarts(layout[line * 2]).Count;
            unitIndex = Math.Min(unitIndex + unitsOnLine, units.Count - (lineCount - line - 1));
            var end = units[unitIndex];
            result.Append(replacement.AsSpan(start, end - start).TrimEnd());
            result.Append(layout[line * 2 + 1]);
            start = end;
        }

        return result.Append(replacement.AsSpan(start)).ToString();
    }

    private List<int> GetWrapUnitStarts(string text)
    {
        var starts = new List<int>();
        var pairs = RtlTarget ? GetRtlDelimiterPairs(text) : null;
        var tokens = GetWrapTokens(text).ToList();
        var quoteDirections = GetQuoteDirections(text, pairs);
        if (pairs != null)
        {
            if (text.AsSpan().IndexOfAny("/⁄") >= 0)
            {
                pairs.AddRange(GetSpacedSlashNumbers(text).Select(match => (match.Index, match.Index + match.Length - 1)));
            }

            pairs.AddRange(GetAffixedNumbers(text).Select(match => (match.Index, match.Index + match.Length - 1)));
        }

        var unitHasText = false;
        var followsOpeningPunctuation = false;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var span = text.AsSpan(token.Start, token.Length);
            var leadingTrimmed = span.TrimStart(DirectionalMarks);
            var visible = leadingTrimmed.TrimEnd(DirectionalMarks);
            if (visible.IsEmpty)
            {
                continue;
            }

            // Direction marks are kept in the output. Ignore them only when checking
            // whether an adjacent punctuation mark permits a line break.
            var first = token.Start + span.Length - leadingTrimmed.Length;
            var last = first + visible.Length - 1;
            var tokenHasText = ContainsNonPunctuation(visible);
            var startsWithClosingPunctuation = quoteDirections.TryGetValue(first, out var opens)
                ? !opens
                : ClosingPunctuation.Contains(visible[0]);
            var insideDelimiterPair = pairs?.Any(pair => token.Start > pair.Start && token.Start <= pair.End) == true;
            // Keep a standalone separator on the same line as the preceding text.
            var punctuation = visible.Trim();
            var standaloneSeparator = RtlTarget && punctuation.Length == 1 && (DialogueDashes + Slashes).Contains(punctuation[0]);
            if (starts.Count == 0 || (unitHasText && !insideDelimiterPair && !followsOpeningPunctuation && !startsWithClosingPunctuation &&
                !standaloneSeparator &&
                !(_japaneseTarget && JapaneseNonStarters.Contains(visible[0])) && (tokenHasText || i < tokens.Count - 1)))
            {
                starts.Add(token.Start);
                unitHasText = false;
            }

            unitHasText |= tokenHasText;
            followsOpeningPunctuation = quoteDirections.TryGetValue(last, out opens)
                ? opens
                : OpeningPunctuation.Contains(visible[^1]);
        }

        return starts;
    }

    private Dictionary<int, bool> GetQuoteDirections(string text, List<(int Start, int End)>? rtlPairs)
    {
        var directions = new Dictionary<int, bool>();
        if (rtlPairs != null)
        {
            foreach (var (start, end) in rtlPairs)
            {
                if (RtlQuoteOpenings.Contains(text[start]))
                {
                    directions.Add(start, true);
                    directions.Add(end, false);
                }
            }

            return directions;
        }

        AddPairs('"', '"');
        AddPairs('\'', '\'');
        if (_germanTarget)
        {
            AddPairs('„', '“');
            AddPairs('‚', '‘');
        }

        return directions;

        void AddPairs(char openingMark, char closingMark)
        {
            var opening = -1;
            for (var i = 0; i < text.Length; i++)
            {
                var mark = text[i];
                // An apostrophe inside a Latin word is independent of nearby quoted text.
                if (mark == '\'' && i > 0 && IsLatinWordCharacter(text[i - 1]) &&
                    (opening < 0 || (i + 1 < text.Length && IsLatinWordCharacter(text[i + 1]))))
                {
                    continue;
                }

                if (mark == closingMark && opening >= 0)
                {
                    directions.Add(opening, true);
                    directions.Add(i, false);
                    opening = -1;
                }
                else if (mark == openingMark)
                {
                    opening = i;
                }
            }
        }
    }

    private static bool IsHebrewWordCharacter(char c) =>
        c is >= '\u0590' and <= '\u05ff' &&
        (char.IsLetter(c) || char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark);

    private static bool IsArabicWordCharacter(char c) =>
        char.IsLetter(c) && c is >= '\u0600' and <= '\u06ff' or >= '\u0750' and <= '\u077f' or
            >= '\u0870' and <= '\u08ff' or >= '\ufb50' and <= '\ufdff' or >= '\ufe70' and <= '\ufeff';

    private static bool IsLatinWordCharacter(char c) =>
        char.IsAsciiLetterOrDigit(c) || (char.IsLetter(c) && c is >= '\u00c0' and <= '\u024f' or >= '\u1e00' and <= '\u1eff');

    private IEnumerable<(int Start, int Length)> GetWrapTokens(string text)
    {
        foreach (Match match in WrapTokens.Matches(text))
        {
            if (!CjkTarget)
            {
                yield return (match.Index, match.Length);
                continue;
            }

            var elements = StringInfo.ParseCombiningCharacters(match.Value);
            var start = match.Index;
            for (var i = 1; i < elements.Length; i++)
            {
                var previous = match.Index + elements[i - 1];
                var current = match.Index + elements[i];
                if (!char.IsWhiteSpace(text[previous]) && !char.IsWhiteSpace(text[current]) &&
                    (IsCjkAt(text, previous) || IsCjkAt(text, current)))
                {
                    yield return (start, current - start);
                    start = current;
                }
            }

            yield return (start, match.Index + match.Length - start);
        }
    }

    private static bool IsCjkPhraseBoundary(string text, int index)
    {
        var preceding = text.AsSpan(0, index).TrimEnd();
        return CjkPhraseEnd.Contains(preceding[^1]) ||
            (IsCjkAt(text, index) && OpeningPunctuation.Contains(text[index]));
    }

    internal static bool UsesUnspacedCjk(string language) => language is "ja" or "zh-hans" or "zh-hant";

    internal static bool IsCjkAt(string text, int index)
    {
        var ch = text[index];
        return CalcCjk.IsCjk(ch) || ch is >= '\u30a0' and <= '\u30ff' or >= '\u31f0' and <= '\u31ff' or >= '\uff61' and <= '\uff9f' ||
            char.IsSurrogatePair(text, index) && char.ConvertToUtf32(text, index) is >= 0x20000 and <= 0x323af;
    }

    private static bool ContainsNonPunctuation(ReadOnlySpan<char> token)
    {
        foreach (var c in token)
        {
            if (!char.IsPunctuation(c) && !char.IsWhiteSpace(c) && !ClosingPunctuation.Contains(c) && !DirectionalMarks.Contains(c))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsArabicScriptLanguage(string code) => code is "ar" or "ur" or "fa" or "pa-arab";

    private static bool IsQuoteWordCharacter(char c) =>
        char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;

    private static bool ContainsDialogueDash(ReadOnlySpan<char> line)
    {
        for (var i = 0; i < line.Length; i++)
        {
            var dash = line[i];
            if (!DialogueDashes.Contains(dash))
            {
                continue;
            }

            if (i == line.Length - 1)
            {
                return true;
            }

            if (i == 0)
            {
                continue;
            }

            var before = line[i - 1];
            var after = line[i + 1];
            // Prose separators and Latin compounds need an RTL context around them.
            // A dash between adjacent digits retains its existing numeric direction.
            if ((char.IsWhiteSpace(before) && char.IsWhiteSpace(after)) ||
                (dash == '—' && !(char.IsDigit(before) && char.IsDigit(after))) ||
                (char.IsLetter(before) && IsLatinWordCharacter(before) && char.IsLetter(after) && IsLatinWordCharacter(after)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsLatinContraction(string text)
    {
        for (var i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == '\'' && char.IsLetter(text[i - 1]) && IsLatinWordCharacter(text[i - 1]) &&
                char.IsLetter(text[i + 1]) && IsLatinWordCharacter(text[i + 1]))
            {
                return true;
            }
        }

        return false;
    }

    private static List<(int Start, int End)> GetRtlDelimiterPairs(string text)
    {
        var pairs = text.AsSpan().IndexOfAny(BracketOpenings) >= 0 ? GetBalancedBracketPairs(text) ?? [] : [];
        if (text.AsSpan().IndexOfAny(RtlQuoteOpenings) < 0)
        {
            return pairs;
        }

        var openings = new Stack<int>();
        for (var i = 0; i < text.Length; i++)
        {
            var mark = text[i];
            var opening = RtlQuoteOpenings.IndexOf(mark);
            var closing = RtlQuoteClosings.IndexOf(mark);
            if (opening < 0 && closing < 0)
            {
                continue;
            }

            var straight = mark is '\'' or '"';
            var hasWordBefore = i > 0 && IsQuoteWordCharacter(text[i - 1]);
            var hasWordAfter = i + 1 < text.Length && IsQuoteWordCharacter(text[i + 1]);

            // Contractions and Hebrew abbreviations use the same marks as quotation pairs.
            if (hasWordBefore && hasWordAfter &&
                (mark is '\'' or '’' || (mark == '"' && IsHebrewWordCharacter(text[i - 1]) && IsHebrewWordCharacter(text[i + 1]))))
            {
                continue;
            }

            if (closing < 0 || !openings.TryPeek(out var start) || text[start] != RtlQuoteOpenings[closing] ||
                (straight && !hasWordBefore && hasWordAfter))
            {
                // With a straight mark, a preceding word also rules out a new opening.
                if (opening >= 0 && (!straight || !hasWordBefore))
                {
                    openings.Push(i);
                }

                continue;
            }

            openings.Pop();
            // Directional isolates must nest. Keep an existing bracket pair if a quote crosses it.
            if (!pairs.Any(pair => pair.Start < start && start < pair.End && pair.End < i ||
                                   start < pair.Start && pair.Start < i && i < pair.End))
            {
                pairs.Add((start, i));
            }
        }

        return pairs;
    }

    internal static List<(int Start, int End)>? GetBalancedBracketPairs(string text)
    {
        var openings = new Stack<int>();
        var pairs = new List<(int Start, int End)>();
        for (var i = 0; i < text.Length; i++)
        {
            if (BracketOpenings.Contains(text[i]))
            {
                openings.Push(i);
                continue;
            }

            var closing = BracketClosings.IndexOf(text[i]);
            if (closing < 0)
            {
                continue;
            }

            if (!openings.TryPop(out var start) || text[start] != BracketOpenings[closing])
            {
                return null;
            }

            // The ASS escape belongs to the brace, including when the group is isolated.
            if (text[start] == '{' && start > 0 && text[start - 1] == '\\')
            {
                start--;
            }

            pairs.Add((start, i));
        }

        return openings.Count == 0 ? pairs : null;
    }
}
