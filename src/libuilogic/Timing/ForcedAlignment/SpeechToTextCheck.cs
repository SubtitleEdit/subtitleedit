using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

/// <summary>
/// Checks the forced aligner's answers against an independent transcription of the audio.
///
/// A forced aligner places exactly the words it is given, so where the text is not what is
/// said it places them confidently in the wrong spot - and nothing in its own output shows
/// it. Speech-to-text is not told the text: it reports what it heard, and when. Matching the
/// subtitle's words to the heard words gives two things per line: how much of the line was
/// actually heard (text that differs from the speech shows up as a low share), and - when
/// the line's first words were heard - where the line really starts. That settles moves the
/// aligner and the neighbourhood check could not: a large move is confirmed when the speech
/// starts where the aligner put the line, and disputed when it starts where the line was.
///
/// Word times from speech-to-text are coarser than the aligner's. They can also recover a
/// clipped start when a strong first-word match disagrees with the calibrated timing.
/// </summary>
public static class SpeechToTextCheck
{
    public readonly record struct HeardWord(string Word, double StartSeconds, double EndSeconds);

    /// <param name="Words">Words in the line's spoken text.</param>
    /// <param name="Heard">How many of them were matched to heard words.</param>
    /// <param name="AnchorSeconds">
    /// Where one of the line's first words was heard, when one was - see <see cref="AnchorFraction"/>.
    /// </param>
    /// <param name="AnchorFraction">
    /// How far into the line that word is, as a share of its characters: 0 for the first word.
    /// </param>
    public sealed record LineEvidence(int Words, int Heard, double? AnchorSeconds, double AnchorFraction = 0)
    {
        /// <summary>
        /// Where the line's last word was heard to end, when it was - and heard right after the
        /// word before it, so it is this line's and not a copy from elsewhere.
        /// </summary>
        public double? LastWordEndSeconds { get; init; }

        public double HeardRatio => Words == 0 ? 0 : Heard / (double)Words;
    }

    /// <summary>How far a heard word may be from where a position puts it and still count as agreeing.</summary>
    internal const double AgreeSeconds = 0.25;

    /// <summary>The other position has to be at least this much further from the heard word to lose.</summary>
    internal const double MarginSeconds = 0.3;

    /// <summary>Below this share of heard words a line's match is too thin to referee anything.</summary>
    internal const double MinHeardRatio = 0.5;

    /// <summary>A retimed line is only disputed when the aligner moved it at least this far from where it was heard.</summary>
    internal const double DisputeSeconds = 0.4;

    /// <summary>A start is only pulled earlier to its heard first word when it is at least this late...</summary>
    private const double MinLateStartSeconds = 0.24;

    /// <summary>...and at most this late; further off, the match is more likely wrong than the start.</summary>
    private const double MaxLateStartSeconds = 0.45;

    /// <summary>Share of a line's words that must be heard before its heard first word may set its start.</summary>
    private const double MinStartHeardRatio = 0.75;

    /// <summary>A line is swept (see <see cref="SpeechStartRefiner"/>) when the aligner and the heard first word are at most this far apart.</summary>
    internal const double MaxSweepSeconds = 0.5;

    /// <summary>A swept start is only used when it moves the start at least this far - less is noise.</summary>
    internal const double MinSweptShiftSeconds = 0.03;

    /// <summary>The fewest re-timed lines whose heard first word gives the bias - few, so a short clip has one too.</summary>
    private const int MinBiasLines = 3;

    /// <summary>A line whose start the sweep of <see cref="SpeechStartRefiner"/> measures.</summary>
    /// <param name="HeardSeconds">Where the full pass heard the first word, before the bias is taken off.</param>
    /// <param name="Bias">How much earlier or later speech-to-text puts a word than the aligner.</param>
    public sealed record StartCandidate(int Index, double HeardSeconds, double Bias);

    /// <summary>Only one of a line's first few words can anchor it; further in, its place in the line is too much of a guess.</summary>
    private const int MaxAnchorPosition = 2;

    /// <summary>
    /// Matches every line's words to the heard words. Each heard word is used at most once and
    /// the matches keep the order of both texts, so a word cannot be borrowed from the line
    /// before or after. A subtitle word is only looked for within <paramref name="searchSeconds"/>
    /// of where the subtitle says it is. Returns null for lines with nothing spoken.
    /// </summary>
    public static LineEvidence?[] Match(IReadOnlyList<SubtitleRetimer.Line> lines, IReadOnlyList<HeardWord> heardWords, double searchSeconds)
    {
        var evidence = new LineEvidence?[lines.Count];

        var heard = heardWords
            .Select(w => (Word: Normalize(w.Word), w.StartSeconds, w.EndSeconds))
            .Where(w => w.Word.Length > 0)
            .OrderBy(w => w.StartSeconds)
            .ToList();
        var heardStarts = heard.Select(w => w.StartSeconds).ToArray();

        // Every spoken word of the subtitle, with where the subtitle puts it: spread over the
        // line by length, which is near enough for a search window of a few seconds.
        var tokens = new List<(string Word, int Line, int Position)>();
        var tokenTimes = new List<double>();
        var tokenFractions = new List<double>();
        var wordCounts = new int[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            var words = SubtitleRetimer.GetSpokenText(lines[i].Text)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(Normalize)
                .Where(w => w.Length > 0)
                .ToList();
            wordCounts[i] = words.Count;
            if (words.Count == 0)
            {
                continue;
            }

            var totalChars = words.Sum(w => w.Length + 1);
            var duration = Math.Max(0, lines[i].EndSeconds - lines[i].StartSeconds);
            var chars = 0;
            for (var k = 0; k < words.Count; k++)
            {
                tokens.Add((words[k], i, k));
                tokenFractions.Add(chars / (double)totalChars);
                tokenTimes.Add(lines[i].StartSeconds + (duration * tokenFractions[^1]));
                chars += words[k].Length + 1;
            }
        }

        // Candidate pairs, ordered by token and - for one token - by heard index descending, so
        // a strictly increasing chain can never take two heard words for the same token.
        var candidates = new List<(int Token, int Heard, double Weight)>();
        for (var t = 0; t < tokens.Count; t++)
        {
            var from = LowerBound(heardStarts, tokenTimes[t] - searchSeconds);
            var to = LowerBound(heardStarts, tokenTimes[t] + searchSeconds);
            for (var h = to - 1; h >= from; h--)
            {
                if (IsSameWord(tokens[t].Word, heard[h].Word))
                {
                    // Long words say more than short ones; of two equal words the nearer wins.
                    var weight = Math.Min(tokens[t].Word.Length, 5) - (0.01 * Math.Abs(heardStarts[h] - tokenTimes[t]));
                    candidates.Add((t, h, weight));
                }
            }
        }

        var matchedHeard = new int[tokens.Count];
        Array.Fill(matchedHeard, -1);
        foreach (var (token, h) in HeaviestIncreasingChain(candidates, heard.Count))
        {
            matchedHeard[token] = h;
        }

        var heardCounts = new int[lines.Count];
        var lastWordEnds = new double?[lines.Count];
        var anchorToken = new int[lines.Count];
        Array.Fill(anchorToken, -1);
        for (var t = 0; t < tokens.Count; t++)
        {
            var line = tokens[t].Line;
            if (matchedHeard[t] < 0)
            {
                continue;
            }

            heardCounts[line]++;
            if (tokens[t].Position == wordCounts[line] - 1 && IsEnd(t, wordCounts[line], tokens, matchedHeard))
            {
                lastWordEnds[line] = heard[matchedHeard[t]].EndSeconds;
            }

            if (anchorToken[line] < 0 && tokens[t].Position <= MaxAnchorPosition && IsAnchor(t, wordCounts[line], tokens, matchedHeard))
            {
                anchorToken[line] = t;
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (wordCounts[i] == 0)
            {
                continue;
            }

            var t = anchorToken[i];
            evidence[i] = (t < 0
                ? new LineEvidence(wordCounts[i], heardCounts[i], null)
                : new LineEvidence(wordCounts[i], heardCounts[i], heard[matchedHeard[t]].StartSeconds, tokenFractions[t]))
                with { LastWordEndSeconds = lastWordEnds[i] };
        }

        return evidence;
    }

    /// <summary>
    /// A heard word only marks where its line is when it is not a lone match: a short word like
    /// "I" or "you" can match a copy of itself in speech that is not this line's. So the line's
    /// next word must have been heard right after it - or, for a one-word line, the word must
    /// be long enough to be its own evidence.
    /// </summary>
    private static bool IsAnchor(int t, int wordCount, List<(string Word, int Line, int Position)> tokens, int[] matchedHeard)
    {
        if (wordCount == 1)
        {
            return tokens[t].Word.Length >= 3;
        }

        if (tokens[t].Position + 1 >= wordCount)
        {
            return false;
        }

        var next = matchedHeard[t + 1];
        return next > matchedHeard[t] && next - matchedHeard[t] <= 2;
    }

    /// <summary>The mirror of <see cref="IsAnchor"/> for a line's last word: the word before it must have been heard just before it.</summary>
    private static bool IsEnd(int t, int wordCount, List<(string Word, int Line, int Position)> tokens, int[] matchedHeard)
    {
        if (wordCount == 1)
        {
            return tokens[t].Word.Length >= 3;
        }

        var previous = matchedHeard[t - 1];
        return previous >= 0 && previous < matchedHeard[t] && matchedHeard[t] - previous <= 2;
    }

    /// <summary>
    /// Settles the lines the aligner moved, using what was heard. Runs on the aligner's raw
    /// answers, before they are tidied, so the start compared is the aligner's own.
    /// - A large move the neighbourhood check could not decide is confirmed when the speech
    ///   is heard where the aligner put the line, and disputed when it is heard where the line was.
    /// - A move that was otherwise accepted is disputed when the speech is heard where the line
    ///   was and the aligner took it clearly away from there.
    /// - A strong first-word match can recover a late start when the timestamp bias is known -
    ///   but not one the audio level placed: that is more precise than a heard word's time.
    ///   With <paramref name="startCandidates"/>, lines whose start the aligner and the heard
    ///   word disagree on - either way - are only collected there, for <see cref="SpeechStartRefiner"/>.
    /// </summary>
    public static void Apply(
        IReadOnlyList<SubtitleRetimer.Line> lines,
        SubtitleRetimer.LineResult[] results,
        IReadOnlyList<LineEvidence?> evidence,
        SubtitleRetimer.Options? options = null,
        List<StartCandidate>? startCandidates = null)
    {
        options ??= new SubtitleRetimer.Options();
        var count = Math.Min(results.Length, evidence.Count);
        var bias = MeasureBias(results, evidence, count);

        for (var i = 0; i < count; i++)
        {
            var e = evidence[i];
            if (e == null)
            {
                continue;
            }

            results[i] = results[i] with { HeardRatio = e.HeardRatio, HeardEndSeconds = e.LastWordEndSeconds };
            if (!options.AdjustStart || e.AnchorSeconds is not { } anchor || e.HeardRatio < MinHeardRatio)
            {
                continue;
            }

            var status = results[i].Status;

            // The aligner gave up on the line (its text not where it said), but its first word is
            // heard near the line's own start: the sweep can still measure the start.
            if (status == SubtitleRetimer.LineStatus.ShiftTooLarge && startCandidates != null &&
                e.AnchorFraction == 0 && e.HeardRatio >= MinStartHeardRatio &&
                Math.Abs(anchor - lines[i].StartSeconds) <= options.MaxShiftSeconds)
            {
                startCandidates.Add(new StartCandidate(i, anchor, 0));
                continue;
            }

            if (status is not (SubtitleRetimer.LineStatus.Retimed
                or SubtitleRetimer.LineStatus.MovedWithNeighbours
                or SubtitleRetimer.LineStatus.LargeMoveUnconfirmed))
            {
                continue;
            }

            var heardAt = anchor - (bias ?? 0);
            var toNew = Math.Abs(ExpectedAt(results[i].StartSeconds, results[i].EndSeconds, e.AnchorFraction) - heardAt);
            var toOld = Math.Abs(ExpectedAt(lines[i].StartSeconds, lines[i].EndSeconds, e.AnchorFraction) - heardAt);

            // Moved with its neighbours, but heard where the aligner wanted it on its own: the
            // aligner was right and the neighbourhood rule overruled it.
            if (results[i].AlignerOwn is { } own)
            {
                var toOwn = Math.Abs(ExpectedAt(own.StartSeconds, own.EndSeconds, e.AnchorFraction) - heardAt);
                if (toOwn <= AgreeSeconds && toOwn + MarginSeconds <= Math.Min(toNew, toOld))
                {
                    results[i] = results[i] with
                    {
                        StartSeconds = own.StartSeconds,
                        EndSeconds = own.EndSeconds,
                        Status = SubtitleRetimer.LineStatus.ConfirmedBySpeech,
                    };
                    continue;
                }

                if (toNew <= AgreeSeconds && toNew + MarginSeconds <= Math.Min(toOwn, toOld))
                {
                    // Hearing the cue at the neighbour estimate makes that move safe to apply.
                    results[i] = results[i] with { AlignerOwn = null };
                    continue;
                }
            }

            // Moved with its neighbours, yet clearly heard somewhere else - neither where the
            // neighbours took it nor where the aligner put it: the line is moved to where it is
            // heard. Only on strong evidence: most of the line heard, its first word anchored by
            // the next, and the timing bias known.
            if (status == SubtitleRetimer.LineStatus.MovedWithNeighbours &&
                TryPlaceWhereHeard(lines[i], results[i], e, heardAt, bias, toNew, toOld, options, out var placed))
            {
                results[i] = placed;
                if (startCandidates != null)
                {
                    startCandidates.Add(new StartCandidate(i, anchor, bias ?? 0));
                }

                continue;
            }

            if (status == SubtitleRetimer.LineStatus.LargeMoveUnconfirmed)
            {
                if (toNew <= AgreeSeconds && toNew + MarginSeconds <= toOld)
                {
                    results[i] = results[i] with { Status = SubtitleRetimer.LineStatus.ConfirmedBySpeech };
                }
                else if (toOld <= AgreeSeconds && toOld + MarginSeconds <= toNew)
                {
                    results[i] = results[i] with { Status = SubtitleRetimer.LineStatus.DisputedBySpeech };
                }
            }
            else if (toOld <= AgreeSeconds && toNew >= DisputeSeconds && toOld + MarginSeconds <= toNew)
            {
                results[i] = results[i] with { Status = SubtitleRetimer.LineStatus.DisputedBySpeech };
            }
            else if (status == SubtitleRetimer.LineStatus.Retimed && !results[i].StartFromAudioLevel &&
                     e.AnchorFraction == 0 && e.HeardRatio >= MinStartHeardRatio)
            {
                if (startCandidates != null)
                {
                    // The sweep measures the start itself; the heard time only says where to look.
                    // Every such line is swept: whether the aligner and the heard word "agree"
                    // depends on the bias, and with few lines that is mostly their own errors -
                    // on a short clip it made a 0.15 s late "Yeah" look right.
                    if (Math.Abs(results[i].StartSeconds - heardAt) <= MaxSweepSeconds)
                    {
                        startCandidates.Add(new StartCandidate(i, anchor, bias ?? 0));
                    }
                }
                else if (bias.HasValue && e.Words > 1 &&
                         IsStartMoveAllowed(lines[i], results[i], heardAt, options, swept: false))
                {
                    // One coarse word time only ever recovers a clipped start, never cuts one.
                    // Keep the reading time and any extension for the last word that was already measured.
                    results[i] = results[i] with { StartSeconds = heardAt };
                }
            }
        }
    }

    /// <summary>
    /// Whether a line's start may be set to <paramref name="newStart"/>: within the max shift of
    /// the line's own start and well before its end. A swept start is measured in the audio, so
    /// it may move either way; one coarse heard word time (<paramref name="swept"/> false) only
    /// ever recovers a clearly clipped start.
    /// </summary>
    internal static bool IsStartMoveAllowed(SubtitleRetimer.Line line, SubtitleRetimer.LineResult result, double newStart, SubtitleRetimer.Options options, bool swept)
    {
        var late = result.StartSeconds - newStart;
        var offEnough = swept
            ? Math.Abs(late) >= MinSweptShiftSeconds && Math.Abs(late) <= MaxSweepSeconds
            : late >= MinLateStartSeconds && late <= MaxLateStartSeconds;
        return offEnough &&
               newStart >= 0 &&
               newStart < result.EndSeconds - 0.1 &&
               Math.Abs(newStart - line.StartSeconds) <= options.MaxShiftSeconds;
    }

    /// <summary>
    /// A line moved with its neighbours that speech-to-text heard start clearly away from both
    /// that position and where it came in is placed where it was heard: the start on the heard
    /// first word, the end on the heard last word when that was heard too (else the line keeps
    /// its length). Within the max shift of where the line came in, like any other move.
    /// </summary>
    internal static bool TryPlaceWhereHeard(
        SubtitleRetimer.Line line,
        SubtitleRetimer.LineResult result,
        LineEvidence evidence,
        double heardAt,
        double? bias,
        double toNew,
        double toOld,
        SubtitleRetimer.Options options,
        out SubtitleRetimer.LineResult placed)
    {
        placed = result;
        if (bias == null ||
            evidence.AnchorFraction != 0 ||
            evidence.HeardRatio < MinStartHeardRatio ||
            toNew < DisputeSeconds ||
            toOld < DisputeSeconds ||
            heardAt < 0 ||
            Math.Abs(heardAt - line.StartSeconds) > options.MaxShiftSeconds)
        {
            return false;
        }

        var end = result.EndSeconds;
        if (options.AdjustEnd)
        {
            end = evidence.LastWordEndSeconds is { } heardEnd && heardEnd - bias.Value > heardAt + 0.1
                ? heardEnd - bias.Value + SubtitleRetimer.EndTailSeconds
                : heardAt + (result.EndSeconds - result.StartSeconds);
        }

        if (heardAt >= end - 0.1)
        {
            return false;
        }

        placed = result with
        {
            StartSeconds = heardAt,
            EndSeconds = end,
            Status = SubtitleRetimer.LineStatus.PlacedBySpeech,
        };
        return true;
    }

    /// <summary>Where a line with these times would have its anchor word.</summary>
    private static double ExpectedAt(double start, double end, double fraction)
        => start + (Math.Max(0, end - start) * fraction);

    /// <summary>
    /// How much earlier or later speech-to-text puts a word than the aligner does. The two mark
    /// a word's start differently - Parakeet's run about 0.2 s early against a CTC aligner's -
    /// and that would eat most of <see cref="AgreeSeconds"/>. The lines the aligner re-timed
    /// without any doubt give the offset; with too few of them, it cannot be measured.
    /// </summary>
    private static double? MeasureBias(SubtitleRetimer.LineResult[] results, IReadOnlyList<LineEvidence?> evidence, int count)
    {
        var offsets = new List<double>();
        for (var i = 0; i < count; i++)
        {
            if (results[i].Status == SubtitleRetimer.LineStatus.Retimed &&
                evidence[i] is { AnchorSeconds: { } anchor, AnchorFraction: 0 } e &&
                e.HeardRatio >= MinHeardRatio)
            {
                offsets.Add(anchor - results[i].StartSeconds);
            }
        }

        if (offsets.Count < MinBiasLines)
        {
            return null;
        }

        offsets.Sort();
        var middle = offsets.Count / 2;
        var median = offsets.Count % 2 == 1 ? offsets[middle] : (offsets[middle - 1] + offsets[middle]) / 2.0;

        // Only a word-marking difference, never a sync error of the subtitle - that is what the
        // aligner is there to measure.
        return Math.Clamp(median, -0.3, 0.3);
    }

    /// <summary>
    /// The chain of candidates with the greatest total weight whose token and heard indexes
    /// both strictly increase - a weighted longest increasing subsequence, via a Fenwick tree
    /// of prefix maxima over the heard index.
    /// </summary>
    internal static List<(int Token, int Heard)> HeaviestIncreasingChain(List<(int Token, int Heard, double Weight)> candidates, int heardCount)
    {
        var result = new List<(int Token, int Heard)>();
        if (candidates.Count == 0)
        {
            return result;
        }

        var treeValue = new double[heardCount + 1];
        var treeIndex = new int[heardCount + 1];
        Array.Fill(treeIndex, -1);
        var best = new double[candidates.Count];
        var previous = new int[candidates.Count];

        // Candidates of one token must not chain onto each other; they are all read before any
        // of them is written, which the descending heard order within a token already ensures.
        for (var k = 0; k < candidates.Count; k++)
        {
            var (_, h, weight) = candidates[k];
            var (priorValue, priorIndex) = PrefixMax(treeValue, treeIndex, h); // heard indexes < h
            best[k] = priorValue + weight;
            previous[k] = priorIndex;
            Update(treeValue, treeIndex, h + 1, best[k], k);
        }

        var end = 0;
        for (var k = 1; k < candidates.Count; k++)
        {
            if (best[k] > best[end])
            {
                end = k;
            }
        }

        for (var k = end; k >= 0; k = previous[k])
        {
            result.Add((candidates[k].Token, candidates[k].Heard));
        }

        result.Reverse();
        return result;
    }

    private static (double Value, int Index) PrefixMax(double[] treeValue, int[] treeIndex, int count)
    {
        var value = 0.0;
        var index = -1;
        for (var i = count; i > 0; i -= i & -i)
        {
            if (treeIndex[i] >= 0 && treeValue[i] > value)
            {
                value = treeValue[i];
                index = treeIndex[i];
            }
        }

        return (value, index);
    }

    private static void Update(double[] treeValue, int[] treeIndex, int position, double value, int index)
    {
        for (var i = position; i < treeValue.Length; i += i & -i)
        {
            if (treeIndex[i] < 0 || value > treeValue[i])
            {
                treeValue[i] = value;
                treeIndex[i] = index;
            }
        }
    }

    private static int LowerBound(double[] sorted, double value)
    {
        var lo = 0;
        var hi = sorted.Length;
        while (lo < hi)
        {
            var mid = lo + ((hi - lo) / 2);
            if (sorted[mid] < value)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>Lower case letters and digits only, so "Don't," and "don't" are the same word.</summary>
    internal static string Normalize(string word)
    {
        var sb = new StringBuilder(word.Length);
        foreach (var c in word)
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Equal, or - for words long enough that one wrong letter still leaves them recognisable -
    /// one edit apart per five letters ("colour"/"color", "gonna"/"gona").
    /// </summary>
    private static bool IsSameWord(string a, string b)
    {
        if (a == b)
        {
            return true;
        }

        var longest = Math.Max(a.Length, b.Length);
        if (Math.Min(a.Length, b.Length) < 4 || Math.Abs(a.Length - b.Length) > longest / 5)
        {
            return false;
        }

        return LevenshteinDistance(a, b) <= longest / 5;
    }

    private static int LevenshteinDistance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
