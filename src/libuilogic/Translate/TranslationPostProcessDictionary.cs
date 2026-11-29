using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.UiLogic.Translate;

public sealed class TranslationPostProcessDictionary
{
    public sealed record Rule(string? Replacement, IReadOnlyList<string> Suggestions, string? Note);
    public sealed record Entry(string SourceLanguage, string Source, string Draft, Rule Rule);

    private const string ResourcePrefix = "TranslationPostProcess/";
    private static readonly Regex Decorated = new(@"[<>\[\]{}♪♫\r\n\u2028\u2029]|^[-–—−]");
    private static readonly Regex LiteralRuleDelimiters = new(@"[\[\]]|\\[{}]|<(?= )|(?<= )>");
    private static readonly Lazy<Dictionary<string, string>> Resources = new(FindResources);
    private readonly Dictionary<(string Source, string Draft), Rule> _rules;

    private readonly bool _cjkSource;
    private readonly TranslationCueFormatter _formatter;

    private TranslationPostProcessDictionary(IEnumerable<Entry> entries, string sourceCode, string targetCode)
    {
        _cjkSource = TranslationCueFormatter.UsesUnspacedCjk(sourceCode);
        _formatter = new TranslationCueFormatter(targetCode);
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
        if (sourceHasLabel != draftHasLabel || HasLineBreak(sourceLabel) || HasLineBreak(draftLabel) ||
            !TryUnwrapDialogue(sourceDialogue, _cjkSource, out sourceDialogue, out var compactSource) ||
            !TryUnwrapDialogue(draftDialogue, _formatter.CjkTarget, out draftDialogue, out var compactDraft))
        {
            return null;
        }

        var rule = _rules.GetValueOrDefault((Normalize(sourceDialogue), Normalize(draftDialogue)));
        if (rule == null && (compactSource != sourceDialogue || compactDraft != draftDialogue))
        {
            rule = _rules.GetValueOrDefault((Normalize(compactSource), Normalize(compactDraft)));
        }

        if (rule == null)
        {
            return null;
        }

        // Auto Translate writes the source label in front of the draft. Keep the draft's
        // label as written: the rule replaces only the dialogue.
        string Format(string text) => draftHasLabel
            ? _formatter.FormatLabeled(draftLabel, draftLayout, text)
            : _formatter.Format(draftLayout, text);

        return rule with
        {
            Replacement = rule.Replacement == null ? null : Format(rule.Replacement),
            Suggestions = rule.Suggestions.Select(Format).ToArray(),
        };
    }

    public static IReadOnlyList<Entry> Read(string target, string? userFolder = null)
    {
        var resource = FindResource(target);
        var file = userFolder == null ? null : Path.Combine(userFolder, resource[ResourcePrefix.Length..]);
        using var stream = file != null && File.Exists(file)
            ? File.OpenRead(file)
            : typeof(TranslationPostProcessDictionary).Assembly.GetManifestResourceStream(resource)!;
        var (fileTarget, entries) = ReadJson(stream);
        if (!string.Equals(fileTarget, target, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The dictionary target does not match the selected language.");
        }

        Validate(target, entries);
        return entries;
    }

    /// <summary>
    /// Reads a dictionary in its JSON format - <c>target_language</c> plus <c>rules</c> by source
    /// language - without validating the rules (an import checks them one by one).
    /// </summary>
    public static (string Target, IReadOnlyList<Entry> Entries) ReadJson(Stream stream)
    {
        try
        {
            using var json = JsonDocument.Parse(stream);
            var target = json.RootElement.GetProperty("target_language").GetString() ?? string.Empty;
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

            return (target, entries);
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
            {
                WriteJson(stream, target, entries);
            }

            File.Move(temporaryFile, file, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryFile);
        }
    }

    /// <summary>Writes <paramref name="entries"/> in the dictionary's JSON format (also the export format).</summary>
    public static void WriteJson(Stream stream, string target, IReadOnlyList<Entry> entries)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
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

    /// <summary>The reason <paramref name="entry"/> cannot be saved for <paramref name="target"/>, or null when it can.</summary>
    public static string? GetError(string target, Entry entry)
    {
        try
        {
            ValidateEntry(target, entry);
            return null;
        }
        catch (InvalidDataException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>The key two rules collide on: the same source language, source cue and engine translation.</summary>
    public static (string Language, string Source, string Draft) GetKey(Entry entry) =>
        (entry.SourceLanguage.ToLowerInvariant(), Normalize(entry.Source), Normalize(entry.Draft));

    private static void Validate(string target, IReadOnlyList<Entry> entries)
    {
        var keys = new HashSet<(string Language, string Source, string Draft)>();
        foreach (var entry in entries)
        {
            ValidateEntry(target, entry);
            if (!keys.Add(GetKey(entry)))
            {
                throw new InvalidDataException("A rule already exists for this source cue and engine translation.");
            }
        }
    }

    private static void ValidateEntry(string target, Entry entry)
    {
        var targetCode = target.ToLowerInvariant();
        var allowLiteralBrackets = targetCode == "he" || TranslationCueFormatter.IsArabicScriptLanguage(targetCode);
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

        // Match compares the dialogue after a speaker label, so a rule with a label never applies.
        if (new[] { entry.Source, entry.Draft }.Concat(replacement != null ? [replacement] : suggestions)
            .Any(text => SpeakerLabelPrefix.TrySplit(text, out _, out _)))
        {
            throw new InvalidDataException("Remove the speaker label. Rules apply to the dialogue after a label.");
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
                if (!TranslationCueFormatter.IsCjkAt(previous, lastCharacter) && !TranslationCueFormatter.IsCjkAt(lines[i], 0))
                {
                    joined.Append(' ');
                }

                joined.Append(lines[i]);
            }

            compact = joined.ToString();
        }

        return true;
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
            TranslationCueFormatter.GetBalancedBracketPairs(text) is { Count: > 0 } pairs &&
            !pairs.Any(pair => SpeakerLabelPrefix.TrySplit(text[pair.Start..], out _, out _) ||
                (text[pair.Start] == '\\' && text.AsSpan(pair.Start + 2, pair.End - pair.Start - 2).TrimStart().StartsWith("\\")));
    }

    internal static bool HasLineBreak(string text) => text.IndexOfAny(['\r', '\n', '\u2028', '\u2029']) >= 0;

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

        // Dari is not Iranian Persian, so it must not use the fa dictionary.
        if (code is "fa-af" or "prs" || iso is "fa-af" or "prs" || code.StartsWith("prs-", StringComparison.Ordinal) ||
            iso.StartsWith("prs-", StringComparison.Ordinal))
        {
            return "prs";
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
