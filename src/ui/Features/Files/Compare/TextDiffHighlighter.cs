﻿using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nikse.SubtitleEdit.Features.Files.Compare;

public static class TextDiffHighlighter
{
    private static IBrush GetForegroundDifferenceColor()
    {
        if (UiTheme.IsDarkThemeEnabled())
        {
            // Bright red for dark theme - easier to read
            return new SolidColorBrush(Color.FromRgb(255, 100, 100));
        }
        // Dark red for light theme
        return new SolidColorBrush(Color.FromRgb(183, 28, 28));
    }

    private static IBrush GetBackDifferenceColor()
    {
        if (UiTheme.IsDarkThemeEnabled())
        {
            // Darker red background for dark theme
            return new SolidColorBrush(Color.FromRgb(80, 30, 30));
        }
        // Light pink background for light theme
        return new SolidColorBrush(Color.FromRgb(255, 235, 238));
    }

    private static IBrush GetForegroundAddedColor()
    {
        if (UiTheme.IsDarkThemeEnabled())
        {
            return new SolidColorBrush(Color.FromRgb(100, 255, 100));
        }
        return new SolidColorBrush(Color.FromRgb(27, 94, 32));
    }

    private static IBrush GetBackAddedColor()
    {
        if (UiTheme.IsDarkThemeEnabled())
        {
            return new SolidColorBrush(Color.FromRgb(30, 80, 30));
        }
        return new SolidColorBrush(Color.FromRgb(200, 250, 205));
    }

    private static IBrush GetDiffBackgroundColor()
    {
        if (UiTheme.IsDarkThemeEnabled())
        {
            // Darker green background for dark theme
            return new SolidColorBrush(Color.FromRgb(30, 60, 30));
        }
        // Light green background for light theme
        return new SolidColorBrush(Color.FromRgb(230, 255, 237));
    }

    // Diff and render with line-feed line breaks only. Subtitle text can carry \r\n (libse joins
    // lines with Environment.NewLine, so CRLF on Windows) while regex-replaced text comes back
    // \n-normalized (RegexUtils.ReplaceNewLineSafe). Diffing the raw strings then isolates the \r
    // as a one-character "difference" run - and while \r\n inside a single Run renders as one
    // line break, a \r/\n pair split across two runs renders as two, showing a phantom empty
    // line (plus a red mark for the invisible \r) in the Multiple Replace preview (#12622).
    private static string NormalizeNewLines(string text)
    {
        if (string.IsNullOrEmpty(text) || (text.IndexOf('\r') < 0 && text.IndexOf('\u2028') < 0))
        {
            return text;
        }

        return string.Join("\n", text.SplitToLines());
    }

    // A text block laid out left to right places its runs left to right, so the chunks of a
    // right to left line come out in reverse reading order - the line reads backwards even
    // though each chunk on its own is fine. Each side follows its own content, so an Arabic
    // line still compares against a Latin one (#13435).
    private static TextBlock MakeTextBlock(string text, bool selectable = false)
    {
        var block = selectable ? new SelectableTextBlock() : new TextBlock();
        block.TextWrapping = TextWrapping.Wrap;
        block.VerticalAlignment = VerticalAlignment.Center;
        block.FlowDirection = TextToFlowDirectionConverter.GetFlowDirection(text);
        return block;
    }

    public static (TextBlock left, TextBlock right) Compare(string text1, string text2)
    {
        return Compare(text1, text2, false, false);
    }

    /// <summary>
    /// Renders both texts with no marking at all. Used when the compare options have already
    /// decided the two lines count as equal - the cell must not contradict the row, which is
    /// left uncolored in that case (#14299).
    /// </summary>
    public static (TextBlock left, TextBlock right) MakePlainText(string text1, string text2)
    {
        text1 = NormalizeNewLines(text1);
        text2 = NormalizeNewLines(text2);

        var left = MakeTextBlock(text1);
        var right = MakeTextBlock(text2, selectable: true);

        // Don't set Foreground - a null brush draws nothing, and the theme color is inherited (#13501).
        left.Inlines?.Add(new Run(text1));
        right.Inlines?.Add(new Run(text2));

        return (left, right);
    }

    /// <summary>
    /// Marks up the two texts against each other. A difference the caller asked to ignore is not
    /// marked at all: leaving it red - and leaving the whole line washed in the "this line
    /// differs" background - contradicted the row coloring, which had already dropped the line
    /// (#14299).
    /// </summary>
    public static (TextBlock left, TextBlock right) Compare(string text1, string text2, bool ignoreWhiteSpace, bool ignoreFormatting)
    {
        var (t1, t2, isDiff1, isDiff2) = ComputeDiffMasks(text1, text2, ignoreWhiteSpace, ignoreFormatting);

        var left = MakeTextBlock(t1);
        var right = MakeTextBlock(t2, selectable: true);

        if (left.Inlines == null || right.Inlines == null)
        {
            return (left, right);
        }

        if (isDiff1 == null || isDiff2 == null)
        {
            // Nothing to mark - don't set Foreground to allow theme color inheritance
            if (t1.Length > 0)
            {
                left.Inlines.Add(new Run(t1));
            }

            if (t2.Length > 0)
            {
                right.Inlines.Add(new Run(t2));
            }

            return (left, right);
        }

        // Build the visual representation
        var redFg = GetForegroundDifferenceColor();
        var redBg = GetBackDifferenceColor();
        AddDiffRuns(left, t1, isDiff1, redFg, redBg);
        AddDiffRuns(right, t2, isDiff2, redFg, redBg);

        return (left, right);
    }

    // Light-palette colors of the marked-up text, as CSS: the exported page is white with black
    // text whatever theme the window uses (same reasoning as CompareColors.GetExportColor).
    private const string HtmlDifferenceStyle = "color:#B71C1C;background-color:#FFEBEE";
    private const string HtmlCommonStyle = "background-color:#E6FFED";

    /// <summary>
    /// The same markup as <see cref="Compare(string, string, bool, bool)"/> as HTML for the
    /// compare export: differing runs in red on pink, the rest of a differing line on the pale
    /// green the window uses. Text is HTML-encoded and line breaks become &lt;br /&gt;.
    /// </summary>
    public static (string left, string right) CompareToHtml(string text1, string text2, bool ignoreWhiteSpace, bool ignoreFormatting)
    {
        var (t1, t2, isDiff1, isDiff2) = ComputeDiffMasks(text1, text2, ignoreWhiteSpace, ignoreFormatting);
        if (isDiff1 == null || isDiff2 == null)
        {
            return (ToHtml(t1), ToHtml(t2));
        }

        return (DiffRunsToHtml(t1, isDiff1), DiffRunsToHtml(t2, isDiff2));
    }

    private static string ToHtml(string text)
    {
        return HtmlUtil.EncodeNamed(text).Replace("\n", "<br />");
    }

    private static string DiffRunsToHtml(string text, bool[] isDiff)
    {
        var sb = new System.Text.StringBuilder();
        var pos = 0;
        while (pos < text.Length)
        {
            var diff = isDiff[pos];
            var end = pos + 1;
            while (end < text.Length && isDiff[end] == diff)
            {
                end++;
            }

            sb.Append("<span style=\"").Append(diff ? HtmlDifferenceStyle : HtmlCommonStyle).Append("\">")
              .Append(ToHtml(text.Substring(pos, end - pos)))
              .Append("</span>");
            pos = end;
        }

        return sb.ToString();
    }

    /// <summary>
    /// Newline-normalized texts plus one "this character differs" mask per side, or null masks
    /// when there is nothing to mark - both empty, or every difference falls under an ignore
    /// option. A one-sided text is marked whole.
    /// </summary>
    private static (string text1, string text2, bool[]? isDiff1, bool[]? isDiff2) ComputeDiffMasks(string text1, string text2, bool ignoreWhiteSpace, bool ignoreFormatting)
    {
        text1 = NormalizeNewLines(text1);
        text2 = NormalizeNewLines(text2);

        if (string.IsNullOrEmpty(text1) && string.IsNullOrEmpty(text2))
        {
            return (text1, text2, null, null);
        }

        if (string.IsNullOrEmpty(text1) || string.IsNullOrEmpty(text2))
        {
            var only1 = new bool[text1.Length];
            var only2 = new bool[text2.Length];
            Array.Fill(only1, true);
            Array.Fill(only2, true);
            return (text1, text2, only1, only2);
        }

        // Use longest common substring to find the best match
        var (commonStart, commonEnd, middleCommon1, middleCommon2) = FindCommonParts(text1, text2);

        var isDiff1 = MakeDiffMask(text1, commonStart, commonEnd, middleCommon1);
        var isDiff2 = MakeDiffMask(text2, commonStart, commonEnd, middleCommon2);

        ClearIgnoredDifferences(text1, isDiff1, ignoreWhiteSpace, ignoreFormatting);
        ClearIgnoredDifferences(text2, isDiff2, ignoreWhiteSpace, ignoreFormatting);

        // Read off the marked characters rather than comparing the strings: with an ignore option
        // on, two texts can be unequal and still have nothing left worth marking. It also covers
        // the pure-append case ("Hello" vs "Hello world"), where the whole of text1 is the common
        // prefix - deriving this from commonStart/commonEnd left the appended tail unhighlighted.
        if (!HasAnyDifference(isDiff1) && !HasAnyDifference(isDiff2))
        {
            return (text1, text2, null, null);
        }

        return (text1, text2, isDiff1, isDiff2);
    }

    /// <summary>
    /// Unmarks every character the ignore options say is not a real difference: whitespace, and
    /// the characters making up an HTML or ASSA formatting tag.
    /// </summary>
    private static void ClearIgnoredDifferences(string text, bool[] isDiff, bool ignoreWhiteSpace, bool ignoreFormatting)
    {
        if (ignoreWhiteSpace)
        {
            for (var i = 0; i < text.Length; i++)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    isDiff[i] = false;
                }
            }
        }

        if (ignoreFormatting)
        {
            ClearFormattingTags(text, isDiff);
        }
    }

    /// <summary>
    /// Unmarks the spans held by an HTML tag (&lt;i&gt;, &lt;font ...&gt;) or an ASSA override
    /// block ({\an8}, {Kara Effector...}) - the same two shapes HtmlUtil.RemoveHtmlTags strips
    /// when it is told to take the ASSA tags too.
    /// </summary>
    private static void ClearFormattingTags(string text, bool[] isDiff)
    {
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c != '{' && c != '<')
            {
                i++;
                continue;
            }

            var closing = text.IndexOf(c == '{' ? '}' : '>', i + 1);
            if (closing < 0)
            {
                i++;
                continue;
            }

            // A brace only opens an override block when a tag actually follows - "{ the sign }"
            // is spoken text, and marking it as formatting would hide a real difference.
            if (c == '{' &&
                text[i + 1] != '\\' &&
                !text.AsSpan(i, closing - i + 1).StartsWith("{Kara Effector".AsSpan()))
            {
                i++;
                continue;
            }

            for (var j = i; j <= closing; j++)
            {
                isDiff[j] = false;
            }

            i = closing + 1;
        }
    }

    private static bool HasAnyDifference(bool[] isDiff)
    {
        foreach (var diff in isDiff)
        {
            if (diff)
            {
                return true;
            }
        }

        return false;
    }

    public static (TextBlock before, TextBlock after) CompareReplacement(string text1, string text2)
    {
        text1 = NormalizeNewLines(text1);
        text2 = NormalizeNewLines(text2);

        var before = MakeTextBlock(text1);
        var after = MakeTextBlock(text2);

        if (before.Inlines == null || after.Inlines == null)
        {
            return (before, after);
        }

        if (string.IsNullOrEmpty(text1) && string.IsNullOrEmpty(text2))
        {
            return (before, after);
        }

        if (string.IsNullOrEmpty(text1))
        {
            after.Inlines.Add(new Run(text2) { Foreground = GetForegroundAddedColor(), Background = GetBackAddedColor() });
            return (before, after);
        }

        if (string.IsNullOrEmpty(text2))
        {
            before.Inlines.Add(new Run(text1) { Foreground = GetForegroundDifferenceColor(), Background = GetBackDifferenceColor() });
            return (before, after);
        }

        var (commonStart, commonEnd, middleCommon1, middleCommon2) = FindCommonParts(text1, text2);
        // See Compare: a direct comparison also covers the pure-append case.
        var hasDifferences = text1 != text2;

        if (!hasDifferences)
        {
            before.Inlines.Add(new Run(text1));
            after.Inlines.Add(new Run(text2));
            return (before, after);
        }

        BuildDiffRuns(before, text1, commonStart, commonEnd, middleCommon1, hasDifferences, GetForegroundDifferenceColor(), GetBackDifferenceColor());
        BuildDiffRuns(after, text2, commonStart, commonEnd, middleCommon2, hasDifferences, GetForegroundAddedColor(), GetBackAddedColor());

        return (before, after);
    }

    private static void BuildDiffRuns(TextBlock textBlock, string text, int commonStart, int commonEnd,
        List<(int start, int length)> middleCommon, bool hasDifferences, IBrush diffForeground, IBrush diffBackground)
    {
        var isDiff = MakeDiffMask(text, commonStart, commonEnd, middleCommon);
        AddDiffRuns(textBlock, text, isDiff, diffForeground, diffBackground, hasDifferences);
    }

    // Mark which characters differ first, then emit one run per stretch. Going through a
    // mask instead of straight to runs is what lets the boundaries be moved (see
    // SnapToWordBoundaries, ClearIgnoredDifferences) before anything is rendered.
    private static bool[] MakeDiffMask(string text, int commonStart, int commonEnd, List<(int start, int length)> middleCommon)
    {
        var isDiff = BuildDiffMask(text, commonStart, commonEnd, middleCommon);

        if (LanguageAutoDetect.ContainsRightToLeftLetter(text))
        {
            SnapToWordBoundaries(text, isDiff);
        }

        return isDiff;
    }

    private static void AddDiffRuns(TextBlock textBlock, string text, bool[] isDiff, IBrush diffForeground, IBrush diffBackground, bool hasDifferences = true)
    {
        var commonBackground = hasDifferences ? GetDiffBackgroundColor() : null;

        var pos = 0;
        while (pos < text.Length)
        {
            var diff = isDiff[pos];
            var end = pos + 1;
            while (end < text.Length && isDiff[end] == diff)
            {
                end++;
            }

            // Unchanged runs must leave Foreground alone: assigning null sets a local value
            // that overrides the inherited theme foreground, and a run with a null brush is
            // drawn as nothing - only the highlighted chunks were visible (#13501).
            var run = new Run(text.Substring(pos, end - pos))
            {
                Background = diff ? diffBackground : commonBackground,
            };

            if (diff)
            {
                run.Foreground = diffForeground;
            }

            textBlock.Inlines!.Add(run);

            pos = end;
        }
    }

    private static bool[] BuildDiffMask(string text, int commonStart, int commonEnd, List<(int start, int length)> middleCommon)
    {
        var isDiff = new bool[text.Length];
        var currentPos = Math.Clamp(commonStart, 0, text.Length);
        var middleEnd = Math.Clamp(text.Length - commonEnd, 0, text.Length);

        foreach (var (start, length) in middleCommon)
        {
            var commonPartStart = Math.Clamp(start, 0, text.Length);
            for (var i = currentPos; i < commonPartStart; i++)
            {
                isDiff[i] = true;
            }

            currentPos = Math.Clamp(commonPartStart + length, 0, text.Length);
        }

        for (var i = currentPos; i < middleEnd; i++)
        {
            isDiff[i] = true;
        }

        return isDiff;
    }

    /// <summary>
    /// Grows every difference to cover whole words. Arabic script letters join up and Avalonia
    /// shapes each run on its own, so a boundary inside a word forces the two halves into
    /// isolated letter forms - a Persian word comes out as loose, unconnected letters (#13435).
    /// Only applied to text holding right to left letters, so left to right diffs keep their
    /// finer character level granularity.
    /// </summary>
    private static void SnapToWordBoundaries(string text, bool[] isDiff)
    {
        var i = 0;
        while (i < text.Length)
        {
            if (!IsWordChar(text[i]))
            {
                i++;
                continue;
            }

            var wordStart = i;
            while (i < text.Length && IsWordChar(text[i]))
            {
                i++;
            }

            var wordHasDifference = false;
            for (var j = wordStart; j < i; j++)
            {
                if (isDiff[j])
                {
                    wordHasDifference = true;
                    break;
                }
            }

            if (!wordHasDifference)
            {
                continue;
            }

            for (var j = wordStart; j < i; j++)
            {
                isDiff[j] = true;
            }
        }
    }

    private static bool IsWordChar(char c)
    {
        // Zero width non-joiner and joiner sit inside Persian words (می‌رود), and Arabic
        // diacritics are non spacing marks - both belong to the word they are written in.
        return char.IsLetterOrDigit(c)
               || c == '\u200c'
               || c == '\u200d'
               || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;
    }

    private static (int commonStart, int commonEnd, List<(int start, int length)> middleCommon1, List<(int start, int length)> middleCommon2) FindCommonParts(string text1, string text2)
    {
        int commonStart = 0;
        int minLength = Math.Min(text1.Length, text2.Length);

        // Find common prefix
        while (commonStart < minLength && text1[commonStart] == text2[commonStart])
        {
            commonStart++;
        }

        // If everything matches
        if (commonStart == text1.Length && commonStart == text2.Length)
        {
            return (commonStart, 0, new List<(int, int)>(), new List<(int, int)>());
        }

        // Find common suffix
        int commonEnd = 0;
        while (commonEnd < minLength - commonStart &&
               text1[text1.Length - 1 - commonEnd] == text2[text2.Length - 1 - commonEnd])
        {
            commonEnd++;
        }

        // Find common parts in the middle using longest common substring
        var middleCommon1 = new List<(int start, int length)>();
        var middleCommon2 = new List<(int start, int length)>();

        if (commonStart < text1.Length && commonStart < text2.Length)
        {
            string middle1 = text1.Substring(commonStart, text1.Length - commonStart - commonEnd);
            string middle2 = text2.Substring(commonStart, text2.Length - commonStart - commonEnd);

            if (middle1.Length > 0 && middle2.Length > 0)
            {
                // Find longest common substrings in the middle
                var commonSubstrings = FindLongestCommonSubstrings(middle1, middle2, 3); // Minimum length of 3

                // Convert positions back to original text positions and store both
                foreach (var (pos1, pos2, length) in commonSubstrings)
                {
                    middleCommon1.Add((commonStart + pos1, length));
                    middleCommon2.Add((commonStart + pos2, length));
                }

                // middleCommon1 is sorted by pos1 (text1 positions); sort middleCommon2 by its own positions
                // so BuildDiffRuns can process text2 in forward order
                middleCommon2.Sort((a, b) => a.start.CompareTo(b.start));
            }
        }

        return (commonStart, commonEnd, middleCommon1, middleCommon2);
    }

    private static List<(int pos1, int pos2, int length)> FindLongestCommonSubstrings(string s1, string s2, int minLength)
    {
        // Every round below scans all s1 x s2 cells and there is a round per common run, so a
        // very long line (a pasted transcript, #17333) took over ten seconds per diff - and the
        // Multiple Replace preview diffs each fix twice per render. Subtitle lines are far below
        // this size and keep the exact character diff; longer text is diffed word by word.
        if ((long)s1.Length * s2.Length > MaxCharacterDiffCells)
        {
            return FindCommonRunsByWords(s1, s2, minLength);
        }

        var result = new List<(int pos1, int pos2, int length)>();
        var used1 = new bool[s1.Length];
        var used2 = new bool[s2.Length];

        // Both selection routines pick the exact same cell (longest unused run; ties keep the
        // smallest (i, j) in row-major order, like the original scan did). The per-cell walk
        // has the lower constant on short texts but re-walks whole runs, which goes cubic on
        // long repetitive text (a freeze in the Compare window / Multiple Replace preview);
        // the anti-diagonal scan is O(n*m) per round, so it takes over above the threshold.
        var useDiagonalScan = (long)s1.Length * s2.Length >= 10_000;

        // Find multiple common substrings
        while (true)
        {
            var (maxLen, maxPos1, maxPos2) = useDiagonalScan
                ? FindLongestUnusedRunByDiagonals(s1, s2, used1, used2)
                : FindLongestUnusedRunByWalk(s1, s2, used1, used2);

            // If no common substring found or too short, stop
            if (maxLen < minLength)
            {
                break;
            }

            // Mark as used
            for (int k = 0; k < maxLen; k++)
            {
                used1[maxPos1 + k] = true;
                used2[maxPos2 + k] = true;
            }

            result.Add((maxPos1, maxPos2, maxLen));
        }

        // Sort by position in first string
        result.Sort((a, b) => a.pos1.CompareTo(b.pos1));

        return result;
    }

    private const long MaxCharacterDiffCells = 250_000;
    private const long MaxWordDiffCells = 16_000_000;

    /// <summary>
    /// Common runs of two long texts from a longest-common-subsequence over word tokens (a run of
    /// word characters, or a single other character) - one O(words1 x words2) pass. Consecutive
    /// matched tokens merge into one run; runs shorter than <paramref name="minLength"/> are
    /// dropped like in the character diff. Beyond <see cref="MaxWordDiffCells"/> nothing is
    /// matched, so the middle is simply marked as changed.
    /// </summary>
    private static List<(int pos1, int pos2, int length)> FindCommonRunsByWords(string s1, string s2, int minLength)
    {
        var result = new List<(int pos1, int pos2, int length)>();
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var (tokens1, starts1) = Tokenize(s1, ids);
        var (tokens2, starts2) = Tokenize(s2, ids);
        var n = tokens1.Count;
        var m = tokens2.Count;
        if (n == 0 || m == 0 || (long)n * m > MaxWordDiffCells)
        {
            return result;
        }

        // lcs[i, j] = LCS length of tokens1[i..] and tokens2[j..]; the cap keeps it below 2^16.
        var width = m + 1;
        var lcs = new ushort[(n + 1) * width];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lcs[i * width + j] = tokens1[i] == tokens2[j]
                    ? (ushort)(lcs[(i + 1) * width + j + 1] + 1)
                    : Math.Max(lcs[(i + 1) * width + j], lcs[i * width + j + 1]);
            }
        }

        var runStart1 = -1;
        var runStart2 = -1;
        var runLength = 0;

        void FlushRun()
        {
            if (runLength >= minLength)
            {
                result.Add((runStart1, runStart2, runLength));
            }

            runLength = 0;
        }

        int a = 0, b = 0;
        while (a < n && b < m)
        {
            if (tokens1[a] == tokens2[b])
            {
                var tokenLength = TokenEnd(starts1, a, s1.Length) - starts1[a];
                if (runLength > 0 && starts1[a] == runStart1 + runLength && starts2[b] == runStart2 + runLength)
                {
                    runLength += tokenLength;
                }
                else
                {
                    FlushRun();
                    runStart1 = starts1[a];
                    runStart2 = starts2[b];
                    runLength = tokenLength;
                }

                a++;
                b++;
            }
            else if (lcs[(a + 1) * width + b] >= lcs[a * width + b + 1])
            {
                a++;
            }
            else
            {
                b++;
            }
        }

        FlushRun();
        return result;
    }

    private static int TokenEnd(List<int> starts, int index, int textLength)
    {
        return index + 1 < starts.Count ? starts[index + 1] : textLength;
    }

    private static (List<int> tokens, List<int> starts) Tokenize(string text, Dictionary<string, int> ids)
    {
        var tokens = new List<int>();
        var starts = new List<int>();
        var i = 0;
        while (i < text.Length)
        {
            var start = i;
            if (IsWordChar(text[i]))
            {
                while (i < text.Length && IsWordChar(text[i]))
                {
                    i++;
                }
            }
            else
            {
                i++;
            }

            var token = text.Substring(start, i - start);
            if (!ids.TryGetValue(token, out var id))
            {
                id = ids.Count;
                ids[token] = id;
            }

            tokens.Add(id);
            starts.Add(start);
        }

        return (tokens, starts);
    }

    private static (int maxLen, int maxPos1, int maxPos2) FindLongestUnusedRunByWalk(string s1, string s2, bool[] used1, bool[] used2)
    {
        int maxLen = 0;
        int maxPos1 = 0;
        int maxPos2 = 0;

        for (int i = 0; i < s1.Length; i++)
        {
            if (used1[i])
            {
                continue;
            }

            for (int j = 0; j < s2.Length; j++)
            {
                if (used2[j])
                {
                    continue;
                }

                int len = 0;
                while (i + len < s1.Length && j + len < s2.Length &&
                       !used1[i + len] && !used2[j + len] &&
                       s1[i + len] == s2[j + len])
                {
                    len++;
                }

                if (len > maxLen)
                {
                    maxLen = len;
                    maxPos1 = i;
                    maxPos2 = j;
                }
            }
        }

        return (maxLen, maxPos1, maxPos2);
    }

    private static (int maxLen, int maxPos1, int maxPos2) FindLongestUnusedRunByDiagonals(string s1, string s2, bool[] used1, bool[] used2)
    {
        int maxLen = 0;
        int maxPos1 = 0;
        int maxPos2 = 0;

        // Walking each anti-diagonal backward, the run length starting at (i, j) is just the
        // run below-right plus one - no per-cell re-walk, no table. The explicit tie-break
        // compensates for the diagonal visiting order.
        void WalkDiagonal(int startI, int startJ)
        {
            var steps = Math.Min(s1.Length - startI, s2.Length - startJ);
            var below = 0; // run length starting at (i + 1, j + 1)
            for (var t = steps - 1; t >= 0; t--)
            {
                int i = startI + t;
                int j = startJ + t;
                var run = !used1[i] && !used2[j] && s1[i] == s2[j] ? below + 1 : 0;
                below = run;

                if (run > maxLen ||
                    (run == maxLen && run > 0 && (i < maxPos1 || (i == maxPos1 && j < maxPos2))))
                {
                    maxLen = run;
                    maxPos1 = i;
                    maxPos2 = j;
                }
            }
        }

        for (int startI = 0; startI < s1.Length; startI++)
        {
            WalkDiagonal(startI, 0);
        }

        for (int startJ = 1; startJ < s2.Length; startJ++)
        {
            WalkDiagonal(0, startJ);
        }

        return (maxLen, maxPos1, maxPos2);
    }
}
