using System;
using System.Collections.Generic;
using System.Linq;
using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.Features.Tools.ChangeCasing;

/// <summary>
/// The name-casing engine behind "Fix names": which names from the dictionary occur in the
/// subtitle with the wrong casing, and what each line looks like once they are fixed.
/// Kept free of UI state so batch convert runs exactly what the dialog previews - batch has
/// no place to show the name list, but it must not silently do nothing either.
/// </summary>
internal static class FixNamesLogic
{
    private const string PrefixChars = "([ --'>\r\n¿¡\"”“„";
    private const string SuffixChars = " ,.!?:;…')]<-\"\r\n";

    /// <summary>
    /// Names the dialog leaves unchecked by default: real words often capitalized mid-sentence,
    /// where "fixing" the casing is usually wrong. Batch skips them for the same reason.
    /// </summary>
    private static readonly string[] CommonWords = ["US", "Lane", "Bill", "Rose"];

    /// <summary>
    /// Finds dictionary names that occur in the subtitle with different casing. IsChecked mirrors
    /// how the dialog pre-selects each hit, so an unattended run applies the same subset.
    /// </summary>
    internal static List<(string Name, bool IsChecked)> FindNames(Subtitle subtitle, IEnumerable<string> names, string extraNames, string language)
    {
        var text = HtmlUtil.RemoveHtmlTags(subtitle.GetAllTexts());

        // Same length as "text", so positions match. Fix casing lowercases Turkish "IRMAK" to
        // "ırmak", so a name's capital 'I' is also searched as dotless 'ı' when the text has one -
        // while 'ı' and 'i' stay different letters ("arı" is not the name "Ari").
        var searchText = StrippableText.ToNameSearchForm(text);
        var hasDotlessI = searchText.Contains('\u0131');

        var allNames = names.ToList();
        foreach (var s in (extraNames ?? string.Empty).Split(','))
        {
            var extra = s.Trim();
            if (extra.Length > 1 && !allNames.Contains(extra))
            {
                allNames.Add(extra);
            }
        }

        const string english = "en";
        const string dont = "don't";

        var usedNames = new HashSet<string>();
        var result = new List<(string Name, bool IsChecked)>();
        var words = GetLetterRuns(searchText);

        foreach (var name in allNames)
        {
            // filter out invalid names
            if (name.Length <= 1 || name == name.ToLowerInvariant())
            {
                continue;
            }

            if (TryAddName(name, StrippableText.ToNameSearchName(name)) ||
                !hasDotlessI ||
                StrippableText.ToDotlessNameVariant(name) is not { } dotless)
            {
                continue;
            }

            TryAddName(name, dotless);
        }

        return result;

        bool TryAddName(string name, string searchName)
        {
            // Every boundary char is a non-letter, so a letters-only name can only match a whole
            // letter run - skip the full-text scan (~8000 names x the whole file) when none is equal.
            if (IsLettersOnly(name) && !words.Contains(searchName))
            {
                return false;
            }

            var startIndex = searchText.IndexOf(searchName, StringComparison.OrdinalIgnoreCase);
            while (startIndex >= 0)
            {
                if (IsWordBoundary(text, startIndex, name) && !text.AsSpan().Slice(startIndex, name.Length).Equals(name, StringComparison.Ordinal)) // do not add names where casing already is correct
                {
                    if (!usedNames.Contains(name))
                    {
                        var skip = false;
                        var isChecked = true;
                        if (language.StartsWith(english, StringComparison.OrdinalIgnoreCase))
                        {
                            skip = text.AsSpan()[startIndex..].StartsWith(dont, StringComparison.OrdinalIgnoreCase);
                            isChecked = !CommonWords.Contains(name);
                        }

                        if (!skip)
                        {
                            usedNames.Add(name);
                            result.Add((name, isChecked));
                            return true;
                        }
                    }
                }

                startIndex = searchText.IndexOf(searchName, startIndex + name.Length, StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }
    }

    /// <summary>
    /// Returns the line with every given name re-cased, or the unchanged line if nothing applies.
    /// </summary>
    internal static string ApplyNames(string paragraphText, IReadOnlyList<string> activeNames)
    {
        var text = paragraphText;
        var searchText = StrippableText.ToNameSearchForm(text);

        // reusable array
        var processingNames = new string[1];

        foreach (var name in activeNames)
        {
            // no extra processing if paragraph doesn't contain name
            if (!searchText.Contains(StrippableText.ToNameSearchName(name), StringComparison.OrdinalIgnoreCase) &&
                !(searchText.Contains('\u0131') && StrippableText.ToDotlessNameVariant(name) is { } dotless &&
                  searchText.Contains(dotless, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var textNoTags = HtmlUtil.RemoveHtmlTags(text, true);

            // has letter and not already uppercase
            if (textNoTags != textNoTags.ToUpperInvariant())
            {
                var st = new StrippableText(text);
                processingNames[0] = name;
                st.FixCasing(processingNames, true, false, false, string.Empty);
                text = st.MergedString;
                searchText = StrippableText.ToNameSearchForm(text);
            }
        }

        return text;
    }

    private static HashSet<string> GetLetterRuns(string text)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && char.IsLetter(text[i]))
            {
                if (start < 0)
                {
                    start = i;
                }
            }
            else if (start >= 0)
            {
                words.Add(text.Substring(start, i - start));
                start = -1;
            }
        }

        return words;
    }

    private static bool IsLettersOnly(string name)
    {
        foreach (var c in name)
        {
            if (!char.IsLetter(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsWordBoundary(string text, int startIndex, string name)
    {
        var afterNameIndex = startIndex + name.Length;
        return (startIndex == 0 || PrefixChars.Contains(text[startIndex - 1]))
               && (afterNameIndex == text.Length || SuffixChars.Contains(text[afterNameIndex]));
    }
}
