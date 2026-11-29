using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;

namespace Nikse.SubtitleEdit.UiLogic.Translate;

public sealed class TranslationPostProcessDictionary
{
    public sealed record Rule(string? Replacement, IReadOnlyList<string> Suggestions, string? Note);
    public sealed record Entry(string SourceLanguage, string Source, string Draft, Rule Rule);

    private const string ResourcePrefix = "TranslationPostProcess/";
    private static readonly Regex Decorated = new(@"[<>\[\]{}♪♫\r\n\u2028\u2029]|^[-–—−]");
    private static readonly Regex LiteralRuleDelimiters = new(@"[\[\]]|\\[{}]|<(?= )|(?<= )>");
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
    private static readonly Lazy<Dictionary<string, string>> Resources = new(FindResources);
    private readonly Dictionary<(string Source, string Draft), Rule> _rules;

    private readonly bool _cjkSource;
    private readonly bool _cjkTarget;
    private readonly bool _japaneseTarget;
    private readonly bool _germanTarget;
    private readonly bool _hebrewTarget;
    private readonly bool _arabicScriptTarget;
    private bool RtlTarget => _hebrewTarget || _arabicScriptTarget;

    private TranslationPostProcessDictionary(IEnumerable<Entry> entries, string sourceCode, string targetCode)
    {
        _cjkSource = UsesUnspacedCjk(sourceCode);
        _cjkTarget = UsesUnspacedCjk(targetCode);
        _japaneseTarget = targetCode == "ja";
        _germanTarget = targetCode == "de";
        _hebrewTarget = targetCode == "he";
        _arabicScriptTarget = IsArabicScriptLanguage(targetCode);
        _rules = entries.ToDictionary(entry => (Normalize(entry.Source), Normalize(entry.Draft)), entry => entry.Rule);
    }

    public static IEnumerable<string> Languages => Resources.Value.Keys.Order(StringComparer.Ordinal);

    public static TranslationPostProcessDictionary? Get(TranslationPair? source, TranslationPair? target, string? userFolder = null)
    {
        if (source == null || target == null)
        {
            return null;
        }

        var sourceCode = GetLanguage(source);
        var targetCode = GetLanguage(target);
        if (!Resources.Value.ContainsKey(targetCode))
        {
            return null;
        }

        IReadOnlyList<Entry> entries;
        try
        {
            entries = Read(targetCode, userFolder);
        }
        catch (Exception ex) when (userFolder != null && ex is (IOException or UnauthorizedAccessException or JsonException or InvalidDataException))
        {
            // A damaged or inaccessible user file should not interrupt translation.
            entries = Read(targetCode);
        }

        var rules = entries.Where(entry => entry.SourceLanguage.Equals(sourceCode, StringComparison.OrdinalIgnoreCase)).ToList();
        return rules.Count == 0 ? null : new TranslationPostProcessDictionary(rules, sourceCode, targetCode);
    }

    public Rule? Match(string source, string draft)
    {
        var sourceHasLabel = SpeakerLabelPrefix.TrySplit(source, out var sourceLabel, out var sourceDialogue);
        var draftHasLabel = SpeakerLabelPrefix.TrySplit(draft, out var draftLabel, out var draftDialogue);
        var draftLayout = draftDialogue;
        var compactSource = sourceDialogue;
        var compactDraft = draftDialogue;
        if (sourceHasLabel != draftHasLabel)
        {
            return null;
        }

        if (draftHasLabel)
        {
            if (HasLineBreak(sourceLabel) || HasLineBreak(draftLabel) ||
                !TryUnwrapDialogue(sourceDialogue, _cjkSource, out sourceDialogue, out compactSource) ||
                !TryUnwrapDialogue(draftDialogue, _cjkTarget, out draftDialogue, out compactDraft))
            {
                return null;
            }
        }
        else if (Decorated.IsMatch(sourceDialogue) || Decorated.IsMatch(draftDialogue))
        {
            return null;
        }

        var rule = _rules.GetValueOrDefault((Normalize(sourceDialogue), Normalize(draftDialogue)));
        if (rule == null && (compactSource != sourceDialogue || compactDraft != draftDialogue))
        {
            rule = _rules.GetValueOrDefault((Normalize(compactSource), Normalize(compactDraft)));
        }

        if (rule == null || !draftHasLabel)
        {
            return rule;
        }

        return rule with
        {
            Replacement = rule.Replacement == null ? null : FormatLabeledReplacement(draftLabel, draftLayout, rule.Replacement),
            Suggestions = rule.Suggestions.Select(suggestion => FormatLabeledReplacement(draftLabel, draftLayout, suggestion)).ToArray(),
        };
    }

    public static IReadOnlyList<Entry> Read(string target, string? userFolder = null)
    {
        var resource = FindResource(target);
        var file = userFolder == null ? null : Path.Combine(userFolder, resource[ResourcePrefix.Length..]);
        using var stream = file != null && File.Exists(file)
            ? File.OpenRead(file)
            : typeof(TranslationPostProcessDictionary).Assembly.GetManifestResourceStream(resource)!;
        using var json = JsonDocument.Parse(stream);
        try
        {
            if (!string.Equals(json.RootElement.GetProperty("target_language").GetString(), target, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The dictionary target does not match the selected language.");
            }

            var entries = new List<Entry>();
            foreach (var source in json.RootElement.GetProperty("rules").EnumerateObject())
            {
                foreach (var item in source.Value.EnumerateArray())
                {
                    var replacement = item.TryGetProperty("replacement", out var value) ? value.GetString() : null;
                    var suggestions = item.TryGetProperty("suggestions", out var options)
                        ? options.EnumerateArray().Select(option => option.GetString() ?? string.Empty).ToArray()
                        : Array.Empty<string>();
                    var note = item.TryGetProperty("note", out var description) ? description.GetString() : null;
                    var rule = new Rule(replacement, suggestions, note);
                    entries.Add(new Entry(source.Name, item.GetProperty("source").GetString() ?? string.Empty,
                        item.GetProperty("draft").GetString() ?? string.Empty, rule));
                }
            }

            Validate(target, entries);
            return entries;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("Invalid post-processing dictionary.", ex);
        }
    }

    public static void Save(string target, IReadOnlyList<Entry> entries, string userFolder)
    {
        var resource = FindResource(target);
        Validate(target, entries);
        Directory.CreateDirectory(userFolder);
        var file = Path.Combine(userFolder, resource[ResourcePrefix.Length..]);
        var temporaryFile = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = File.Create(temporaryFile))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteString("target_language", target);
                writer.WriteStartObject("rules");
                foreach (var group in entries.GroupBy(entry => entry.SourceLanguage, StringComparer.OrdinalIgnoreCase))
                {
                    writer.WriteStartArray(group.Key);
                    foreach (var entry in group)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("source", entry.Source);
                        writer.WriteString("draft", entry.Draft);
                        if (entry.Rule.Replacement is { } replacement)
                        {
                            writer.WriteString("replacement", replacement);
                        }
                        else
                        {
                            writer.WriteStartArray("suggestions");
                            foreach (var suggestion in entry.Rule.Suggestions)
                            {
                                writer.WriteStringValue(suggestion);
                            }

                            writer.WriteEndArray();
                        }

                        if (!string.IsNullOrEmpty(entry.Rule.Note))
                        {
                            writer.WriteString("note", entry.Rule.Note);
                        }

                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            File.Move(temporaryFile, file, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryFile);
        }
    }

    private static void Validate(string target, IReadOnlyList<Entry> entries)
    {
        var targetCode = target.ToLowerInvariant();
        var allowLiteralBrackets = targetCode == "he" || IsArabicScriptLanguage(targetCode);
        var keys = new HashSet<(string Language, string Source, string Draft)>();
        foreach (var entry in entries)
        {
            var language = entry.SourceLanguage.ToLowerInvariant();
            if (!Resources.Value.ContainsKey(language) || language == targetCode)
            {
                throw new InvalidDataException("Choose a different source language.");
            }

            var replacement = entry.Rule.Replacement;
            var suggestions = entry.Rule.Suggestions;
            if (!IsPlainCue(entry.Source) || !IsPlainCue(entry.Draft) ||
                (replacement != null
                    ? !IsValidRuleOutput(replacement, allowLiteralBrackets) || suggestions.Count != 0
                    : suggestions.Count == 0 || !suggestions.All(text => IsValidRuleOutput(text, allowLiteralBrackets))))
            {
                throw new InvalidDataException("Enter a plain, single-line source cue, engine translation, and replacement or suggestions.");
            }

            if (!keys.Add((language, Normalize(entry.Source), Normalize(entry.Draft))))
            {
                throw new InvalidDataException("A rule already exists for this source cue and engine translation.");
            }
        }
    }

    // The subtitle layout can wrap one speaker's dialogue after translation. Match the
    // words across that wrap while still rejecting markup and additional speaker turns.
    private static bool TryUnwrapDialogue(string dialogue, bool cjk, out string unwrapped, out string compact)
    {
        if (!HasLineBreak(dialogue))
        {
            compact = unwrapped = dialogue;
            return IsPlainCue(dialogue);
        }

        var lines = dialogue.Replace("\r\n", "\n").Split(['\r', '\n', '\u2028', '\u2029'],
            StringSplitOptions.TrimEntries);
        if (lines.Any(line => !IsPlainCue(line) || SpeakerLabelPrefix.TrySplit(line, out _, out _)))
        {
            compact = unwrapped = string.Empty;
            return false;
        }

        compact = unwrapped = string.Join(' ', lines);
        if (cjk)
        {
            // Chinese and Japanese wraps do not normally imply spaces. Keep spaces between Latin
            // fragments and try the original space-joined lookup before using this form.
            var joined = new StringBuilder(lines[0]);
            for (var i = 1; i < lines.Length; i++)
            {
                var previous = lines[i - 1];
                var lastCharacter = previous.Length - (char.IsLowSurrogate(previous[^1]) && previous.Length > 1 ? 2 : 1);
                if (!IsCjkAt(previous, lastCharacter) && !IsCjkAt(lines[i], 0))
                {
                    joined.Append(' ');
                }

                joined.Append(lines[i]);
            }

            compact = joined.ToString();
        }

        return true;
    }

    private string FormatLabeledReplacement(string label, string draft, string replacement)
    {
        var wrapped = RestoreLineBreaks(draft, replacement);
        if (!RtlTarget || (wrapped.AsSpan().IndexOfAny(TerminalPunctuationNeedingDirection) < 0 &&
            wrapped.AsSpan().IndexOfAny(BracketOpenings + RtlQuoteOpenings + DialogueDashes + Slashes) < 0 &&
            !wrapped.Any(IsNumberAffix)))
        {
            return label + wrapped;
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

        var dialogue = string.Concat(lines);
        if (dialogue.Contains('\\'))
        {
            // libass treats these sequences as line breaks or a hard space. A word joiner
            // preserves the literal backslash and letter in a path without creating a gap.
            dialogue = SlashRunCandidates.Replace(dialogue, match => IsLatinSlashRun(match.Value)
                ? AssTextEscape.Replace(match.Value, "\\\u2060")
                : match.Value);
        }

        return label + dialogue;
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
        if (!HasLineBreak(draft))
        {
            return replacement;
        }

        var layout = LineBreaks.Split(draft);
        var units = GetWrapUnitStarts(replacement);
        if (_cjkTarget && units.Count <= ShortCjkWrapUnits && units.Any(start => IsCjkAt(replacement, start)))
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
            if (!_cjkTarget)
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

    private static bool UsesUnspacedCjk(string language) => language is "ja" or "zh-hans" or "zh-hant";

    private static bool IsCjkAt(string text, int index)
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

    private static bool IsArabicScriptLanguage(string code) => code is "ar" or "ur" or "fa" or "pa-arab";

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

    private static List<(int Start, int End)>? GetBalancedBracketPairs(string text)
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

    private static bool IsValidRuleOutput(string text, bool allowLiteralBrackets)
    {
        if (IsPlainCue(text))
        {
            return true;
        }

        // Only explicitly literal output can use ASCII bracket forms that resemble markup.
        // SRT-to-ASS rendering needs escaped braces and spaces inside ASCII angle brackets.
        return allowLiteralBrackets && IsPlainCue(LiteralRuleDelimiters.Replace(text, "")) &&
            GetBalancedBracketPairs(text) is { Count: > 0 } pairs &&
            !pairs.Any(pair => SpeakerLabelPrefix.TrySplit(text[pair.Start..], out _, out _) ||
                (text[pair.Start] == '\\' && text.AsSpan(pair.Start + 2, pair.End - pair.Start - 2).TrimStart().StartsWith("\\")));
    }

    private static bool HasLineBreak(string text) => text.IndexOfAny(['\r', '\n', '\u2028', '\u2029']) >= 0;

    private static bool IsPlainCue(string text) => !string.IsNullOrWhiteSpace(text) && !Decorated.IsMatch(text);
    private static string Normalize(string text) => text.Normalize(NormalizationForm.FormC).Replace('’', '\'');

    private static string FindResource(string target) => Resources.Value.TryGetValue(target, out var resource)
        ? resource
        : throw new ArgumentException("Unsupported target language.", nameof(target));

    private static Dictionary<string, string> FindResources() => typeof(TranslationPostProcessDictionary).Assembly
        .GetManifestResourceNames()
        .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
        .ToDictionary(name => Path.GetFileNameWithoutExtension(name[ResourcePrefix.Length..]), StringComparer.OrdinalIgnoreCase);

    public static string GetLanguage(TranslationPair language)
    {
        var code = language.Code.Replace('_', '-').ToLowerInvariant();
        var iso = language.TwoLetterIsoLanguageName.Replace('_', '-').ToLowerInvariant();
        if (code is "pt-br" or "pt-pt")
        {
            return code;
        }

        if (iso is "pt-br" or "pt-pt")
        {
            return iso;
        }

        if (iso.StartsWith("zh", StringComparison.Ordinal))
        {
            if (code is "zh-hans" or "zho-hans" or "zh-cn" or "zh-sg" || iso is "zh-hans" or "zh-cn" or "zh-sg" ||
                language.Name.Contains("Simplified", StringComparison.OrdinalIgnoreCase))
            {
                return "zh-hans";
            }

            if (code is "zh-hant" or "zho-hant" or "zh-tw" or "zh-hk" || iso is "zh-hant" or "zh-tw" or "zh-hk" ||
                language.Name.Contains("Traditional", StringComparison.OrdinalIgnoreCase))
            {
                return "zh-hant";
            }
        }

        if (IsShahmukhiPunjabi(code) || IsShahmukhiPunjabi(iso))
        {
            return "pa-arab";
        }

        var neutral = (iso.Length == 0 ? code : iso).Split('-')[0];
        if ((neutral is "ms" or "msa" or "may" or "zsm") && (code.Split('-').Contains("arab") || iso.Split('-').Contains("arab")))
        {
            return "ms-arab";
        }

        return neutral switch
        {
            "no" => "nb",
            "hin" => "hi",
            "ben" => "bn",
            "urd" => "ur",
            "pan" => "pa",
            "fas" or "pes" => "fa",
            "iw" or "heb" => "he",
            "tha" => "th",
            "tam" => "ta",
            "tel" => "te",
            "mar" => "mr",
            "mal" => "ml",
            "kan" => "kn",
            "guj" => "gu",
            "msa" or "may" or "zsm" => "ms",
            "swa" or "swh" => "sw",
            _ => neutral,
        };
    }

    private static bool IsShahmukhiPunjabi(string tag)
    {
        var parts = tag.Split('-');
        return parts[0] == "pnb" ||
            (parts[0] is "pa" or "pan" && (parts.Contains("arab") || (parts.Contains("pk") && !parts.Contains("guru"))));
    }
}
