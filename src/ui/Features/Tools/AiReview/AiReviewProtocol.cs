using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Tools.AiReview;

public enum ReviewCategory
{
    Spelling,
    Grammar,
    Punctuation,
    Casing,
    Other,
}

public record AiReviewChange(int Number, string NewText, string Reason, ReviewCategory Category);

/// <summary>
/// The wire format between Subtitle Edit and the model: numbered lines in, a strict JSON object
/// with only the changed lines out. The protocol text is appended to the user's editable
/// instructions so prompt edits cannot break the parsing contract.
/// </summary>
public static class AiReviewProtocol
{
    private static readonly Regex TagRegex = new Regex(@"<[^>]*>|\{\\[^}]*\}", RegexOptions.Compiled);

    internal static StrippedLine PrepareLine(string text)
    {
        var line = StrippedLine.Strip(text);
        var (prefix, inner, suffix) = SubtitleMarkup.SplitWrappers(line.Text);
        return new StrippedLine(line.Prefix + prefix, inner, suffix + line.Suffix);
    }

    internal static string RestoreLine(StrippedLine line, string answer)
    {
        if (line.Text.Contains('<') && !line.Text.Contains(@"{\") && !answer.Contains(@"{\"))
        {
            answer = RestoreInlineEdit(line.Text, answer);
        }
        else if (!TagRegex.IsMatch(line.Text) && answer.Contains('<'))
        {
            answer = SubtitleMarkup.RemoveGeneratedWrappers(answer.Trim());
        }

        return string.IsNullOrWhiteSpace(answer) ? string.Empty : line.Restore(answer);
    }

    // Keep a spelling correction even when the model dropped or moved inline
    // formatting. Only project a single word edit onto the original, with the
    // surrounding text unchanged and no formatting boundary inside that word.
    private static readonly Regex Word = new Regex(@"\w+", RegexOptions.Compiled);

    private static string RestoreInlineEdit(string original, string answer)
    {
        var before = TagRegex.Replace(original, string.Empty);
        var after = TagRegex.Replace(answer, string.Empty);
        if (before == after)
        {
            return original;
        }

        var words = Word.Matches(before);
        var edited = Word.Matches(after);
        if (words.Count != edited.Count)
        {
            return answer;
        }

        for (var i = 0; i < words.Count; i++)
        {
            var oldWord = words[i];
            var newWord = edited[i];
            if (oldWord.Value == newWord.Value)
            {
                continue;
            }

            if (!before.AsSpan(0, oldWord.Index).SequenceEqual(after.AsSpan(0, newWord.Index)) ||
                !before.AsSpan(oldWord.Index + oldWord.Length).SequenceEqual(after.AsSpan(newWord.Index + newWord.Length)))
            {
                return answer;
            }

            var index = oldWord.Index;
            foreach (var tag in TagRegex.EnumerateMatches(original))
            {
                if (tag.Index > index)
                {
                    break;
                }

                index += tag.Length;
            }

            return original.AsSpan(index).StartsWith(oldWord.Value, StringComparison.Ordinal)
                ? original[..index] + newWord.Value + original[(index + oldWord.Length)..]
                : answer;
        }

        return answer;
    }

    public const string ProtocolText =
        "\n\nThe user message is a JSON object. \"lines\" holds the subtitle lines to review, each with a line number \"n\" and its \"text\" " +
        "(a \"\\n\" inside a text is a line break inside that subtitle and must be kept). A line may also carry an \"actor\" " +
        "(who speaks) and a \"style\" (e.g. a sign or song style) - use them only as context, never return them. " +
        "\"context_before\" and \"context_after\" are read-only surrounding lines - never change or return those. A sentence may continue across several lines; correct it across " +
        "the lines, but never move words from one line to another.\n" +
        "Answer with ONLY a JSON object, no other text: {\"changes\":[{\"n\":<line number>,\"orig\":\"<that line's text, copied unchanged>\"," +
        "\"text\":\"<full corrected text>\",\"reason\":\"<short reason>\",\"category\":\"spelling|grammar|punctuation|casing|other\"}]}. " +
        "\"orig\" must be the exact original text of line \"n\" - it is used to verify the line number. " +
        "Include only lines that actually need a correction; if none do, answer {\"changes\":[]}.";

    public const string ContextHeading =
        "Reference information about this video (authoritative for the spelling of names and terms - use it as context only, never copy it into the subtitles):";

    /// <summary>
    /// The user's instructions, then the optional reference context (names, terms, synopsis), then
    /// the fixed protocol - the protocol stays last so neither the prompt nor the context can
    /// override the answer format.
    /// </summary>
    public static string BuildSystemPrompt(string instructions, string languageName, string? context = null)
    {
        var prompt = (instructions ?? string.Empty).Replace("{language}", languageName);
        if (!string.IsNullOrWhiteSpace(context))
        {
            prompt += "\n\n" + ContextHeading + "\n" + context.Trim();
        }

        return prompt + ProtocolText;
    }

    /// <summary>
    /// Writer options for everything the model reads: the default encoder would turn every
    /// non-ASCII character into a \uXXXX escape, and the server decodes only the request's outer
    /// JSON layer, so escapes inside the user message reach the model as literal text (same fix
    /// as the advanced translate engines' protocol).
    /// </summary>
    internal static readonly JsonWriterOptions WireOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string BuildUserContent(ReviewChunk chunk)
    {
        using var stream = new System.IO.MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WireOptions))
        {
            writer.WriteStartObject();
            WriteLines(writer, "context_before", chunk.ContextBefore);
            WriteLines(writer, "lines", chunk.Lines);
            WriteLines(writer, "context_after", chunk.ContextAfter);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteLines(Utf8JsonWriter writer, string name, List<ReviewLine> lines)
    {
        writer.WriteStartArray(name);
        foreach (var line in lines)
        {
            writer.WriteStartObject();
            writer.WriteNumber("n", line.Number);
            writer.WriteString("text", line.Text.Replace(Environment.NewLine, "\n"));
            if (!string.IsNullOrWhiteSpace(line.Actor))
            {
                writer.WriteString("actor", line.Actor.Trim());
            }

            if (!string.IsNullOrWhiteSpace(line.Style))
            {
                writer.WriteString("style", line.Style.Trim());
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// Parses the model reply. Tolerates markdown fences and stray prose around the JSON object.
    /// Only changes for numbers in <paramref name="editableLines"/> (number -> current text) are
    /// returned. When the model echoes the original text ("orig"), the echo is checked against
    /// line "n": a change whose echo clearly belongs to a different editable line is remapped to
    /// that line, and a change whose echo matches no editable line is dropped - small models
    /// periodically shift their line numbers by one and would otherwise pair a correction with
    /// the wrong "before" line.
    /// </summary>
    public static List<AiReviewChange> ParseChanges(string responseText, IReadOnlyDictionary<int, string> editableLines, Action<string>? log = null)
    {
        var changes = new List<AiReviewChange>();
        var json = ExtractJsonObject(responseText);
        if (json == null)
        {
            return changes;
        }

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("changes", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return changes;
        }

        var usedNumbers = new HashSet<int>();
        foreach (var element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object ||
                !element.TryGetProperty("n", out var nElement) ||
                !element.TryGetProperty("text", out var textElement) ||
                textElement.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            int number;
            if (nElement.ValueKind == JsonValueKind.Number && nElement.TryGetInt32(out var n))
            {
                number = n;
            }
            else if (nElement.ValueKind == JsonValueKind.String && int.TryParse(nElement.GetString(), out var ns))
            {
                number = ns;
            }
            else
            {
                continue;
            }

            var text = (textElement.GetString() ?? string.Empty).Replace("\r\n", "\n").Replace("\n", Environment.NewLine).Trim();
            if (text.Length == 0)
            {
                continue;
            }

            var orig = element.TryGetProperty("orig", out var origElement) && origElement.ValueKind == JsonValueKind.String
                ? origElement.GetString() ?? string.Empty
                : string.Empty;
            var modelNumber = number;
            number = VerifyNumberAgainstEcho(number, orig, text, editableLines);
            if (number < 0)
            {
                log?.Invoke(editableLines.ContainsKey(modelNumber)
                    ? $"AI review: dropped change for line {modelNumber} - the echoed original does not identify a single line in the batch (echo: \"{orig}\")"
                    : $"AI review: dropped change for line {modelNumber} - the line is outside the batch and the echo does not identify one (echo: \"{orig}\")");
                continue; // no editable line to pin the change to
            }

            if (number != modelNumber)
            {
                log?.Invoke($"AI review: remapped change from line {modelNumber} to {number} - the echoed original belongs to line {number}");
            }

            var echoNumber = number;
            number = RemapByContent(number, text, editableLines);
            if (number != echoNumber)
            {
                log?.Invoke($"AI review: remapped change from line {echoNumber} to {number} - the correction barely resembles line {echoNumber} but is a near-copy of line {number} (shifted line numbers)");
            }

            if (!usedNumbers.Add(number))
            {
                log?.Invoke($"AI review: dropped change for line {number} - that line already has a change");
                continue; // that line already has a change
            }

            var reason = element.TryGetProperty("reason", out var reasonElement) && reasonElement.ValueKind == JsonValueKind.String
                ? reasonElement.GetString() ?? string.Empty
                : string.Empty;
            var category = ParseCategory(element.TryGetProperty("category", out var categoryElement) && categoryElement.ValueKind == JsonValueKind.String
                ? categoryElement.GetString()
                : null);

            changes.Add(new AiReviewChange(number, text, reason, category));
        }

        return changes;
    }

    /// <summary>
    /// Checks the model's echo of the original text against line <paramref name="number"/>.
    /// Returns the number to use for the change, or -1 when the change should be dropped.
    /// An echo that just repeats the corrected text carries no information and is ignored.
    /// <paramref name="number"/> may point outside the batch (a shifted model pushes the
    /// last lines' corrections past the end): the echo scan can still rescue those, so the
    /// out-of-batch check happens here, after the echo is read, not before.
    /// </summary>
    private static int VerifyNumberAgainstEcho(int number, string orig, string text, IReadOnlyDictionary<int, string> editableLines)
    {
        var known = editableLines.TryGetValue(number, out var numberText);
        var origKey = NormalizeForMatch(orig);
        if (origKey.Length == 0 || origKey == NormalizeForMatch(text))
        {
            // No usable echo - trust the model's line number, if it names an editable line.
            return known ? number : -1;
        }

        if (known && origKey == NormalizeForMatch(numberText!))
        {
            return number; // echo confirms the line number
        }

        // the echo does not match line "n" - remap if it matches exactly one other editable line
        var match = -1;
        foreach (var line in editableLines)
        {
            if (NormalizeForMatch(line.Value) == origKey)
            {
                if (match >= 0)
                {
                    return -1; // ambiguous
                }

                match = line.Key;
            }
        }

        if (match >= 0)
        {
            return match;
        }

        // no exact match anywhere; accept a near-exact echo of line "n" (models often normalize
        // quotes or dashes when copying), otherwise the change points at an unknown line - drop it
        return known && GetSimilarityPercent(orig, numberText!) >= 90 ? number : -1;
    }

    /// <summary>
    /// Content-based fallback for shifted line numbers when the echo failed to catch them -
    /// small models often copy the corrected text into "orig", and an echo that repeats the
    /// correction carries no information, so the (wrong) line number gets trusted. A real
    /// correction keeps most of its line's characters, so a "correction" that barely resembles
    /// line "n" but is a near-copy of exactly one other line in the batch almost certainly
    /// belongs to that line: remap it there. Observed in the wild as a clean 3-line shift
    /// across a whole batch. Ambiguous matches (near-duplicate lines, e.g. song refrains)
    /// keep the model's number; the view model then flags the low similarity as a warning.
    /// </summary>
    private static int RemapByContent(int number, string text, IReadOnlyDictionary<int, string> editableLines)
    {
        if (GetSimilarityPercent(text, editableLines[number]) >= 50)
        {
            return number; // resembles its own line - a plausible correction
        }

        var match = -1;
        foreach (var line in editableLines)
        {
            if (line.Key != number && GetSimilarityPercent(text, line.Value) >= 75)
            {
                if (match >= 0)
                {
                    return number; // ambiguous - leave it, the UI will flag it
                }

                match = line.Key;
            }
        }

        return match >= 0 ? match : number;
    }

    /// <summary>
    /// True when <paramref name="after"/> barely resembles <paramref name="before"/> but is a
    /// (near-)copy of one of <paramref name="neighborTexts"/> - the fingerprint of a model that
    /// shifted its line numbers, pairing line n's correction with line n±1.
    /// </summary>
    public static bool LooksMisaligned(string before, string after, IEnumerable<string> neighborTexts)
    {
        var own = GetSimilarityPercent(before, after);
        if (own >= 50)
        {
            return false;
        }

        foreach (var neighbor in neighborTexts)
        {
            var similarity = GetSimilarityPercent(after, neighbor);
            if (similarity >= 75 && similarity > own)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Levenshtein ratio in percent over tag-stripped, lower-cased, whitespace-free text.</summary>
    internal static int GetSimilarityPercent(string a, string b)
    {
        var s1 = NormalizeForMatch(a);
        var s2 = NormalizeForMatch(b);
        if (s1.Length == 0 && s2.Length == 0)
        {
            return 100;
        }

        if (s1.Length == 0 || s2.Length == 0)
        {
            return 0;
        }

        var maxLength = Math.Max(s1.Length, s2.Length);
        return (int)Math.Round(100.0 * (maxLength - GetLevenshteinDistance(s1, s2)) / maxLength);
    }

    private static string NormalizeForMatch(string text)
    {
        var s = TagRegex.Replace(text ?? string.Empty, string.Empty);
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (!char.IsWhiteSpace(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString();
    }

    private static int GetLevenshteinDistance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    /// <summary>True when both texts contain the same formatting tags in the same order.</summary>
    public static bool TagsMatch(string before, string after)
    {
        // Compare tags in order without building two concatenated strings.
        var original = TagRegex.EnumerateMatches(before);
        var edited = TagRegex.EnumerateMatches(after);
        while (original.MoveNext())
        {
            if (!edited.MoveNext())
            {
                return false;
            }

            var left = original.Current;
            var right = edited.Current;
            if (!before.AsSpan(left.Index, left.Length).SequenceEqual(after.AsSpan(right.Index, right.Length)))
            {
                return false;
            }
        }

        if (edited.MoveNext())
        {
            return false;
        }

        // A model can keep the tag sequence but transfer emphasis to a different
        // word. For punctuation-only edits every word boundary is still known.
        if (before.Contains('<'))
        {
            var originalParts = TagRegex.Split(before);
            var editedParts = TagRegex.Split(after);
            if (originalParts.Length > 1 && SameWords(string.Concat(originalParts), string.Concat(editedParts)))
            {
                for (var i = 0; i < originalParts.Length; i++)
                {
                    if (!SameWords(originalParts[i], editedParts[i]))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private static bool SameWords(string left, string right)
    {
        var a = Word.EnumerateMatches(left);
        var b = Word.EnumerateMatches(right);
        while (a.MoveNext())
        {
            if (!b.MoveNext() || !left.AsSpan(a.Current.Index, a.Current.Length)
                    .Equals(right.AsSpan(b.Current.Index, b.Current.Length), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return !b.MoveNext();
    }

    private static ReviewCategory ParseCategory(string? value)
    {
        var s = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (s.Contains("spell") || s.Contains("typo"))
        {
            return ReviewCategory.Spelling;
        }

        if (s.Contains("grammar") || s.Contains("tense") || s.Contains("agreement"))
        {
            return ReviewCategory.Grammar;
        }

        if (s.Contains("punct") || s.Contains("comma") || s.Contains("period"))
        {
            return ReviewCategory.Punctuation;
        }

        if (s.Contains("cas") || s.Contains("capital"))
        {
            return ReviewCategory.Casing;
        }

        return ReviewCategory.Other;
    }

    internal static string? ExtractJsonObject(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        var candidate = text.Substring(start, end - start + 1);
        try
        {
            using var _ = JsonDocument.Parse(candidate);
            return candidate;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
