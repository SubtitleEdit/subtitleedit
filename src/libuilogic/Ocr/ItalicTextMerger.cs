using System.Text;

namespace Nikse.SubtitleEdit.UiLogic.Ocr;

public class ItalicTextMerger
{
    public static string MergeWithItalicTags(List<BinaryOcrMatcher.CompareMatch> chars)
    {
        if (chars == null || chars.Count == 0)
        {
            return string.Empty;
        }

        var segments = GroupIntoSegments(chars);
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

    private static List<TextSegment> GroupIntoSegments(List<BinaryOcrMatcher.CompareMatch> chars)
    {
        return BuildSegments(GroupIntoWords(chars));
    }

    private static List<WordGroup> GroupIntoWords(List<BinaryOcrMatcher.CompareMatch> chars)
    {
        var words = new List<WordGroup>();
        var currentWord = new List<NOcrChar>();
        bool inWhitespace = false;

        foreach (var ch in chars)
        {
            bool isWhitespace = IsWhitespace(ch.Text ?? string.Empty);

            if (isWhitespace != inWhitespace)
            {
                if (currentWord.Count > 0)
                {
                    words.Add(new WordGroup
                    {
                        Chars = new List<NOcrChar>(currentWord),
                        IsWhitespace = inWhitespace
                    });
                    currentWord.Clear();
                }
                inWhitespace = isWhitespace;
            }

            currentWord.Add(new NOcrChar() { Text = ch.Text ?? string.Empty , Italic = ch.Italic });
        }

        if (currentWord.Count > 0)
        {
            words.Add(new WordGroup
            {
                Chars = currentWord,
                IsWhitespace = inWhitespace
            });
        }

        return words;
    }

    //----------------------------

    public static string MergeWithItalicTags(List<NOcrChar> chars)
    {
        if (chars == null || chars.Count == 0)
        {
            return string.Empty;
        }

        var segments = GroupIntoSegments(chars);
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

    private static List<TextSegment> GroupIntoSegments(List<NOcrChar> chars)
    {
        return BuildSegments(GroupIntoWords(chars));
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

        // Per-sentence rule (#16367 maintainer follow-ups): punctuation stays inside
        // the italic span when the whole sentence - the words since the last line or
        // sentence-terminal boundary (. ! ? 。 ？ ！) - resolves italic
        // ("<i>Hello, world!</i>", standalone "<i>東京。</i>", or an italic sentence
        // midway through an upright line: "Hi Jane. <i>How are you doing?</i>").
        // Decided by the resolved word formatting, not the raw glyph flags, so a
        // single misclassified letter ("Hello" with an upright H) does not fragment
        // the sentence. A genuine upright run - an elision prefix
        // ("l'<i>Artemis</i>") - still makes its sentence mixed, as does any word
        // resolving upright. Edge splitting below only applies on mixed sentences.
        var fullyItalicSentence = new bool[words.Count];
        var segmentBegin = 0;
        for (var i = 0; i <= words.Count; i++)
        {
            var atSegmentEnd = false;
            var segmentEnd = segmentBegin;
            if (i == words.Count)
            {
                atSegmentEnd = true;
                segmentEnd = words.Count;
            }
            else if (slants[i] == WordSlant.Whitespace && ContainsLineBreak(words[i].Chars))
            {
                atSegmentEnd = true;
                segmentEnd = i;
            }
            else if (slants[i] != WordSlant.Whitespace &&
                     EndsWithSentenceTerminalPunctuation(ConcatCharTexts(words[i].Chars)))
            {
                atSegmentEnd = true;
                segmentEnd = i + 1;
            }

            if (!atSegmentEnd)
            {
                continue;
            }

            var allResolvedItalic = true;
            var hasItalicWord = false;
            for (var j = segmentBegin; j < segmentEnd; j++)
            {
                if (slants[j] == WordSlant.Whitespace)
                {
                    continue;
                }

                if (!italic[j])
                {
                    allResolvedItalic = false;
                    continue;
                }

                hasItalicWord = true;
                var firstItalicLetterOrDigit = words[j].Chars.FindIndex(ch => ch.Italic && HasLetterOrDigit(ch.Text));
                if (firstItalicLetterOrDigit > 0 &&
                    GetElisionPrefixEnd(words[j].Chars, firstItalicLetterOrDigit) > 0)
                {
                    // Genuinely upright elision prefix run: the sentence is mixed.
                    allResolvedItalic = false;
                }
            }

            for (var j = segmentBegin; j < segmentEnd; j++)
            {
                fullyItalicSentence[j] = hasItalicWord && allResolvedItalic;
            }

            segmentBegin = segmentEnd;
        }

        var segments = new List<TextSegment>(words.Count);
        for (var i = 0; i < words.Count; i++)
        {
            if (slants[i] == WordSlant.Whitespace)
            {
                segments.Add(new TextSegment { Text = ConcatCharTexts(words[i].Chars), IsWhitespace = true });
                continue;
            }

            if (!ContainsItalicTag(words[i].Chars))
            {
                // A word resolved italic (italic majority, or a tie resolved italic by
                // context) splits upright edge punctuation/elision off (#16367) - but
                // only in mixed-format sentences; fully-italic sentences keep
                // everything in one span. Every word resolved upright keeps the
                // whole word (#14886).
                if (italic[i] && !fullyItalicSentence[i])
                {
                    AddItalicWordSegments(segments, words[i].Chars);
                }
                else
                {
                    segments.Add(new TextSegment { Text = ConcatCharTexts(words[i].Chars), ShouldBeItalic = italic[i] });
                }

                continue;
            }

            foreach (var ch in words[i].Chars)
            {
                if (HasItalicTag(ch.Text))
                {
                    AddTaggedRuns(segments, ch.Text);
                }
                else
                {
                    segments.Add(new TextSegment { Text = ch.Text, ShouldBeItalic = italic[i] });
                }
            }
        }

        // Words and whitespace alternate, so whitespace is inside italic only when the text on
        // both sides of it is italic.
        for (var i = 0; i < segments.Count; i++)
        {
            if (segments[i].IsWhitespace)
            {
                segments[i].ShouldBeItalic = i > 0 && i < segments.Count - 1 &&
                                             segments[i - 1].ShouldBeItalic && segments[i + 1].ShouldBeItalic;
            }
        }

        // Post-process to merge consecutive segments with same formatting
        return MergeConsecutiveSegments(segments);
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

    /// <summary>
    /// Segments for a word resolved italic. The word stays italic except for
    /// upright-flagged edge characters: punctuation before the first or after the last
    /// letter/digit, and a uniformly upright elision prefix up to its apostrophe,
    /// whether the elision is separate glyphs or one combined glyph ("l'")
    /// ("l'&lt;i&gt;Artemis&lt;/i&gt;.", #16367). Only an opt-out - punctuation on an upright word
    /// never starts a tag (#14886) - and only recognised punctuation opts out, so letters
    /// (a misflagged edge letter is smoothed by the vote) and unknown "*" glyphs (never
    /// italic, so their flag says nothing) keep the word's verdict.
    /// </summary>
    private static void AddItalicWordSegments(List<TextSegment> segments, List<NOcrChar> chars)
    {
        var firstLetterOrDigit = -1;
        var lastLetterOrDigit = -1;
        var firstItalicLetterOrDigit = -1;
        for (var i = 0; i < chars.Count; i++)
        {
            if (!HasLetterOrDigit(chars[i].Text))
            {
                continue;
            }

            if (firstLetterOrDigit < 0)
            {
                firstLetterOrDigit = i;
            }

            lastLetterOrDigit = i;
            if (firstItalicLetterOrDigit < 0 && chars[i].Italic)
            {
                firstItalicLetterOrDigit = i;
            }
        }

        if (firstLetterOrDigit < 0)
        {
            segments.Add(new TextSegment { Text = ConcatCharTexts(chars), ShouldBeItalic = true });
            return;
        }

        var elisionEnd = GetElisionPrefixEnd(chars, firstItalicLetterOrDigit);
        var splitsOffEdge = false;
        for (var i = 0; i < chars.Count; i++)
        {
            if (!chars[i].Italic && IsEdgeChar(chars, i, firstLetterOrDigit, lastLetterOrDigit, elisionEnd))
            {
                splitsOffEdge = true;
                break;
            }
        }

        if (!splitsOffEdge)
        {
            segments.Add(new TextSegment { Text = ConcatCharTexts(chars), ShouldBeItalic = true });
            return;
        }

        for (var i = 0; i < chars.Count; i++)
        {
            var shouldBeItalic = chars[i].Italic || !IsEdgeChar(chars, i, firstLetterOrDigit, lastLetterOrDigit, elisionEnd);
            segments.Add(new TextSegment { Text = chars[i].Text, ShouldBeItalic = shouldBeItalic });
        }
    }

    private static bool IsEdgeChar(List<NOcrChar> chars, int index, int firstLetterOrDigit, int lastLetterOrDigit, int elisionEnd)
    {
        if (index < elisionEnd)
        {
            return true;
        }

        return IsAttachedPunctuation(chars[index].Text) &&
               (index < firstLetterOrDigit || index > lastLetterOrDigit);
    }

    /// <summary>
    /// Exclusive end of a uniformly upright elision prefix ("l'", "qu'") before the first
    /// italic letter/digit, or 0 when there is none. The apostrophe is the boundary: without
    /// one, upright letters before the first italic letter are smoothed by the vote.
    /// A single combined glyph holding the whole elision ("l'") qualifies as a unit when
    /// upright and entirely before the first italic letter/digit; trailing multi-char
    /// glyphs are never split here.
    /// </summary>
    private static int GetElisionPrefixEnd(List<NOcrChar> chars, int firstItalicLetterOrDigit)
    {
        if (firstItalicLetterOrDigit <= 0)
        {
            return 0;
        }

        var elisionEnd = 0;
        for (var i = 0; i < firstItalicLetterOrDigit; i++)
        {
            if (chars[i].Italic)
            {
                return 0;
            }

            if (IsApostrophe(chars[i].Text))
            {
                for (var j = 0; j < i; j++)
                {
                    if (HasLetterOrDigit(chars[j].Text))
                    {
                        elisionEnd = i + 1;
                        break;
                    }
                }
            }
            else if (!chars[i].Italic && IsCombinedElisionGlyph(chars[i].Text))
            {
                elisionEnd = i + 1;
            }
        }

        return elisionEnd;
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
        if (string.IsNullOrEmpty(text) || HasLetterOrDigit(text))
        {
            return false;
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (".,!?;:…'‘’`\"“”«»()[]{}-–—/".IndexOf(c) >= 0)
            {
                continue;
            }

            if (c == '*' || !char.IsPunctuation(c))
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

    private static bool ContainsItalicTag(List<NOcrChar> chars)
    {
        for (var i = 0; i < chars.Count; i++)
        {
            if (HasItalicTag(chars[i].Text))
            {
                return true;
            }
        }

        return false;
    }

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
                if (".,:;!?…)]}".IndexOf(c) < 0)
                {
                    return false;
                }

                any = true;
            }
        }

        return any;
    }

    /// <summary>
    /// The word's last meaningful character (skipping closing quotes/brackets) is a
    /// sentence-terminal punctuation mark: . ! ? or the Unicode equivalents
    /// 。 ？ ！. Marks a sentence boundary for the per-sentence italic rule.
    /// </summary>
    private static bool EndsWithSentenceTerminalPunctuation(string text)
    {
        for (var i = text.Length - 1; i >= 0; i--)
        {
            var c = text[i];
            if (c is '"' or '\'' or '’' or '”' or '»' or ')' or ']' or '}')
            {
                continue;
            }

            return c is '.' or '!' or '?' or '。' or '؟' or '！' or '？';
        }

        return false;
    }

    private static bool ContainsLineBreak(List<NOcrChar> chars)
    {
        for (var i = 0; i < chars.Count; i++)
        {
            if (chars[i].Text.Contains('\n'))
            {
                return true;
            }
        }

        return false;
    }

    private static List<WordGroup> GroupIntoWords(List<NOcrChar> chars)
    {
        var words = new List<WordGroup>();
        var currentWord = new List<NOcrChar>();
        bool inWhitespace = false;

        foreach (var ch in chars)
        {
            bool isWhitespace = IsWhitespace(ch.Text);

            if (isWhitespace != inWhitespace)
            {
                if (currentWord.Count > 0)
                {
                    words.Add(new WordGroup
                    {
                        Chars = new List<NOcrChar>(currentWord),
                        IsWhitespace = inWhitespace
                    });
                    currentWord.Clear();
                }
                inWhitespace = isWhitespace;
            }

            currentWord.Add(ch);
        }

        if (currentWord.Count > 0)
        {
            words.Add(new WordGroup
            {
                Chars = currentWord,
                IsWhitespace = inWhitespace
            });
        }

        return words;
    }

    private static List<TextSegment> MergeConsecutiveSegments(List<TextSegment> segments)
    {
        if (segments.Count <= 1) return segments;

        var merged = new List<TextSegment>();
        var currentSegment = segments[0];
        StringBuilder? mergedText = null; // string concat per merged segment was quadratic

        for (int i = 1; i < segments.Count; i++)
        {
            var nextSegment = segments[i];

            // Merge if both have same italic formatting
            if (currentSegment.ShouldBeItalic == nextSegment.ShouldBeItalic)
            {
                mergedText ??= new StringBuilder(currentSegment.Text);
                mergedText.Append(nextSegment.Text);
                currentSegment.IsWhitespace = currentSegment.IsWhitespace && nextSegment.IsWhitespace;
            }
            else
            {
                if (mergedText != null)
                {
                    currentSegment.Text = mergedText.ToString();
                    mergedText = null;
                }

                merged.Add(currentSegment);
                currentSegment = nextSegment;
            }
        }

        if (mergedText != null)
        {
            currentSegment.Text = mergedText.ToString();
        }

        merged.Add(currentSegment);
        return merged;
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
        public List<NOcrChar> Chars { get; set; } = new List<NOcrChar>();
        public bool IsWhitespace { get; set; }
    }

    private class TextSegment
    {
        public string Text { get; set; } = string.Empty;
        public bool ShouldBeItalic { get; set; }
        public bool IsWhitespace { get; set; }
    }
}
