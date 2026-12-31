using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

public enum SwearWordAction
{
    Mute,
    Beep,
    Replace,
}

/// <summary>One found word as the user left it: where it is, and what to do with it.</summary>
/// <param name="FirstWordIndex">The first heard word it covers, or -1 for a range marked by hand.</param>
public sealed record SwearWordSelection(
    double StartSeconds, double EndSeconds, SwearWordAction Action, string Replacement, int FirstWordIndex, int LastWordIndex);

/// <summary>One stretch of audio to change.</summary>
public sealed record SwearWordEdit(double StartSeconds, double EndSeconds, SwearWordAction Action)
{
    /// <summary>What the cloned voice says, for <see cref="SwearWordAction.Replace"/>.</summary>
    public string SpokenText { get; init; } = string.Empty;

    // A standalone waveform replacement must fit the selection and must never fall back to mute.
    internal bool IsWaveformReplacement { get; init; }

    // Retry just the selected words if the cloned sentence fails verification.
    internal IReadOnlyList<SwearWordEdit> WordEdits { get; init; } = Array.Empty<SwearWordEdit>();

    /// <summary>The new speech has to be over by here, where the next word starts.</summary>
    public double SlotEndSeconds { get; init; }

    /// <summary>The speech the voice is cloned from, and exactly what is said in it.</summary>
    public double ReferenceStartSeconds { get; init; }
    public double ReferenceEndSeconds { get; init; }
    public string ReferenceText { get; init; } = string.Empty;

    /// <summary>Tells which speech the reference is, whatever the times are counted from.</summary>
    public string ReferenceKey { get; init; } = string.Empty;
}

/// <summary>Turns the selected words into the audio edits to make.</summary>
public static class SwearWordEditPlanner
{
    private const double SentenceGapSeconds = 0.8;
    private const double MaxSentenceSeconds = 12;

    /// <summary>A voice clones poorly from less than this, so neighbouring sentences are added.</summary>
    private const double PreferredReferenceSeconds = 3.0;
    private const double MaxReferenceSeconds = 15.0;
    private const double MaxReferenceGapSeconds = 1.0;

    /// <summary>How far new speech may run into the silence after the words it replaces.</summary>
    private const double MaxRunOnSeconds = 0.5;

    /// <summary>
    /// The heard words as sentences (first and last word index): split at sentence punctuation, at
    /// pauses and - as speech-to-text does not always punctuate - when they get too long.
    /// </summary>
    public static List<(int First, int Last)> GetSentences(IReadOnlyList<SpeechToTextCheck.HeardWord> words)
    {
        var sentences = new List<(int, int)>();
        var first = 0;
        for (var i = 0; i < words.Count; i++)
        {
            if (i == words.Count - 1 ||
                EndsSentence(words[i].Word) ||
                words[i + 1].StartSeconds - words[i].EndSeconds > SentenceGapSeconds ||
                words[i + 1].EndSeconds - words[first].StartSeconds > MaxSentenceSeconds)
            {
                sentences.Add((first, i));
                first = i + 1;
            }
        }

        return sentences;
    }

    private static bool EndsSentence(string word)
    {
        var text = word.TrimEnd('"', '\'', ')', '\u201d', '\u00bb');
        return text.Length > 0 && ".?!\u2026".Contains(text[^1]);
    }

    /// <summary>
    /// The start to cut at: speech-to-text puts the start of a word a little late, so the first
    /// sound would still be heard. Never more than halfway into the word before.
    /// </summary>
    public static double GetStart(IReadOnlyList<SpeechToTextCheck.HeardWord> words, int index, double leadSeconds)
    {
        var start = words[index].StartSeconds - leadSeconds;
        var earliest = index > 0 ? (words[index - 1].StartSeconds + words[index - 1].EndSeconds) / 2 : 0;
        return Math.Min(words[index].StartSeconds, Math.Max(earliest, start));
    }

    /// <param name="wholeSentences">
    /// Speak the whole sentence anew instead of only the word. A sentence that also has a word to
    /// mute or beep keeps its own speech, as nobody knows where that word would be in the new one.
    /// </param>
    public static List<SwearWordEdit> Plan(
        IReadOnlyList<SwearWordSelection> selections,
        IReadOnlyList<SpeechToTextCheck.HeardWord> words,
        bool wholeSentences)
    {
        var sentences = GetSentences(words);
        var edits = new List<SwearWordEdit>();
        var done = new HashSet<SwearWordSelection>();
        foreach (var selection in selections)
        {
            if (done.Contains(selection) || selection.EndSeconds <= selection.StartSeconds)
            {
                continue;
            }

            if (selection.Action != SwearWordAction.Replace || string.IsNullOrWhiteSpace(selection.Replacement))
            {
                // Nothing to say is the same as silence.
                var action = selection.Action == SwearWordAction.Replace ? SwearWordAction.Mute : selection.Action;
                edits.Add(new SwearWordEdit(selection.StartSeconds, selection.EndSeconds, action));
                continue;
            }

            var sentenceIndex = sentences.FindIndex(p => selection.FirstWordIndex >= p.First && selection.FirstWordIndex <= p.Last);
            SwearWordEdit WordEdit(SwearWordSelection word) =>
                WithReference(words, sentences, sentenceIndex, new SwearWordEdit(word.StartSeconds, word.EndSeconds, SwearWordAction.Replace)
                {
                    SpokenText = word.Replacement.Trim(),
                });

            if (sentenceIndex >= 0 && wholeSentences)
            {
                var (first, last) = sentences[sentenceIndex];
                var inSentence = selections.Where(p => p.FirstWordIndex >= first && p.FirstWordIndex <= last).ToList();
                if (inSentence.All(p => p.Action == SwearWordAction.Replace && !string.IsNullOrWhiteSpace(p.Replacement) && p.LastWordIndex <= last))
                {
                    done.UnionWith(inSentence);
                    edits.Add(WithReference(words, sentences, sentenceIndex, new SwearWordEdit(
                        Math.Min(words[first].StartSeconds, inSentence.Min(p => p.StartSeconds)),
                        Math.Max(words[last].EndSeconds, inSentence.Max(p => p.EndSeconds)),
                        SwearWordAction.Replace)
                    {
                        WordEdits = inSentence.Count == 1 && inSentence[0].FirstWordIndex == first && inSentence[0].LastWordIndex == last
                            ? Array.Empty<SwearWordEdit>()
                            : inSentence.OrderBy(p => p.StartSeconds).Select(WordEdit).ToArray(),
                        SpokenText = BuildSentence(words, first, last, inSentence),
                    }));
                    continue;
                }
            }

            if (sentenceIndex < 0)
            {
                // A range marked by hand: clone from the speech nearest to it.
                sentenceIndex = NearestSentence(words, sentences, selection.StartSeconds);
            }

            edits.Add(WordEdit(selection));
        }

        return edits.OrderBy(p => p.StartSeconds).ToList();
    }

    private static int NearestSentence(IReadOnlyList<SpeechToTextCheck.HeardWord> words, List<(int First, int Last)> sentences, double seconds)
    {
        var nearest = -1;
        var nearestDistance = double.MaxValue;
        for (var i = 0; i < sentences.Count; i++)
        {
            var start = words[sentences[i].First].StartSeconds;
            var end = words[sentences[i].Last].EndSeconds;
            var distance = Math.Max(0, Math.Max(start - seconds, seconds - end));
            if (distance < nearestDistance)
            {
                nearest = i;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    /// <summary>The sentence with the replacements in, keeping capitals and punctuation around them.</summary>
    internal static string BuildSentence(
        IReadOnlyList<SpeechToTextCheck.HeardWord> words, int first, int last, IReadOnlyList<SwearWordSelection> replacements)
    {
        var parts = new List<string>();
        for (var i = first; i <= last; i++)
        {
            var replacement = replacements.FirstOrDefault(p => p.FirstWordIndex == i);
            if (replacement == null)
            {
                parts.Add(words[i].Word);
                continue;
            }

            var text = replacement.Replacement.Trim();
            if (char.IsUpper(words[i].Word.FirstOrDefault(char.IsLetter)))
            {
                text = char.ToUpper(text[0]) + text[1..];
            }

            var end = Math.Max(i, replacement.LastWordIndex);
            var lastWord = words[end].Word;
            var tail = lastWord.Length;
            while (tail > 0 && !char.IsLetterOrDigit(lastWord[tail - 1]))
            {
                tail--;
            }

            parts.Add(text + lastWord[tail..]);
            i = end;
        }

        return string.Join(' ', parts);
    }

    private static SwearWordEdit WithReference(
        IReadOnlyList<SpeechToTextCheck.HeardWord> words, List<(int First, int Last)> sentences, int sentenceIndex, SwearWordEdit edit)
    {
        var next = words.FirstOrDefault(p => p.StartSeconds >= edit.EndSeconds - 0.02, new SpeechToTextCheck.HeardWord(string.Empty, double.MaxValue, double.MaxValue));
        edit = edit with { SlotEndSeconds = Math.Clamp(next.StartSeconds, edit.EndSeconds, edit.EndSeconds + MaxRunOnSeconds) };
        if (sentenceIndex < 0)
        {
            return edit with
            {
                ReferenceStartSeconds = edit.StartSeconds,
                ReferenceEndSeconds = edit.EndSeconds,
                ReferenceKey = GetKey(edit.StartSeconds, edit.EndSeconds),
            };
        }

        var (first, last) = (sentenceIndex, sentenceIndex);
        double Start() => words[sentences[first].First].StartSeconds;
        double End() => words[sentences[last].Last].EndSeconds;

        // Only sentences right before or after: further away it may well be somebody else speaking.
        while (End() - Start() < PreferredReferenceSeconds)
        {
            if (last + 1 < sentences.Count &&
                words[sentences[last + 1].First].StartSeconds - End() <= MaxReferenceGapSeconds &&
                words[sentences[last + 1].Last].EndSeconds - Start() <= MaxReferenceSeconds)
            {
                last++;
            }
            else if (first > 0 &&
                     Start() - words[sentences[first - 1].Last].EndSeconds <= MaxReferenceGapSeconds &&
                     End() - words[sentences[first - 1].First].StartSeconds <= MaxReferenceSeconds)
            {
                first--;
            }
            else
            {
                break;
            }
        }

        return edit with
        {
            ReferenceStartSeconds = Start(),
            ReferenceEndSeconds = End(),
            ReferenceKey = GetKey(Start(), End()),
            ReferenceText = string.Join(' ', words.Skip(sentences[first].First).Take(sentences[last].Last - sentences[first].First + 1).Select(p => p.Word)),
        };
    }

    private static string GetKey(double startSeconds, double endSeconds) =>
        string.Create(CultureInfo.InvariantCulture, $"{startSeconds:0.000}-{endSeconds:0.000}");
}
