using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

/// <summary>
/// Crisp ASR's "Highlight word" button: "-ml 1 -sow" makes crispasr write one word per cue,
/// which on its own is not highlighting - post-processing merged the words straight back into
/// plain lines. The words are grouped into cues here and each cue is repeated once per word
/// with that word underlined, as whisper.cpp's word-level output is.
/// </summary>
public static partial class CrispAsrHighlightWords
{
    [GeneratedRegex(@"(?:^|\s)(-ml|--max-len)\s+1(?=\s|$)")]
    private static partial Regex MaxLenOneRegex();

    [GeneratedRegex(@"(?:^|\s)(-sow|--split-on-word)(?=\s|$)")]
    private static partial Regex SplitOnWordRegex();

    /// <summary>
    /// Subtitle Edit's own switch for the "Single words" button: keep crispasr's one-word cues as
    /// they are instead of building highlighted lines (#17518). crispasr does not know it, so it
    /// is taken out of the command line before crispasr runs.
    /// </summary>
    public const string SingleWordsSwitch = "--se-single-words";

    [GeneratedRegex(@"(?:^|\s)--se-single-words(?=\s|$)")]
    private static partial Regex SingleWordsRegex();

    /// <summary>
    /// True when the parameters ask for one word per segment, split at word boundaries. A maximum
    /// length on its own is not that - the "Standard" preset sets one.
    /// </summary>
    public static bool IsActive(string? commandLineParameters)
    {
        return IsOneWordPerCue(commandLineParameters) &&
               !SingleWordsRegex().IsMatch(commandLineParameters!);
    }

    /// <summary>
    /// True when the "Single words" switch is set together with one word per segment: every word
    /// stays a cue of its own with crispasr's timing, untouched by merging and splitting.
    /// </summary>
    public static bool IsSingleWordsActive(string? commandLineParameters)
    {
        return IsOneWordPerCue(commandLineParameters) &&
               SingleWordsRegex().IsMatch(commandLineParameters!);
    }

    /// <summary>The parameters as crispasr gets them: without Subtitle Edit's own switch.</summary>
    public static string RemoveSeSwitches(string? commandLineParameters)
    {
        if (string.IsNullOrEmpty(commandLineParameters))
        {
            return string.Empty;
        }

        return SingleWordsRegex().Replace(commandLineParameters, string.Empty).Trim();
    }

    private static bool IsOneWordPerCue(string? commandLineParameters)
    {
        return !string.IsNullOrEmpty(commandLineParameters) &&
               MaxLenOneRegex().IsMatch(commandLineParameters) &&
               SplitOnWordRegex().IsMatch(commandLineParameters);
    }

    /// <summary>One-word cues to cues with the active word underlined.</summary>
    public static List<ResultText> Build(IReadOnlyList<ResultText> wordCues, int maxCharsLatin)
    {
        var words = wordCues
            .Select(p => new Qwen3AsrWord(p.Text, (double)p.Start, (double)p.End))
            .ToList();

        var subtitle = Qwen3AsrWordSegmenter.BuildHighlightedSubtitle(words, maxCharsLatin);
        return subtitle.Paragraphs.Select(p => new ResultText
        {
            Start = (decimal)p.StartTime.TotalSeconds,
            End = (decimal)p.EndTime.TotalSeconds,
            Text = p.Text,
        }).ToList();
    }
}
