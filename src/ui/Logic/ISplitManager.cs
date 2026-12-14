using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Enums;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// How to split the editable original text of a row along with its translation (#14434).
/// </summary>
/// <param name="TextIndex">
/// Caret position in the original text, or -1 to auto-split the original on its own line break
/// (or auto-break). The original never shares the translation's caret: the natural split point
/// differs between the two languages.
/// </param>
/// <param name="LanguageCode">Two-letter language of the original; dialog-dash and auto-break rules depend on it.</param>
public sealed record OriginalSplit(int TextIndex, string LanguageCode);

public interface ISplitManager
{
    void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, string languageCode);
    void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, double videoPositionSeconds, string languageCode);
    void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, double videoPositionSeconds, int textIndex, string languageCode);
    void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, int textIndex, string languageCode);

    /// <summary>
    /// Splits <paramref name="subtitle"/> and, when <paramref name="original"/> is given, its
    /// <see cref="SubtitleLineViewModel.OriginalText"/> too. With null the original is copied
    /// whole onto both halves, which is what a read-only reference wants.
    /// </summary>
    /// <param name="allowEmptySecond">
    /// A <paramref name="textIndex"/> at the end of the text keeps all of it in the first half and
    /// leaves the second empty (SE 4's split at video and text box position, #16095) instead of
    /// falling back to the line break.
    /// </param>
    void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, double videoPositionSeconds, int textIndex, string languageCode, OriginalSplit? original, bool allowEmptySecond = false);
}

public class SplitManager : ISplitManager
{
    public void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, double videoPositionSeconds, int textIndex, string languageCode)
    {
        Split(subtitles, subtitle, videoPositionSeconds, textIndex, languageCode, original: null);
    }

    public void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, double videoPositionSeconds, int textIndex, string languageCode, OriginalSplit? original, bool allowEmptySecond = false)
    {
        var idx = subtitles.IndexOf(subtitle);
        if (idx < 0 || idx >= subtitles.Count)
        {
            return; // Subtitle not found in the collection
        }

        var newSubtitle = new SubtitleLineViewModel(subtitle, true);
        var originalStartMs = subtitle.StartTime.TotalMilliseconds;
        var originalDurationMs = subtitle.Duration.TotalMilliseconds;
        var originalEndMs = subtitle.EndTime.TotalMilliseconds;

        var hasUserVideoPosition = videoPositionSeconds > 0
            && videoPositionSeconds > subtitle.StartTime.TotalSeconds
            && videoPositionSeconds < subtitle.EndTime.TotalSeconds;

        var (firstText, secondText) = allowEmptySecond && IsAtEndOfText(subtitle.Text, textIndex)
            ? (subtitle.Text.Trim(), string.Empty)
            : SplitText(subtitle.Text, textIndex, languageCode);
        subtitle.Text = firstText;
        newSubtitle.Text = secondText;

        // An editable original is split by the same rules, at its own caret or on its own line
        // break. Before #14434 the copy constructor above left the complete original on both
        // halves, so every split desynchronized the two columns.
        if (original != null && !string.IsNullOrEmpty(subtitle.OriginalText))
        {
            var (firstOriginal, secondOriginal) = SplitText(subtitle.OriginalText, original.TextIndex, original.LanguageCode);
            subtitle.OriginalText = firstOriginal;
            newSubtitle.OriginalText = secondOriginal;
        }

        // Time split — done AFTER the text split so we can weight the divide point
        // by the resulting text-length ratio when no user video position was given.
        //
        // The gap between the two halves is the full MinimumBetweenLines (SE 4 parity).
        // Before #11247 follow-up, SE 5 inserted only half the configured gap because
        // `gap` was divided by 2 and applied only on the leading edge.
        var minGapMs = Se.Settings.General.MinimumBetweenLines.GetMilliseconds();
        var halfGapMs = minGapMs / 2.0;

        double subtitleEndMs;
        double newSubtitleStartMs;

        if (hasUserVideoPosition)
        {
            // User picked a video frame — the "Split behavior" setting decides on which
            // side of it the full MinGap goes (SE 4's SplitBehavior in SetSplitTime, #17266).
            var divideMs = videoPositionSeconds * 1000.0;
            switch (GetSplitBehavior())
            {
                case SplitBehaviorType.GapCenter:
                    subtitleEndMs = divideMs - halfGapMs;
                    newSubtitleStartMs = divideMs + halfGapMs;
                    break;
                case SplitBehaviorType.GapRight:
                    subtitleEndMs = divideMs;
                    newSubtitleStartMs = divideMs + minGapMs;
                    break;
                default: // GapLeft: the frame becomes the start of the new line
                    subtitleEndMs = divideMs - minGapMs;
                    newSubtitleStartMs = divideMs;
                    break;
            }
        }
        else
        {
            // Auto-split — divide at the midpoint, weighted by the text-length
            // ratio of the two halves when they differ by more than a couple of
            // characters. Clamp to [0.25, 0.75] so a very lopsided split still
            // produces two viable durations. SE 4 Main.cs:12808 SetSplitTime.
            var firstTextLen = StripForLengthMeasure(subtitle.Text).Length;
            var secondTextLen = StripForLengthMeasure(newSubtitle.Text).Length;

            var startFactor = 0.5;
            if (Math.Abs(firstTextLen - secondTextLen) > 2)
            {
                var total = firstTextLen + secondTextLen;
                if (total > 0)
                {
                    startFactor = (double)firstTextLen / total;
                    if (startFactor < 0.25)
                    {
                        startFactor = 0.25;
                    }
                    if (startFactor > 0.75)
                    {
                        startFactor = 0.75;
                    }
                }
            }

            var middleMs = originalStartMs + originalDurationMs * startFactor;
            subtitleEndMs = middleMs - halfGapMs;
            newSubtitleStartMs = middleMs + halfGapMs;
        }

        // Don't let either half collapse to zero / negative duration when MinGap is
        // larger than the available headroom on a short subtitle. Each half needs
        // strictly positive duration; we give up the configured gap before we give
        // up a positive duration on either side.
        if (subtitleEndMs < originalStartMs + 1)
        {
            subtitleEndMs = originalStartMs + 1;
        }
        if (newSubtitleStartMs > originalEndMs - 1)
        {
            newSubtitleStartMs = originalEndMs - 1;
        }
        if (subtitleEndMs > newSubtitleStartMs)
        {
            // No room left for the requested gap — collapse to the midpoint of the
            // available window so both halves still end up with positive duration
            // (originalEnd > newSubtitleStart > originalStart, and
            //  originalStart < subtitleEnd < originalEnd).
            var midpoint = (subtitleEndMs + newSubtitleStartMs) / 2.0;
            subtitleEndMs = midpoint;
            newSubtitleStartMs = midpoint;
        }

        subtitle.EndTime = TimeSpan.FromMilliseconds(subtitleEndMs);
        newSubtitle.SetStartTimeOnly(TimeSpan.FromMilliseconds(newSubtitleStartMs));

        subtitles.Insert(idx + 1, newSubtitle);
    }

    /// <summary>The configured <see cref="SplitBehaviorType"/>; an unknown or missing value is <see cref="SplitBehaviorType.GapLeft"/>.</summary>
    public static SplitBehaviorType GetSplitBehavior()
    {
        return Enum.TryParse<SplitBehaviorType>(Se.Settings.Tools.SplitBehavior, out var behavior) && Enum.IsDefined(behavior)
            ? behavior
            : SplitBehaviorType.GapLeft;
    }

    /// <summary>True when <paramref name="textIndex"/> has text before it and only whitespace (or nothing) after it.</summary>
    private static bool IsAtEndOfText(string text, int textIndex)
    {
        return textIndex > 0 && textIndex <= text.Length &&
               !string.IsNullOrWhiteSpace(text.Substring(0, textIndex)) &&
               string.IsNullOrWhiteSpace(text.Substring(textIndex));
    }

    /// <summary>
    /// Splits one text into two halves: at <paramref name="textIndex"/> when it is inside the
    /// text, otherwise on the line break (two lines), a weighted line count (more), or an
    /// auto-break (one line). Dialog dashes, continuation style and tag balancing are applied
    /// the same way for the translation and the original.
    /// </summary>
    private static (string First, string Second) SplitText(string text, int textIndex, string languageCode)
    {
        var first = text;
        var second = string.Empty;
        var lines = text.SplitToLines();

        // A caret with no text on one side (e.g. still at the end of the text) would leave one
        // half empty, so it falls back to the line break just like a caret at the start (#14962).
        var splitAtCaret = textIndex > 0 && textIndex <= text.Length &&
            !string.IsNullOrWhiteSpace(text.Substring(0, textIndex)) &&
            !string.IsNullOrWhiteSpace(text.Substring(textIndex));

        // #17642: blank lines between two speakers still form one split boundary.
        // Keep the original text for caret offsets and leave splits within a speaker alone.
        if (lines.Count > 2 && !string.IsNullOrWhiteSpace(lines[0]) && !string.IsNullOrWhiteSpace(lines[^1]) &&
            (!splitAtCaret || (textIndex >= lines[0].Length && textIndex <= text.Length - lines[^1].Length)) &&
            lines.Skip(1).SkipLast(1).All(string.IsNullOrWhiteSpace))
        {
            lines = [lines[0], lines[^1]];
        }

        if (splitAtCaret)
        {
            first = text.Substring(0, textIndex).Trim();
            second = text.Substring(textIndex).Trim();

            if (lines.Count == 2)
            {
                var dialogHelper = new DialogSplitMerge { DialogStyle = Configuration.Settings.General.DialogStyle, TwoLetterLanguageCode = languageCode };
                if (dialogHelper.IsDialog(lines))
                {
                    first = DialogSplitMerge.RemoveStartDash(first);
                    second = DialogSplitMerge.RemoveStartDash(second);
                }
            }

            // SE 4 parity (#11245 follow-up): if either half ends up with a single line
            // longer than the configured max, auto-break it. Cursor-split at the middle
            // of a long single-line subtitle would otherwise leave a too-wide line.
            first = AutoBreakIfTooLong(first, languageCode);
            second = AutoBreakIfTooLong(second, languageCode);
        }
        else if (lines.Count == 2)
        {
            var dialogHelper = new DialogSplitMerge { DialogStyle = Configuration.Settings.General.DialogStyle, TwoLetterLanguageCode = languageCode };
            if (dialogHelper.IsDialog(lines))
            {
                // #14800: RemoveStartDash skips leading {\...}/<...> tags, so a formatted
                // dialog line like "{\i1}- Hi!{\i0}" loses its dash too.
                second = DialogSplitMerge.RemoveStartDash(lines[1].Trim());
                first = DialogSplitMerge.RemoveStartDash(lines[0].Trim());
            }
            else
            {
                second = lines[1].Trim();
                first = lines[0].Trim();
            }
        }
        else if (lines.Count > 2)
        {
            var splitIndex = lines.Count / 2;

            if (lines.Count % 2 == 1) // odd number of lines
            {
                if (Se.Settings.Tools.SplitOddLinesAction == nameof(SplitOddLinesActionType.WeightTop))
                {
                    splitIndex = splitIndex + 1;
                }
                else if (Se.Settings.Tools.SplitOddLinesAction == nameof(SplitOddLinesActionType.WeightBottom))
                {
                    // no changes
                }
                else // SplitUnevenLineActionType.Smart
                {
                    var try1First = string.Join(Environment.NewLine, lines.GetRange(0, splitIndex + 1)).Trim();
                    var try1Second = string.Join(Environment.NewLine, lines.GetRange(splitIndex + 1, lines.Count - (splitIndex + 1))).Trim();

                    var try2First = string.Join(Environment.NewLine, lines.GetRange(0, splitIndex)).Trim();
                    var try2Second = string.Join(Environment.NewLine, lines.GetRange(splitIndex, lines.Count - splitIndex)).Trim();

                    if (try1First.EndsWith('.') && !try2First.EndsWith('.'))
                    {
                        splitIndex = splitIndex + 1;
                    }
                    else if (!try1First.EndsWith(".") && try2First.EndsWith('.'))
                    {
                        // no changes
                    }
                    else if (Math.Abs(try1First.Length - try1Second.Length) < Math.Abs(try2First.Length - try2Second.Length))
                    {
                        splitIndex = splitIndex + 1;
                    }
                }
            }

            first = string.Join(Environment.NewLine, lines.GetRange(0, splitIndex)).Trim();
            second = string.Join(Environment.NewLine, lines.GetRange(splitIndex, lines.Count - splitIndex)).Trim();
        }
        else
        {
            var brokenLines = Utilities.AutoBreakLine(text, Se.Settings.General.SubtitleLineMaximumLength, 0, languageCode).SplitToLines();
            if (brokenLines.Count == 2)
            {
                first = brokenLines[0].Trim();
                second = brokenLines[1].Trim();
            }
            else
            {
                first = text;
                second = string.Empty;
            }
        }

        // SE 4 parity (#12195): "Split line at cursor" applies the configured continuation
        // style (e.g. "Ellipses (trailing only)") to the halves - a trailing ellipsis on
        // the first line, and a leading marker on the second for leading styles - instead
        // of a clean cut.
        if (!string.IsNullOrWhiteSpace(first)
            && !string.IsNullOrWhiteSpace(second)
            && Enum.TryParse<ContinuationStyle>(Se.Settings.General.ContinuationStyle, out var continuationStyle)
            && continuationStyle != ContinuationStyle.None)
        {
            var continuationProfile = ContinuationUtilities.GetContinuationProfile(continuationStyle);
            if (ContinuationUtilities.ShouldAddSuffix(first, continuationProfile))
            {
                first = ContinuationUtilities.AddSuffixIfNeeded(first, continuationProfile, false);
                second = ContinuationUtilities.AddPrefixIfNeeded(second, continuationProfile, false);
            }
        }

        return FixTags(first, second);
    }

    // Strip HTML/ASSA tags and ALL line-break variants for length measurement.
    // Subtitle text may contain CRLF, LF, CR, or Unicode line separator (U+2028)
    // regardless of platform — these are all recognised by SplitToLines — and
    // counting them as characters would skew the proportional-duration weighting.
    private static string StripForLengthMeasure(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var stripped = HtmlUtil.RemoveHtmlTags(text, true);
        var sb = new System.Text.StringBuilder(stripped.Length);
        foreach (var c in stripped)
        {
            // CR, LF, NEL (U+0085), line separator (U+2028), paragraph separator (U+2029).
            if (c == '\r' || c == '\n' || c == '\u0085' || c == '\u2028' || c == '\u2029')
            {
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    // Mirrors SE 4's per-half guard in SplitSelectedParagraph: if any line in `text`
    // (after stripping HTML/ASSA tags for measurement) is over the configured
    // single-line max length, fold it via Utilities.AutoBreakLine. Otherwise the user
    // keeps the line breaks they intentionally chose.
    private static string AutoBreakIfTooLong(string text, string languageCode)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var maxLen = Configuration.Settings.General.SubtitleLineMaximumLength;
        if (maxLen <= 0)
        {
            return text;
        }

        var anyLineTooLong = HtmlUtil.RemoveHtmlTags(text, true)
            .SplitToLines()
            .Any(line => line.Length > maxLen);

        return anyLineTooLong ? Utilities.AutoBreakLine(text, languageCode) : text;
    }

    private static readonly (string Open, string Close)[] SimpleHtmlTags =
    [
        ("<b>", "</b>"),
        ("<i>", "</i>"),
        ("<u>", "</u>"),
        ("<box>", "</box>"), // EBU STL teletext boxing
    ];

    private static readonly string[] CompoundHtmlOpenPrefixes = ["<font", "<color"];
    private static readonly string[] CompoundHtmlCloseTags = ["</font>", "</color>"];

    private static (string, string) FixTags(string text1, string text2)
    {
        if (string.IsNullOrEmpty(text1) && string.IsNullOrEmpty(text2))
        {
            return (text1, text2);
        }

        var closingToAppend = new List<string>();
        var openingToPrepend = new List<string>();

        // Handle simple HTML tags: <b>, <i>, <u>, <box>
        foreach (var (open, close) in SimpleHtmlTags)
        {
            var openCount = CountOccurrences(text1, open);
            var closeCount = CountOccurrences(text1, close);
            var unclosed = openCount - closeCount;
            if (unclosed > 0)
            {
                for (var i = 0; i < unclosed; i++)
                {
                    closingToAppend.Add(close);
                }
                if (!string.IsNullOrEmpty(text2))
                {
                    for (var i = 0; i < unclosed; i++)
                    {
                        openingToPrepend.Add(open);
                    }
                }
            }
        }

        // Handle compound HTML tags: <font ...>, <color ...>
        foreach (var (prefix, closeTag) in CompoundHtmlOpenPrefixes.Zip(CompoundHtmlCloseTags))
        {
            var openCount = CountCompoundOpenTags(text1, prefix);
            var closeCount = CountOccurrences(text1, closeTag);
            var unclosed = openCount - closeCount;
            if (unclosed > 0)
            {
                for (var i = 0; i < unclosed; i++)
                {
                    closingToAppend.Add(closeTag);
                }
                if (!string.IsNullOrEmpty(text2))
                {
                    // Re-open with the last unclosed opening tag
                    var lastOpenTag = GetLastUnclosedCompoundTag(text1, prefix, closeTag);
                    if (lastOpenTag != null)
                    {
                        for (var i = 0; i < unclosed; i++)
                        {
                            openingToPrepend.Add(lastOpenTag);
                        }
                    }
                }
            }
        }

        if (closingToAppend.Count > 0)
        {
            text1 = text1 + string.Concat(closingToAppend);
        }

        if (openingToPrepend.Count > 0)
        {
            text2 = string.Concat(openingToPrepend) + text2;
        }

        // Handle ASSA tags: propagate active state tags to text2
        if (!string.IsNullOrEmpty(text2))
        {
            text2 = PropagateAssaTags(text1, text2);
        }

        return (text1, text2);
    }

    private static int CountOccurrences(string text, string tag)
    {
        var count = 0;
        var idx = 0;
        while ((idx = text.IndexOf(tag, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            idx += tag.Length;
        }
        return count;
    }

    private static int CountCompoundOpenTags(string text, string prefix)
    {
        var count = 0;
        var idx = 0;
        while ((idx = text.IndexOf(prefix, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            idx += prefix.Length;
        }
        return count;
    }

    private static string? GetLastUnclosedCompoundTag(string text, string prefix, string closeTag)
    {
        // Collect all opening tags in order, then simulate close tags consuming the last opened
        var openTags = new List<(int pos, string tag)>();
        var idx = 0;
        while ((idx = text.IndexOf(prefix, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var end = text.IndexOf('>', idx);
            if (end < 0)
            {
                break;
            }
            openTags.Add((idx, text.Substring(idx, end - idx + 1)));
            idx = end + 1;
        }

        // Remove one open tag per close tag found (last-in-first-out)
        idx = 0;
        while ((idx = text.IndexOf(closeTag, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            if (openTags.Count > 0)
            {
                openTags.RemoveAt(openTags.Count - 1);
            }
            idx += closeTag.Length;
        }

        return openTags.Count > 0 ? openTags[^1].tag : null;
    }

    private static string PropagateAssaTags(string text1, string text2)
    {
        // Walk every {\...} override block of text1 in order and track which state is still
        // active at its end, then re-open that state at the start of text2.
        //
        // #14800: the ASSA reader merges adjacent blocks ("{\i1}{\c&H00ff00&}" becomes
        // "{\i1\c&H00ff00&}"), so matching on the literal "\i1}" missed a toggle that was
        // not last in its block and the italic never reached the second half. Tags are
        // parsed per block here, so position inside the block no longer matters.
        string? bold = null;
        string? italic = null;
        string? underline = null;
        string? fontName = null;
        string? color = null;
        string? alignment = null;
        // \pos and \move are mutually exclusive (the last one wins), so they share one tracker.
        string? position = null;

        foreach (var block in GetAssaBlocks(text1))
        {
            // Reset per block: a \t(...) transform is contained in one override
            // block, and resetting contains any unbalanced paren to its block.
            var parenDepth = 0;
            foreach (var tag in SplitAssaBlock(block))
            {
                // SplitAssaBlock splits naively on '\', so tags inside a \t(...)
                // transform appear as ordinary segments: in a multi-tag transform
                // such as \t(0,1000,\pos(100,200)\fs20) the "pos(100,200)" segment
                // looks top-level (the same-segment ')' guard on \pos/\move below
                // only catches the canonical \t(200,\pos(...)) form). Track
                // parenthesis depth across segments: the segment starting a
                // transform and every segment while the depth is still open are
                // animation targets, not the first half's static state, so none
                // of the tracked branches below may see them - this applies to
                // all of them (\r, \b, \i, \u, \fn, \c, \an, \pos/\move), not
                // just the alignment/position ones. Their parens adjust the
                // depth, clamped at zero. Counting every segment's parens is
                // harmless for balanced tags (\pos(...), \move(...), \fn(...));
                // an unbalanced '(' in a pathological \fn font name can swallow
                // the rest of that block, but the per-block reset contains it
                // and nothing crashes.
                var insideTransform = parenDepth > 0 || tag.StartsWith("t(", StringComparison.Ordinal);
                foreach (var c in tag)
                {
                    if (c == '(')
                    {
                        parenDepth++;
                    }
                    else if (c == ')' && parenDepth > 0)
                    {
                        parenDepth--;
                    }
                }

                if (insideTransform)
                {
                    continue;
                }

                if (tag == "r" || tag.StartsWith("r", StringComparison.Ordinal) && !tag.StartsWith("rnd", StringComparison.Ordinal))
                {
                    // {\r} / {\rStyle} resets every override
                    bold = italic = underline = fontName = color = alignment = position = null;
                }
                else if (tag == "b1")
                {
                    bold = "{\\b1}";
                }
                else if (tag == "b0")
                {
                    bold = null;
                }
                else if (tag == "i1")
                {
                    italic = "{\\i1}";
                }
                else if (tag == "i0")
                {
                    italic = null;
                }
                else if (tag == "u1")
                {
                    underline = "{\\u1}";
                }
                else if (tag == "u0")
                {
                    underline = null;
                }
                else if (tag.StartsWith("fn", StringComparison.Ordinal))
                {
                    fontName = tag.Length > 2 ? "{\\" + tag + "}" : null;
                }
                else if (tag == "c" || tag == "1c")
                {
                    color = null;
                }
                else if (tag.StartsWith("c&H", StringComparison.Ordinal) || tag.StartsWith("1c&H", StringComparison.Ordinal))
                {
                    color = "{\\" + tag + "}";
                }
                else if (tag.Length == 3 && tag[0] == 'a' && tag[1] == 'n' && tag[2] >= '1' && tag[2] <= '9')
                {
                    alignment = "{\\" + tag + "}";
                }
                else if ((tag.StartsWith("pos(", StringComparison.Ordinal) || tag.StartsWith("move(", StringComparison.Ordinal)) &&
                         tag.EndsWith(")", StringComparison.Ordinal) && tag.IndexOf(')') == tag.Length - 1)
                {
                    // Full tag including "(...)" - SplitAssaBlock splits on '\', so the
                    // parenthesised, comma-separated arguments stay intact in one tag.
                    // Re-opened verbatim below: \move times are relative to the event start,
                    // so a copied \move replays from its t1/t2 within text2 (#14204).
                    position = "{\\" + tag + "}";
                }
            }
        }

        var tagsToAdd = new List<string>();
        if (bold != null)
        {
            tagsToAdd.Add(bold);
        }
        if (italic != null)
        {
            tagsToAdd.Add(italic);
        }
        if (underline != null)
        {
            tagsToAdd.Add(underline);
        }
        if (fontName != null)
        {
            tagsToAdd.Add(fontName);
        }
        if (color != null)
        {
            tagsToAdd.Add(color);
        }
        if (alignment != null)
        {
            tagsToAdd.Add(alignment);
        }
        if (position != null)
        {
            tagsToAdd.Add(position);
        }

        if (tagsToAdd.Count == 0)
        {
            return text2;
        }

        // Each entry is a complete "{...}" block, so concatenate them as-is.
        return string.Concat(tagsToAdd) + text2;
    }

    /// <summary>Returns the inner text of every "{\...}" block in order (without the braces).</summary>
    private static IEnumerable<string> GetAssaBlocks(string text)
    {
        var idx = 0;
        while (idx < text.Length)
        {
            var start = text.IndexOf("{\\", idx, StringComparison.Ordinal);
            if (start < 0)
            {
                yield break;
            }

            var end = text.IndexOf('}', start);
            if (end < 0)
            {
                yield break;
            }

            yield return text.Substring(start + 1, end - start - 1);
            idx = end + 1;
        }
    }

    /// <summary>Splits the inner text of an override block into its tags, e.g. "\i1\c&H00ff00&" → ["i1", "c&H00ff00&"].</summary>
    private static IEnumerable<string> SplitAssaBlock(string block)
    {
        var parts = block.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            var tag = part.Trim();
            if (tag.Length > 0)
            {
                yield return tag;
            }
        }
    }

    public void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, string languageCode)
    {
        Split(subtitles, subtitle, -1, -1, languageCode);
    }

    public void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, double videoPositionSeconds, string languageCode)
    {
        Split(subtitles, subtitle, videoPositionSeconds, -1, languageCode);
    }

    public void Split(ObservableCollection<SubtitleLineViewModel> subtitles, SubtitleLineViewModel subtitle, int textIndex, string languageCode)
    {
        Split(subtitles, subtitle, -1, textIndex, languageCode);
    }
}