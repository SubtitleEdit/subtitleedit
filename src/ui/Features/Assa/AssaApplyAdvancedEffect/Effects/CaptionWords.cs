using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Assa.AssaApplyAdvancedEffect.Effects;

/// <summary>
/// Splits a line into words and line breaks for the word-by-word caption styles (highlight
/// box, single word pop, bold captions), and times each word by its length - a long word is
/// spoken longer than "a", which an even split ignores.
/// A line that already marks its active word (underline or a highlight color, like the
/// one-line-per-word output of speech-to-text) keeps its own timing: it becomes a single
/// slice with that word active.
/// </summary>
internal sealed class CaptionWords
{
    private static readonly Regex TokenRegex = new(@"\n|[^\S\n]+|\S+", RegexOptions.Compiled);

    public sealed class Token
    {
        public required string Text { get; init; }
        public bool IsWord { get; init; }
        public bool IsLineBreak { get; init; }
        public int WordIndex { get; init; } = -1;
    }

    public List<Token> Tokens { get; } = new();
    public List<string> Words { get; } = new();

    /// <summary>Word i is active from WordStartMs[i] to WordStartMs[i + 1] (ms from the line start).</summary>
    public double[] WordStartMs { get; private set; } = [];

    /// <summary>Index of the word the line itself marks as active, or -1 when none is marked.</summary>
    public int MarkedWordIndex { get; private set; } = -1;

    public bool HasMarkedWord => MarkedWordIndex >= 0;

    /// <summary>
    /// True when the line's own active-word marking drives the effect: one slice with the line's
    /// timing. Set for every line of a file that marks active words, also for the lines where no
    /// word is marked (the pauses between words) - those get no active word.
    /// </summary>
    public bool UsesMarks { get; private set; }

    /// <summary>True when any line marks an active word, so unmarked lines mean "no active word".</summary>
    public static bool AnyMarked(List<SubtitleLineViewModel> lines) =>
        lines.Any(l => Parse(l, upperCase: false)?.HasMarkedWord == true);

    /// <summary>
    /// The active word of each slice: every word in turn, or with marks the marked word only
    /// (-1 = a slice with no active word).
    /// </summary>
    public IEnumerable<int> ActiveWordIndices()
    {
        if (UsesMarks)
        {
            yield return MarkedWordIndex;
            yield break;
        }

        for (var i = 0; i < Words.Count; i++)
        {
            yield return i;
        }
    }

    public static CaptionWords? Parse(SubtitleLineViewModel line, bool upperCase, bool useMarks = false)
    {
        var text = HtmlUtil.RemoveHtmlTags(Utilities.RemoveSsaTags(line.Text), true)
            .Replace("\\N", "\n").Replace("\\n", "\n").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        if (upperCase)
        {
            text = text.ToUpperWithCapitalSharpS(CultureInfo.CurrentCulture);
        }

        var result = new CaptionWords();
        foreach (Match m in TokenRegex.Matches(text))
        {
            if (m.Value == "\n")
            {
                result.Tokens.Add(new Token { Text = "\\N", IsLineBreak = true });
            }
            else if (string.IsNullOrWhiteSpace(m.Value))
            {
                result.Tokens.Add(new Token { Text = " " });
            }
            else
            {
                result.Tokens.Add(new Token { Text = EscapeBraces(m.Value), IsWord = true, WordIndex = result.Words.Count });
                result.Words.Add(m.Value);
            }
        }

        if (result.Words.Count == 0)
        {
            return null;
        }

        result.WordStartMs = MakeTiming(result.Words, line.Duration.TotalMilliseconds);
        result.MarkedWordIndex = FindMarkedWord(line.Text, result.Words, upperCase);
        result.UsesMarks = useMarks || result.HasMarkedWord;
        return result;
    }

    /// <summary>
    /// The word marked as active by {\u1}/&lt;u&gt; or a highlight \1c color, or -1. Only a single
    /// marked word counts, so a fully colored line is not mistaken for an active word.
    /// </summary>
    internal static int FindMarkedWord(string rawText, List<string> words, bool upperCase = false)
    {
        if (string.IsNullOrEmpty(rawText) || words.Count == 0)
        {
            return -1;
        }

        var text = rawText
            .Replace("<u>", "{\\u1}", StringComparison.OrdinalIgnoreCase)
            .Replace("</u>", "{\\u0}", StringComparison.OrdinalIgnoreCase);
        var parsed = AdvancedEffectFancyKaraoke.ParseActiveWord(text);
        if (parsed == null)
        {
            return -1;
        }

        var activeWords = SplitPlainWords(parsed.Value.Active);
        if (activeWords.Count != 1)
        {
            return -1;
        }

        var index = SplitPlainWords(parsed.Value.Before).Count;
        var expected = upperCase ? activeWords[0].ToUpperWithCapitalSharpS(CultureInfo.CurrentCulture) : activeWords[0];
        return index < words.Count && string.Equals(words[index], expected, StringComparison.OrdinalIgnoreCase)
            ? index
            : -1;
    }

    private static List<string> SplitPlainWords(string s)
    {
        var plain = HtmlUtil.RemoveHtmlTags(s, true).Replace("\\N", " ").Replace("\\n", " ");
        return plain.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static double[] MakeTiming(List<string> words, double totalMs)
    {
        // weight = letters + a constant, so short words still get a readable slice
        var weights = new double[words.Count];
        var sum = 0.0;
        for (var i = 0; i < words.Count; i++)
        {
            weights[i] = words[i].Length + 2.0;
            sum += weights[i];
        }

        var starts = new double[words.Count + 1];
        for (var i = 0; i < words.Count; i++)
        {
            starts[i + 1] = starts[i] + Math.Max(0, totalMs) * weights[i] / sum;
        }

        starts[words.Count] = Math.Max(0, totalMs);
        return starts;
    }

    /// <summary>
    /// A copy of the line covering only word <paramref name="wordIndex"/>'s time slice, with the
    /// line's positioning tags (a \move continues across the slices).
    /// </summary>
    public SubtitleLineViewModel MakeSlice(SubtitleLineViewModel line, int wordIndex, string posTags, out string slicePosTags)
    {
        var slice = new SubtitleLineViewModel(line, generateNewId: true);
        if (UsesMarks)
        {
            slicePosTags = posTags;
            return slice;
        }

        var startMs = WordStartMs[wordIndex];
        var endMs = WordStartMs[wordIndex + 1];
        slice.StartTime = line.StartTime.Add(TimeSpan.FromMilliseconds(startMs));
        slice.EndTime = wordIndex == Words.Count - 1 ? line.EndTime : line.StartTime.Add(TimeSpan.FromMilliseconds(endMs));
        slicePosTags = string.IsNullOrEmpty(posTags)
            ? string.Empty
            : AdvancedEffectUtil.AdjustMoveForSegment(posTags, startMs, endMs - startMs, line.Duration.TotalMilliseconds);
        return slice;
    }

    public static string GetStyleName(SubtitleLineViewModel line) => string.IsNullOrWhiteSpace(line.Style) ? "Default" : line.Style;

    public static SsaStyle GetStyle(string header, SubtitleLineViewModel line) =>
        AdvancedSubStationAlpha.GetSsaStyle(GetStyleName(line), string.IsNullOrEmpty(header) ? AdvancedSubStationAlpha.DefaultHeader : header);

    /// <summary>\fscx/\fscy for a percentage of the style's own scale.</summary>
    public static string Scale(SsaStyle style, double percent) =>
        $"\\fscx{AdvancedEffectUtil.Tag((double)style.ScaleX * percent / 100)}\\fscy{AdvancedEffectUtil.Tag((double)style.ScaleY * percent / 100)}";

    public static string ToAssColor(SKColor color) => $"&H{color.Blue:X2}{color.Green:X2}{color.Red:X2}&";

    // a literal brace would open/close an override block
    private static string EscapeBraces(string s) => s.Replace("{", "(").Replace("}", ")");
}
