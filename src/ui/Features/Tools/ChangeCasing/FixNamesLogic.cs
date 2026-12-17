using System;
using System.Collections.Generic;
using System.Linq;
using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.Features.Tools.ChangeCasing;

/// <summary>
/// The dialog and batch conversion use the same matches. Keep the whole dictionary
/// during application: an already correct Cape Cod still protects Cod when COD
/// was selected for a different occurrence.
/// </summary>
internal sealed class FixNamesLogic
{
    private const string PrefixChars = "([ --'>\r\n¿¡\"”“„";
    private const string SuffixChars = " ,.!?:;…')]<-\"\r\n”";
    private static readonly string[] CommonWords = ["US", "Lane", "Bill", "Rose"];

    private readonly List<string> _names;
    private readonly Dictionary<string, List<(string Name, string Search)>> _byFirstWord = new(StringComparer.OrdinalIgnoreCase);

    internal FixNamesLogic(IEnumerable<string> names, string extraNames = "")
    {
        _names = names.Concat((extraNames ?? string.Empty).Split(',').Select(s => s.Trim()))
            .Where(n => n.Length > 1).Distinct(StringComparer.Ordinal).ToList();

        // Stable ordering gives the first listed spelling priority for unknown casing.
        foreach (var name in _names.OrderByDescending(n => n.Length))
        {
            Add(name, StrippableText.ToNameSearchName(name));
            if (StrippableText.ToDotlessNameVariant(name) is { } dotless)
            {
                Add(name, dotless);
            }
        }
    }

    private void Add(string name, string search)
    {
        var key = FirstWord(search, 0);
        if (!_byFirstWord.TryGetValue(key, out var candidates))
        {
            candidates = [];
            _byFirstWord.Add(key, candidates);
        }

        candidates.Add((name, search));
    }

    private static string FirstWord(string text, int start)
    {
        var end = start + 1;
        while (end < text.Length && !SuffixChars.Contains(text[end]))
        {
            end++;
        }

        return text[start..end];
    }

    // A name can span formatting and line breaks. Match visible text, but
    // write casing changes back only to the corresponding original letters.
    private static string VisibleText(string text, out int[]? positions)
    {
        positions = null;
        if (!text.AsSpan().ContainsAny("<{\r\n"))
        {
            return text;
        }

        positions = new int[text.Length];
        var visible = new char[text.Length];
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '{' || text[i] == '<' && i + 1 < text.Length &&
                (char.IsAsciiLetter(text[i + 1]) || text[i + 1] == '/'))
            {
                var close = text.IndexOf(text[i] == '<' ? '>' : '}', i + 1);
                if (close >= 0)
                {
                    i = close;
                    continue;
                }
            }

            positions[count] = i;
            visible[count++] = text[i] is '\r' or '\n' ? ' ' : text[i];
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }
        }

        return new string(visible, 0, count);
    }

    private IEnumerable<(int Start, string Name)> Corrections(string text)
    {
        var search = StrippableText.ToNameSearchForm(text);
        for (var start = 0; start < text.Length; start++)
        {
            if (start > 0 && !PrefixChars.Contains(text[start - 1]) ||
                !_byFirstWord.TryGetValue(FirstWord(search, start), out var candidates))
            {
                continue;
            }

            string? best = null;
            foreach (var (name, key) in candidates)
            {
                if (best != null && name.Length < best.Length)
                {
                    break;
                }

                var end = start + name.Length;
                if (end > text.Length || end < text.Length && !SuffixChars.Contains(text[end]) ||
                    !search.AsSpan(start).StartsWith(key, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Preserve listed variants rather than alternating between them on each run.
                if (text.AsSpan(start, name.Length).SequenceEqual(name))
                {
                    best = name;
                    break;
                }

                if (name != name.ToLowerInvariant() &&
                    !(name == "Don" && search.AsSpan(start).StartsWith("don't", StringComparison.Ordinal)))
                {
                    best ??= name;
                }
            }

            if (best != null)
            {
                if (!text.AsSpan(start, best.Length).SequenceEqual(best))
                {
                    yield return (start, best);
                }

                start += best.Length - 1;
            }
        }
    }

    internal List<(string Name, bool IsChecked)> FindNames(Subtitle subtitle, string language)
    {
        var english = language.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        var hits = new HashSet<string>();
        foreach (var p in subtitle.Paragraphs)
        {
            foreach (var match in Corrections(VisibleText(p.Text, out _)))
            {
                hits.Add(match.Name);
            }
        }

        return _names.Where(hits.Contains).Select(n => (n, !english || !CommonWords.Contains(n))).ToList();
    }

    internal string Apply(string text, ISet<string> activeNames)
    {
        var plain = VisibleText(text, out var positions);
        if (plain == plain.ToUpperInvariant())
        {
            return text;
        }

        char[]? result = null;
        foreach (var (start, name) in Corrections(plain))
        {
            if (activeNames.Contains(name))
            {
                result ??= text.ToCharArray();
                for (var i = 0; i < name.Length; i++)
                {
                    if (name[i] != plain[start + i])
                    {
                        result[positions == null ? start + i : positions[start + i]] = name[i];
                    }
                }
            }
        }

        return result == null ? text : new string(result);
    }

    internal static List<(string Name, bool IsChecked)> FindNames(Subtitle subtitle, IEnumerable<string> names, string extraNames, string language) =>
        new FixNamesLogic(names, extraNames).FindNames(subtitle, language);

    internal static string ApplyNames(string text, IReadOnlyList<string> activeNames) =>
        new FixNamesLogic(activeNames).Apply(text, activeNames.ToHashSet());
}
