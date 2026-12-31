using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <param name="FirstIndex">Index of the first heard word.</param>
/// <param name="Count">How many heard words the entry covers (a phrase covers several).</param>
public sealed record SwearWordHit(int FirstIndex, int Count, SwearWord Word)
{
    public int LastIndex => FirstIndex + Count - 1;
}

/// <summary>
/// Finds the entries of a swear word list in the words speech-to-text heard. Whole words only, so
/// "class" is not a hit for "ass". Phrases win over single words, and an exact entry over one with "*".
/// </summary>
public sealed class SwearWordMatcher
{
    private sealed record Entry(string[] Tokens, SwearWord Word)
    {
        public bool HasWildcard => Tokens[^1].EndsWith('*');
        public int Length => Word.Text.Length;
    }

    private readonly List<Entry> _entries;

    public SwearWordMatcher(IEnumerable<SwearWord> words, bool includeMild)
    {
        _entries = words
            .Where(p => includeMild || !p.IsMild)
            .Select(p => new Entry(p.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(NormalizeEntryToken).ToArray(), p))
            .Where(p => p.Tokens.Length > 0 && p.Tokens.All(t => t.Trim('*').Length > 0))
            .OrderByDescending(p => p.Tokens.Length)
            .ThenBy(p => p.HasWildcard)
            .ThenByDescending(p => p.Length)
            .ToList();
    }

    public List<SwearWordHit> Find(IReadOnlyList<SpeechToTextCheck.HeardWord> heardWords)
    {
        var tokens = heardWords.Select(p => Normalize(p.Word)).ToArray();
        var hits = new List<SwearWordHit>();
        for (var i = 0; i < tokens.Length; i++)
        {
            var entry = _entries.FirstOrDefault(p => IsMatch(p, tokens, i));
            if (entry != null)
            {
                hits.Add(new SwearWordHit(i, entry.Tokens.Length, entry.Word));
                i += entry.Tokens.Length - 1;
            }
        }

        return hits;
    }

    internal bool HasUnexpectedSwearWord(string spokenText, IReadOnlyList<SpeechToTextCheck.HeardWord> heard)
    {
        // A sentence can contain words deliberately left alone. Check which ones, not just how many.
        static string Phrase(IReadOnlyList<SpeechToTextCheck.HeardWord> words, SwearWordHit hit) =>
            string.Join(' ', words.Skip(hit.FirstIndex).Take(hit.Count).Select(word => Normalize(word.Word)));

        var asked = spokenText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new SpeechToTextCheck.HeardWord(word, 0, 0)).ToList();
        var allowed = Find(asked).Select(hit => Phrase(asked, hit)).ToList();
        foreach (var hit in Find(heard))
        {
            var phrase = Phrase(heard, hit);
            // The verification audio repeats a single word.
            if (asked.Count == 1 ? !allowed.Contains(phrase) : !allowed.Remove(phrase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMatch(Entry entry, string[] tokens, int index)
    {
        if (index + entry.Tokens.Length > tokens.Length)
        {
            return false;
        }

        for (var i = 0; i < entry.Tokens.Length; i++)
        {
            if (!IsTokenMatch(entry.Tokens[i], tokens[index + i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTokenMatch(string pattern, string token)
    {
        if (IsPlainMatch(pattern, token) || (IsPossessive(token) && IsPlainMatch(pattern, token[..^2])))
        {
            return true;
        }

        // French and Italian join a short word to the next one: "l'enculé", "dell'idiota".
        var apostrophe = token.IndexOf('\'');
        return apostrophe is > 0 and <= 5 && IsPlainMatch(pattern, token[(apostrophe + 1)..]);
    }

    private static bool IsPlainMatch(string pattern, string token) => pattern.EndsWith('*')
        ? token.StartsWith(pattern[..^1], StringComparison.Ordinal)
        : token == pattern;

    /// <summary>"shit's", for both "of the shit" and "the shit is".</summary>
    internal static bool IsPossessive(string token) => token.EndsWith("'s", StringComparison.Ordinal);

    private static string NormalizeEntryToken(string token) =>
        Normalize(token) + (token.EndsWith('*') ? "*" : string.Empty);

    /// <summary>Lower case without the punctuation around the word.</summary>
    internal static string Normalize(string word)
    {
        var text = word.Normalize().ToLowerInvariant().Replace('\u2019', '\'');
        var start = 0;
        var end = text.Length;
        while (start < end && !char.IsLetterOrDigit(text[start]))
        {
            start++;
        }

        while (end > start && !char.IsLetterOrDigit(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }
}
