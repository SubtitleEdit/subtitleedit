using System.Globalization;
using System.Text;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Dictionaries;

namespace Nikse.SubtitleEdit.UiLogic.Ocr;

public class ItalicTextMerger
{
    public static string MergeWithItalicTags(List<BinaryOcrMatcher.CompareMatch> chars, IReadOnlySet<string>? abbreviations = null)
    {
        if (chars == null || chars.Count == 0)
        {
            return string.Empty;
        }

        return MergeWithItalicTags(chars.ConvertAll(ch => new NOcrChar { Text = ch.Text ?? string.Empty, Italic = ch.Italic }), abbreviations);
    }

    public static string MergeWithItalicTags(List<NOcrChar> chars, IReadOnlySet<string>? abbreviations = null)
    {
        if (chars == null || chars.Count == 0)
        {
            return string.Empty;
        }

        var segments = BuildSegments(GroupIntoWords(chars, abbreviations ?? DefaultAbbreviations.Value));
        var result = new StringBuilder();
        bool currentlyInItalic = false;

        foreach (var segment in segments)
        {
            if (segment.ShouldBeItalic && !currentlyInItalic)
            {
                result.Append("<i>");
                currentlyInItalic = true;
            }
            else if (!segment.ShouldBeItalic && currentlyInItalic)
            {
                result.Append("</i>");
                currentlyInItalic = false;
            }

            result.Append(segment.Text);
        }

        // Close italic tag if still open
        if (currentlyInItalic)
        {
            result.Append("</i>");
        }

        return OcrDigitLetterFixer.Fix(result.ToString());
    }

    private enum WordSlant
    {
        Whitespace,

        /// <summary>No letter or digit (e.g. "-", ". . .", "*"): the glyphs say nothing about slant.</summary>
        Neutral,

        /// <summary>As many italic as upright letters.</summary>
        Tie,
        Italic,
        Upright,
    }

    /// <summary>
    /// Decides italic per word. Only letters and digits vote: punctuation is shaped the same
    /// upright and slanted (a hyphen trained from italic text matches an upright hyphen with no
    /// wrong pixels), so letting it vote wrapped dialog dashes and ". . ." in italic tags, and an
    /// unknown "*" (never italic) outvoted the italic letters around it (#14886). A word without
    /// letters follows the nearest word on its line, and a tied word follows the words around
    /// it instead of defaulting to italic.
    /// </summary>
    private static List<TextSegment> BuildSegments(List<WordGroup> words)
    {
        var slants = new WordSlant[words.Count];
        var italic = new bool[words.Count];
        for (var i = 0; i < words.Count; i++)
        {
            slants[i] = GetSlant(words[i]);
            italic[i] = slants[i] == WordSlant.Italic;
        }

        for (var i = 0; i < words.Count; i++)
        {
            if (slants[i] == WordSlant.Tie)
            {
                italic[i] = FindItalic(words, slants, italic, i, -1, includeTies: false, stopAtLineBreak: false) ??
                            FindItalic(words, slants, italic, i, 1, includeTies: false, stopAtLineBreak: false) ??
                            false;
            }
        }

        for (var i = 0; i < words.Count; i++)
        {
            if (slants[i] == WordSlant.Neutral)
            {
                // A word made entirely of explicitly italic letters has no
                // votes. Its punctuation can still belong to an italic sentence.
                if (ContainsItalicTag(words[i].Chars))
                {
                    italic[i] = true;
                    continue;
                }

                // Leading punctuation ("- Hello") belongs to the word after it, trailing
                // punctuation ("Hello . . .") to the word before it. Closing punctuation always
                // looks back first: a spaced colon after an upright speaker name ("MAN 1 : Hey")
                // otherwise joined the italic speech after it as "MAN 1 <i>: Hey</i>".
                var direction = IsClosingPunctuation(words[i].Chars) ? -1 : 1;
                italic[i] = FindItalic(words, slants, italic, i, direction, includeTies: true, stopAtLineBreak: true) ??
                            FindItalic(words, slants, italic, i, -direction, includeTies: true, stopAtLineBreak: true) ??
                            false;
            }
        }

        var segments = new List<TextSegment>(words.Count);
        var sentenceStart = 0;
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            if (word.IsWhitespace)
            {
                segments.Add(new TextSegment { Text = ConcatCharTexts(word.Chars), IsWhitespace = true });
            }
            else
            {
                AddWordSegments(segments, word.Chars, italic[i]);
            }

            // An upright cue such as "[on radio]" precedes the dialogue.
            // Judge punctuation in the following speech independently.
            if (i == words.Count - 1 || word.EndsSentence || word.Chars[^1].Text == "]")
            {
                ResolveSentenceEdges(segments, sentenceStart);
                sentenceStart = segments.Count;
            }
        }

        // Keep whitespace inside the tag only when both adjacent runs are italic.
        for (var i = 0; i < segments.Count; i++)
        {
            if (segments[i].IsWhitespace)
            {
                segments[i].ShouldBeItalic = i > 0 && i < segments.Count - 1 &&
                                             segments[i - 1].ShouldBeItalic && segments[i + 1].ShouldBeItalic;
            }
        }

        return segments;
    }

    /// <summary>
    /// A glyph trained with italic tags in its text (e.g. "&lt;i&gt;i&lt;/i&gt;t" for an italic i
    /// joined to an upright t) sets its own formatting: tagged parts are italic, the rest upright,
    /// whatever the word around it is. Appending the text as-is nested the tags inside the word's
    /// italic tag ("&lt;i&gt;yada&lt;i&gt;i&lt;/i&gt;t?&lt;/i&gt;").
    /// </summary>
    private static void AddTaggedRuns(List<TextSegment> segments, string text)
    {
        var inItalic = false;
        var start = 0;
        var i = 0;
        while (i < text.Length)
        {
            var tagLength = text.Length - i >= 3 && string.Compare(text, i, "<i>", 0, 3, StringComparison.OrdinalIgnoreCase) == 0 ? 3
                : text.Length - i >= 4 && string.Compare(text, i, "</i>", 0, 4, StringComparison.OrdinalIgnoreCase) == 0 ? 4
                : 0;
            if (tagLength == 0)
            {
                i++;
                continue;
            }

            if (i > start)
            {
                segments.Add(new TextSegment { Text = text.Substring(start, i - start), ShouldBeItalic = inItalic });
            }

            inItalic = tagLength == 3;
            i += tagLength;
            start = i;
        }

        if (start < text.Length)
        {
            segments.Add(new TextSegment { Text = text.Substring(start), ShouldBeItalic = inItalic });
        }
    }

    // Defer upright edge punctuation until we know the actual formatting of the
    // sentence, including explicit tagged runs and elisions (#16367).
    private static void ResolveSentenceEdges(List<TextSegment> segments, int start)
    {
        for (var i = start; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (!segment.IsWhitespace && !segment.ShouldBeItalic && !segment.IsUprightEdge)
            {
                return;
            }
        }

        for (var i = start; i < segments.Count; i++)
        {
            if (segments[i].IsUprightEdge)
            {
                segments[i].ShouldBeItalic = true;
            }
        }
    }

    private static void AddWordSegments(List<TextSegment> segments, List<NOcrChar> chars, bool italic)
    {
        var first = chars.FindIndex(ch => HasLetterOrDigit(ch.Text));
        var last = chars.FindLastIndex(ch => HasLetterOrDigit(ch.Text));
        var elisionEnd = italic ? GetElisionPrefixEnd(chars) : 0;
        if (!ContainsItalicTag(chars) && (!italic || first < 0 ||
            (first == 0 && last == chars.Count - 1 && elisionEnd == 0)))
        {
            segments.Add(new TextSegment { Text = ConcatCharTexts(chars), ShouldBeItalic = italic });
            return;
        }

        for (var i = 0; i < chars.Count; i++)
        {
            var ch = chars[i];
            if (HasItalicTag(ch.Text))
            {
                AddTaggedRuns(segments, ch.Text);
                continue;
            }

            var edge = italic && !ch.Italic && (i < first || i > last) && IsAttachedPunctuation(ch.Text);
            segments.Add(new TextSegment
            {
                Text = ch.Text,
                ShouldBeItalic = italic && i >= elisionEnd && !edge,
                IsUprightEdge = edge,
            });
        }
    }

    // Only a uniformly upright prefix ending in an apostrophe can override
    // the word vote. An isolated misclassified initial stays italic.
    private static int GetElisionPrefixEnd(List<NOcrChar> chars)
    {
        var hasLetter = false;
        var end = 0;
        for (var i = 0; i < chars.Count; i++)
        {
            var ch = chars[i];
            if (ch.Italic || HasItalicTag(ch.Text))
            {
                return HasLetterOrDigit(ch.Text) ? end : 0;
            }

            if ((hasLetter && IsApostrophe(ch.Text)) || IsCombinedElisionGlyph(ch.Text))
            {
                end = i + 1;
            }

            hasLetter |= HasLetterOrDigit(ch.Text);
        }

        return 0;
    }

    private static bool IsCombinedElisionGlyph(string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length < 2 || !IsApostropheChar(text[text.Length - 1]))
        {
            return false;
        }

        for (var i = 0; i < text.Length - 1; i++)
        {
            if (!char.IsLetterOrDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsApostrophe(string text)
    {
        return !string.IsNullOrEmpty(text) && text.Length == 1 && IsApostropheChar(text[0]);
    }

    private static bool IsApostropheChar(char c)
    {
        return c == '\'' || c == '’' || c == '‘' || c == 'ʼ';
    }

    /// <summary>
    /// Recognised sentence punctuation/quotes/brackets/dash - not arbitrary symbols: an
    /// unknown glyph is written "*" and never italic, so its flag must not opt it out.
    /// Unicode punctuation counts too (e.g. "。" and "؟"), with "*" still excluded.
    /// </summary>
    private static bool IsAttachedPunctuation(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '*' || (c != '`' && !char.IsPunctuation(c)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasItalicTag(string text)
    {
        return text.Contains("<i>", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("</i>", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContainsItalicTag(List<NOcrChar> chars) =>
        chars.Exists(ch => HasItalicTag(ch.Text));

    /// <summary>
    /// Italic state of the nearest word with letters in <paramref name="direction"/> (ties only
    /// when <paramref name="includeTies"/>), or null when there is none.
    /// </summary>
    private static bool? FindItalic(List<WordGroup> words, WordSlant[] slants, bool[] italic, int index, int direction, bool includeTies, bool stopAtLineBreak)
    {
        for (var i = index + direction; i >= 0 && i < words.Count; i += direction)
        {
            var slant = slants[i];
            if (slant == WordSlant.Whitespace)
            {
                if (stopAtLineBreak && ContainsLineBreak(words[i].Chars))
                {
                    return null;
                }

                continue;
            }

            if (slant is WordSlant.Italic or WordSlant.Upright || includeTies && slant == WordSlant.Tie)
            {
                return italic[i];
            }
        }

        return null;
    }

    private static WordSlant GetSlant(WordGroup word)
    {
        if (word.IsWhitespace)
        {
            return WordSlant.Whitespace;
        }

        var italicCount = 0;
        var uprightCount = 0;
        for (var i = 0; i < word.Chars.Count; i++)
        {
            var ch = word.Chars[i];
            if (!HasLetterOrDigit(ch.Text) || HasItalicTag(ch.Text))
            {
                continue;
            }

            if (ch.Italic)
            {
                italicCount++;
            }
            else
            {
                uprightCount++;
            }
        }

        if (italicCount == 0 && uprightCount == 0)
        {
            return WordSlant.Neutral;
        }

        if (italicCount == uprightCount)
        {
            return WordSlant.Tie;
        }

        return italicCount > uprightCount ? WordSlant.Italic : WordSlant.Upright;
    }

    private static bool HasLetterOrDigit(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsLetterOrDigit(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsClosingPunctuation(List<NOcrChar> chars)
    {
        var any = false;
        for (var i = 0; i < chars.Count; i++)
        {
            foreach (var c in chars[i].Text)
            {
                if (!IsTerminal(c) && !IsCloser(c) && c is not (',' or ':' or ';'))
                {
                    return false;
                }

                any = true;
            }
        }

        return any;
    }

    private static readonly Lazy<IReadOnlySet<string>> DefaultAbbreviations =
        new(() => LoadAbbreviations(Configuration.DictionariesDirectory, null));

    // Load once per OCR run, before processing images in parallel.
    public static IReadOnlySet<string> LoadAbbreviations(string folder, string? language)
    {
        // CLI callers can supply ISO 639-2 codes or script subtags such as srp_latn.
        var parts = (language ?? string.Empty).Trim().Split('-', '_');
        var code = parts[0].Length == 3
            ? Iso639Dash2LanguageCode.GetTwoLetterCodeFromThreeLetterCode(parts[0])
            : parts[0].ToLowerInvariant();
        if (code.Length != 2 || !code.All(char.IsAsciiLetter))
        {
            code = "en";
        }
        else if (parts.Length > 1 && parts[^1].Length == 2 && parts[^1].All(char.IsAsciiLetter))
        {
            code += "_" + parts[^1].ToUpperInvariant();
        }

        var list = AbbreviationList.Load(folder, code);
        if (list.Count == 0 && code != "en")
        {
            list = AbbreviationList.Load(folder, "en");
        }

        // Match SeNamesList: single-word names ending in a period also count.
        if (!string.IsNullOrEmpty(folder))
        {
            var names = new NameList(folder, code, false, string.Empty);
            list.UnionWith(names.GetNames().Where(name => name.EndsWith('.')));
        }

        return list;
    }

    private static string VisibleText(string text) =>
        text.Contains('<')
            ? text.Replace("<i>", "", StringComparison.OrdinalIgnoreCase)
                  .Replace("</i>", "", StringComparison.OrdinalIgnoreCase)
            : text;

    private static bool IsAbbreviation(List<NOcrChar> chars, IReadOnlySet<string> abbreviations)
    {
        var text = VisibleText(ConcatCharTexts(chars));
        var start = 0;
        while (start < text.Length && char.IsPunctuation(text[start]))
        {
            start++;
        }

        return abbreviations.Contains(text[start..]);
    }

    private static bool IsCloser(char c) =>
        c is '"' or '\'' || char.GetUnicodeCategory(c) is UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation;

    private static bool IsTerminal(char c) => c is '.' or '!' or '?' or '…' or '。' or '؟' or '！' or '？';

    private static bool ContainsLineBreak(List<NOcrChar> chars) =>
        chars.Exists(ch => ch.Text.Contains('\n') || ch.Text.Contains('\r'));

    private static List<WordGroup> GroupIntoWords(List<NOcrChar> chars, IReadOnlySet<string> abbreviations)
    {
        var words = new List<WordGroup>();
        WordGroup? word = null;
        var terminal = '\0';
        foreach (var ch in chars)
        {
            // Inspect visible text for boundaries, but retain the original tagged
            // glyph for AddTaggedRuns and exclude it from the word vote.
            var text = VisibleText(ch.Text ?? string.Empty);
            var whitespace = IsWhitespace(ch.Text ?? string.Empty);
            // CJK sentences often have no space between them. Keep repeated
            // punctuation and closing quotes with the preceding sentence.
            var split = terminal != '\0' && terminal != '.' && !whitespace && text.Length > 0 &&
                        !IsCloser(text[0]) && !IsTerminal(text[0]);
            if (word == null || whitespace != word.IsWhitespace || split)
            {
                if (word != null)
                {
                    word.EndsSentence = word.IsWhitespace ? ContainsLineBreak(word.Chars) :
                        terminal != '\0' && (terminal != '.' || !IsAbbreviation(word.Chars, abbreviations));
                }

                word = new WordGroup { IsWhitespace = whitespace };
                words.Add(word);
                terminal = '\0';
            }

            word.Chars.Add(ch);
            if (!whitespace)
            {
                foreach (var c in text)
                {
                    if (!IsCloser(c))
                    {
                        terminal = IsTerminal(c) ? c : '\0';
                    }
                }
            }
        }

        return words;
    }

    private static bool IsWhitespace(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static string ConcatCharTexts(List<NOcrChar> chars)
    {
        if (chars.Count == 1)
        {
            return chars[0].Text;
        }

        var sb = new StringBuilder(chars.Count);
        for (var i = 0; i < chars.Count; i++)
        {
            sb.Append(chars[i].Text);
        }

        return sb.ToString();
    }

    private class WordGroup
    {
        public List<NOcrChar> Chars { get; } = new();
        public bool EndsSentence { get; set; }
        public bool IsWhitespace { get; set; }
    }

    private class TextSegment
    {
        public string Text { get; set; } = string.Empty;
        public bool IsUprightEdge { get; set; }
        public bool ShouldBeItalic { get; set; }
        public bool IsWhitespace { get; set; }
    }
}
