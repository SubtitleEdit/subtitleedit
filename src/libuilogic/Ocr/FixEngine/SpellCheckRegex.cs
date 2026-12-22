using System.Text.RegularExpressions;
using System.Xml;

namespace Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
// XML:
//    <RegularExpressionsIfSpelledCorrectly>
//        <RegEx find = "\b([A-Z][a-z]+)'s\b" spellCheck="$1" replaceWith="$1's" /> <!-- David's -->
//        <RegEx find = "\b(a-z]+)'s\b" spellCheck="$1" replaceWith="$1's" /> <!-- there's -->
//        <RegEx find = "\bl([A-Z]+)\b" spellCheck="I$1" replaceWith="I$1" />
//        <RegEx find = "\b([A-Z]+)l\b" spellCheck="$1I" replaceWith="$1I" />
//        <RegEx find = "\b([A-Z]+)l([A-Z]+)\b" spellCheck="$1I$2" replaceWith="$1I$2" />
//        <RegEx find = "\[([A-Zl]+)\]" replaceAllFrom="l" replaceAllTo="I" spellCheck="$1" replaceWith="[$1]" />		
//    </RegularExpressionsIfSpelledCorrectly>

public class SpellCheckRegex
{
    public string Find { get; set; } = string.Empty;
    public required Regex FindRegEx { get; set; }
    public string SpellCheckWord { get; set; } = string.Empty;
    public string ReplaceAllFrom { get; set; } = string.Empty;
    public string ReplaceAllTo { get; set; } = string.Empty;
    public bool ImageMatcher { get; set; }
    public bool CapitalizeAfterPeriod { get; set; }
    public string ReplaceWith { get; set; } = string.Empty;

    // Shared by the OCR engine and the regex editor's replacement preview.
    public static string FormatSentenceBreak(string replacement)
    {
        var separator = replacement.IndexOf(". ", StringComparison.Ordinal);
        var start = separator + 2;
        return separator < 0 || start >= replacement.Length
            ? replacement
            : replacement[..start] + char.ToUpperInvariant(replacement[start]) + replacement[(start + 1)..];
    }

    /// <summary>
    /// Applies the regex rule to the input text.
    /// </summary>
    /// <param name="input">The line of text to fix.</param>
    /// <param name="isWordSpelledCorrectly">
    /// A function that returns true if the word is known. The engine widens this beyond the
    /// dictionary - to the names list and the user dictionary - so a word the user declared is not
    /// "corrected" (#16378).
    /// </param>
    /// <param name="isReplacementWordCorrectly">
    /// The narrower test for the text the rule wants to write: a replacement is only applied when
    /// the dictionary itself knows the result. Defaults to <paramref name="isWordSpelledCorrectly"/>,
    /// so the two stay the same unless the caller asks for a difference.
    /// </param>
    public string Apply(string input, List<string> wordsToIgnore, Func<string, bool> isWordSpelledCorrectly, Func<string, bool>? isReplacementWordCorrectly = null)
    {
        var isReplacementWordCorrect = isReplacementWordCorrectly ?? isWordSpelledCorrectly;

        return FindRegEx.Replace(input, match =>
        {
            if (ImageMatcher && match.Length != input.Length)
            {
                return match.Value;
            }

            // A token that is already a correctly spelled word is not an OCR error - leave it
            // alone even when the "fixed" form is also a dictionary word. E.g. Dutch "Al die
            // regels" must not become "AI die regels" just because "AI" is a word too.
            if (isWordSpelledCorrectly(match.Value.TrimStart('[').TrimEnd(']')))
            {
                return match.Value;
            }

            // Convert "$1" or "I$1" into the actual word to check (e.g., "ITEM")
            string wordToCheck = match.Result(SpellCheckWord);

            // For a sentence break, spellCheck supplies the two words separated
            // by a space. Capitalize only the first letter after the inserted ". ".
            if (CapitalizeAfterPeriod)
            {
                var words = wordToCheck.Split(' ');
                var replacement = match.Result(ReplaceWith);
                var separator = replacement.IndexOf(". ", StringComparison.Ordinal);
                if (words.Length != 2 || words[0].Length == 0 || words[1].Length == 0 ||
                    separator < 0 || separator + 2 >= replacement.Length ||
                    !isReplacementWordCorrect(words[0]) || !isReplacementWordCorrect(words[1]))
                {
                    return match.Value;
                }

                wordsToIgnore.Add(match.Value);
                return FormatSentenceBreak(replacement);
            }

            if (!string.IsNullOrEmpty(ReplaceAllFrom))
            {
                wordToCheck = wordToCheck.Replace(ReplaceAllFrom, ReplaceAllTo);
            }

            // If the fixed version is a real word, apply the replacement
            if (isReplacementWordCorrect(wordToCheck.TrimStart('[').TrimEnd(']')))
            {
                wordsToIgnore.Add(match.Value);
                if (!string.IsNullOrEmpty(ReplaceAllFrom))
                {
                    return match.Value.Replace(ReplaceAllFrom, ReplaceAllTo);
                }
                else
                {
                    return match.Result(ReplaceWith);
                }
            }

            // Otherwise, leave the original text alone
            return match.Value;
        });
    }

    public static List<SpellCheckRegex> LoadRegExList(XmlDocument doc, string name)
    {
        var list = new List<SpellCheckRegex>();

        // Several shipped lists (deu/nld/nor) contain more than one section with the same
        // name - read them all, or every section after the first is silently dropped.
        var nodes = doc.DocumentElement?.SelectNodes(name);
        if (nodes == null)
        {
            return list;
        }

        foreach (XmlNode node in nodes)
        {
            LoadRegExNodes(node, list);
        }

        return list;
    }

    private static void LoadRegExNodes(XmlNode node, List<SpellCheckRegex> list)
    {
        foreach (XmlNode item in node.ChildNodes)
        {
            var find = item.Attributes?["find"]?.Value;
            var spellCheck = item.Attributes?["spellCheck"]?.Value;
            var replaceWith = item.Attributes?["replaceWith"]?.Value;
            var replaceAllFrom = item.Attributes?["replaceAllFrom"]?.Value;
            var replaceAllTo = item.Attributes?["replaceAllTo"]?.Value;
            if (string.IsNullOrEmpty(find) || string.IsNullOrEmpty(spellCheck) || string.IsNullOrEmpty(replaceWith))
            {
                continue;
            }

            try
            {
                list.Add(new SpellCheckRegex
                {
                    Find = find,
                    FindRegEx = new Regex(find, RegexOptions.Compiled),
                    SpellCheckWord = spellCheck,
                    ImageMatcher = item.Attributes?["imageMatcher"]?.Value == "true",
                    CapitalizeAfterPeriod = item.Attributes?["capitalizeAfterPeriod"]?.Value == "true",
                    ReplaceWith = replaceWith,
                    ReplaceAllFrom = replaceAllFrom ?? string.Empty,
                    ReplaceAllTo = replaceAllTo ?? string.Empty
                });
            }
            catch
            {
                // ignore
            }
        }
    }
}


