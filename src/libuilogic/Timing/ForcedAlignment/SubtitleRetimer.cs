using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

/// <summary>
/// Tightens the time codes of a subtitle that is already roughly in sync, by running a
/// forced aligner over small batches of lines cut out round where they currently sit.
///
/// Unlike a script-to-audio aligner, which has to find the script in the audio, this
/// starts from times that are nearly right. That allows short windows (so length is not
/// a limit, and neither is memory) and lets every result be checked against the time it
/// replaces: a line that would move further than the allowed shift keeps its old time.
///
/// A forced aligner only measures a boundary that has a spoken word on both sides of it.
/// The first cue of a window soaks up whatever speech precedes it and the last cue runs
/// on to the window edge, so a batch that was cut out of continuous dialogue is fed with
/// its neighbouring lines as sentinels - aligned, then thrown away - which turns the
/// batch's own first start and last end into measured, interior boundaries.
/// </summary>
public sealed partial class SubtitleRetimer
{
    public sealed class Options
    {
        /// <summary>Lines re-timed per aligner run, sentinels not counted.</summary>
        public int BatchLines { get; init; } = 8;

        /// <summary>A batch is closed early once it spans this much audio.</summary>
        public double MaxBatchSeconds { get; init; } = 45.0;

        /// <summary>
        /// A gap between lines longer than this ends the batch: the silence is a natural
        /// cut, and padding out into it cannot pick up a neighbour's speech.
        /// </summary>
        public double BreakGapSeconds { get; init; } = 4.0;

        /// <summary>The furthest a start or end may move; further is treated as a misfit.</summary>
        public double MaxShiftSeconds { get; init; } = 0.5;

        /// <summary>Audio kept beyond a sentinel, so a slightly early or late sentinel is not clipped.</summary>
        public double SentinelPaddingSeconds { get; init; } = 1.0;

        /// <summary>
        /// When this many batches in a row fail because the engine itself failed, before any
        /// batch has worked, the run stops: an engine that crashes on every window would
        /// otherwise be started for the whole file before the error is shown. 0 never stops.
        /// </summary>
        public int StopAfterEngineFailures { get; init; } = 3;

        /// <summary>
        /// Aligner runs going at the same time. Each batch only sets its own lines, so the result
        /// is the same. A batch that runs out of memory alongside others is run
        /// once more alone and subsequent batches run serially. Both the audio source
        /// and the alignment runner must support concurrent calls when this is above 1.
        /// </summary>
        public int ParallelBatches { get; init; } = 1;

        /// <summary>Return the completed prefix for interactive review when cancelled.</summary>
        public bool KeepCompletedBatches { get; init; }

        public bool AdjustStart { get; init; } = true;
        public bool AdjustEnd { get; init; } = true;

        /// <summary>Shortest duration a re-timed line is left with, room permitting.</summary>
        public double MinDurationSeconds { get; init; } = 1.0;

        /// <summary>
        /// A re-timed line is never held up longer than this by the reading-speed rules - it
        /// may still be longer when the speech itself is. 0 means no limit.
        /// </summary>
        public double MaxDurationSeconds { get; init; }

        /// <summary>
        /// Fastest reading speed allowed. Unlike <see cref="ReadingCharsPerSecond"/> this may
        /// hold a line for longer than it used to be shown, room permitting. 0 turns it off.
        /// </summary>
        public double MaxCharsPerSecond { get; init; }

        /// <summary>
        /// Comfortable reading speed. Speech is often over before a line has been read, so a
        /// line is held for this long - though never past where it used to end. 0 turns it off.
        /// </summary>
        public double ReadingCharsPerSecond { get; init; } = 0;

        public double MinGapSeconds { get; init; } = 0.0;

        /// <summary>
        /// How far a line may move on its own. A subtitle that is out of sync is out of sync by
        /// much the same amount from one line to the next, so <see cref="MaxShiftSeconds"/> is
        /// really an allowance for that shared offset. A line that goes further than this from
        /// where its neighbours went has usually been pulled off by speech that is not in its
        /// text, and is moved along with the neighbours instead.
        /// </summary>
        public double MaxOwnShiftSeconds { get; init; } = 0.5;

        /// <summary>Lines looked at on each side when working out where the neighbours went.</summary>
        public int NeighbourLines { get; init; } = 4;

        /// <summary>Neighbours further away than this say nothing about the offset here.</summary>
        public double NeighbourSeconds { get; init; } = 45.0;

        /// <summary>The neighbours only count as agreeing when their shifts lie this close together.</summary>
        public double NeighbourSpreadSeconds { get; init; } = 0.25;

        /// <summary>
        /// Moves each start the aligner gave to where the sound of the speech rises out of the
        /// quiet before it (see <see cref="SpeechOnset"/>) - far more precise than the aligner's
        /// frame grid, and than wav2vec2's starts, which tend to come late. A start the aligner
        /// put in the quiet before the speech is moved later, to where sustained sound begins.
        /// </summary>
        public bool RefineStartsWithAudioLevel { get; init; } = true;
    }

    public enum LineStatus
    {
        /// <summary>Re-timed by the aligner.</summary>
        Retimed,

        /// <summary>
        /// The aligner's own answer stood apart from an otherwise consistent neighbourhood, so
        /// the line was moved by the same amount as the lines round it.
        /// </summary>
        MovedWithNeighbours,

        /// <summary>
        /// The aligner wants to move this line differently from the lines round it.
        /// That is either a line that really was mistimed or speech that is not in its text -
        /// the times are the aligner's, but it is for the user to confirm them.
        /// </summary>
        LargeMoveUnconfirmed,

        /// <summary>Aligned, but already where the aligner puts it.</summary>
        Unchanged,

        /// <summary>Nothing spoken to align (blank, music symbols, sound descriptions).</summary>
        NoSpeech,

        /// <summary>The aligner wanted to move it further than allowed, so it was left alone.</summary>
        ShiftTooLarge,

        /// <summary>The aligner failed on this line's batch.</summary>
        Failed,

        /// <summary>
        /// A large move the neighbourhood could not vouch for, confirmed by speech-to-text
        /// hearing the line start where the aligner put it.
        /// </summary>
        ConfirmedBySpeech,

        /// <summary>
        /// Speech-to-text heard the line start where it already was, not where the aligner
        /// moved it. The aligner's times are offered, unticked, for the user to check.
        /// </summary>
        DisputedBySpeech,

        /// <summary>
        /// Moved with its neighbours, but speech-to-text clearly heard the line start somewhere
        /// else - neither where the neighbours took it nor where the aligner put it - so it was
        /// moved to where it was heard.
        /// </summary>
        PlacedBySpeech,

        /// <summary>
        /// The subtitle was out of sync by more than the max shift, so it was synced first
        /// (see <see cref="RoughSync"/>), and the aligner left this line where the sync put it.
        /// </summary>
        MovedWithSync,

        /// <summary>Moved or resized by the user in the waveform.</summary>
        AdjustedByHand,
    }

    public readonly record struct Line(string Text, double StartSeconds, double EndSeconds);

    public sealed record LineResult(double StartSeconds, double EndSeconds, LineStatus Status)
    {
        /// <summary>Share of the line's words speech-to-text heard; null when it was not run.</summary>
        public double? HeardRatio { get; init; }

        /// <summary>Where speech-to-text heard the line's last word end; null when it did not.</summary>
        public double? HeardEndSeconds { get; init; }

        /// <summary>
        /// For a line moved with its neighbours: where the aligner itself put it, which
        /// speech-to-text may yet show to be right.
        /// </summary>
        public (double StartSeconds, double EndSeconds)? AlignerOwn { get; init; }

        /// <summary>
        /// Where the line stays when this move is not taken; null for where it came in. Set once
        /// the whole subtitle was synced first - a line that is not re-timed still keeps the sync.
        /// </summary>
        public (double StartSeconds, double EndSeconds)? Fallback { get; init; }

        /// <summary>
        /// The start was placed by the audio level (see <see cref="SpeechOnset"/>), which is more
        /// precise than speech-to-text's word times - so those do not move it again.
        /// </summary>
        public bool StartFromAudioLevel { get; init; }
    }

    public sealed record Progress(int BatchIndex, int BatchCount, double Percent);

    /// <summary>One aligner run: <c>First..Last</c> index the alignable lines, sentinels excluded.</summary>
    internal sealed record Batch(int First, int Last, bool LeadingSentinel, bool TrailingSentinel);

    /// <summary>How long a word goes on sounding after a CTC aligner has placed its end.</summary>
    internal const double EndTailSeconds = 0.2;

    /// <summary>
    /// The furthest an end is held on for speech that goes on. A CTC aligner stretches a line's
    /// last word over the silence after it, so this is more about the next line than the speech;
    /// further than this, it is more likely speech the line does not have.
    /// </summary>
    internal const double MaxEndExtensionSeconds = 2.0;

    private readonly IForcedAlignmentRunner _runner;
    private readonly IForcedAlignmentAudioSource _audio;
    private readonly Options _options;

    public SubtitleRetimer(IForcedAlignmentRunner runner, IForcedAlignmentAudioSource audio, Options? options = null)
    {
        _runner = runner;
        _audio = audio;
        _options = options ?? new Options();
    }

    /// <summary>
    /// Returns one result per input line, in input order. Lines must be sorted by start time.
    /// Throws <see cref="ForcedAlignerException"/> only when every batch failed - a single bad
    /// batch just leaves its lines as they were.
    /// </summary>
    /// <param name="heardWords">
    /// A word-level transcription of the same audio, when there is one: the aligner's moves are
    /// then checked against it (see <see cref="SpeechToTextCheck"/>).
    /// </param>
    /// <param name="startRefiner">
    /// With heard words: how to transcribe clips, so starts the aligner and speech-to-text
    /// disagree on are measured by moving a cut in the audio (see <see cref="SpeechStartRefiner"/>).
    /// </param>
    /// <param name="speechRestarts">VAD onsets after at least one second of silence, on the same audio timeline.</param>
    public async Task<IReadOnlyList<LineResult>> RetimeAsync(
        IReadOnlyList<Line> lines,
        IProgress<Progress>? progress = null,
        CancellationToken cancellationToken = default,
        IReadOnlyList<SpeechToTextCheck.HeardWord>? heardWords = null,
        SpeechStartRefiner.Context? startRefiner = null,
        IReadOnlyList<double>? speechRestarts = null)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var results = lines
            .Select(l => new LineResult(l.StartSeconds, l.EndSeconds, LineStatus.NoSpeech))
            .ToArray();

        var spoken = lines.Select(l => GetSpokenText(l.Text)).ToList();
        var alignable = new List<int>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (spoken[i].Length > 0 && lines[i].EndSeconds > lines[i].StartSeconds)
            {
                alignable.Add(i);
            }
        }

        if (alignable.Count == 0 || _audio.TotalSeconds <= 0)
        {
            return results;
        }

        var batches = PlanBatches(alignable.Select(i => lines[i]).ToList(), _options);
        Exception? lastError = null;
        var failedBatches = 0;
        var succeededBatches = 0;
        var engineFailuresInRow = 0;

        await using var ahead = _options.ParallelBatches > 1 ? new BatchesAhead(
            _options.ParallelBatches,
            batches.Count,
            (index, token) => RetimeBatchAsync(batches[index], lines, spoken, alignable, results, token),
            cancellationToken) : null;
        for (var b = 0; b < batches.Count; b++)
        {
            var batch = batches[b];

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                // The first batch runs alone: an engine that does not work at all shows there.
                if (ahead == null || succeededBatches == 0)
                {
                    await RetimeBatchAsync(batch, lines, spoken, alignable, results, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await ahead.RunAsync(b).ConfigureAwait(false);
                }

                succeededBatches++;
                engineFailuresInRow = 0;
            }
            catch (OperationCanceledException) when (_options.KeepCompletedBatches && cancellationToken.IsCancellationRequested && succeededBatches > 0)
            {
                // Workers ahead may still be writing later rows. Only copy batches already
                // consumed in order, and leave the shared array with those workers.
                var count = alignable[batches[b - 1].Last] + 1;
                return await FinishAsync(lines.Take(count).ToArray(), results[..count], spoken.Take(count).ToList(),
                    heardWords, null, null, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                lastError = exception;
                failedBatches++;
                for (var k = batch.First; k <= batch.Last; k++)
                {
                    var index = alignable[k];
                    results[index] = new LineResult(lines[index].StartSeconds, lines[index].EndSeconds, LineStatus.Failed);
                }

                engineFailuresInRow = exception is ForcedAlignerException { ExitCode: not null } ? engineFailuresInRow + 1 : 0;
                if (succeededBatches == 0 &&
                    _options.StopAfterEngineFailures > 0 &&
                    engineFailuresInRow >= _options.StopAfterEngineFailures)
                {
                    throw;
                }
            }

            progress?.Report(new Progress(b + 1, batches.Count, (b + 1) / (double)batches.Count * 100.0));
        }

        if (failedBatches == batches.Count && lastError != null)
        {
            throw lastError as ForcedAlignerException
                  ?? new ForcedAlignerException(lastError.Message, lastError.ToString());
        }

        return await FinishAsync(lines, results, spoken, heardWords, startRefiner, speechRestarts, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<LineResult>> FinishAsync(IReadOnlyList<Line> lines, LineResult[] results,
        List<string> spoken, IReadOnlyList<SpeechToTextCheck.HeardWord>? heardWords,
        SpeechStartRefiner.Context? startRefiner, IReadOnlyList<double>? speechRestarts, CancellationToken cancellationToken)
    {
        FollowNeighbours(lines, results, _options);
        SpeechToTextCheck.LineEvidence?[]? evidence = null;
        if (heardWords != null)
        {
            // Words are looked for as far away as a line may move, plus room for a word's place
            // in a long line being guessed from its length.
            evidence = SpeechToTextCheck.Match(lines, heardWords, _options.MaxShiftSeconds + 3.0);
            var startCandidates = startRefiner != null ? new List<SpeechToTextCheck.StartCandidate>() : null;
            SpeechToTextCheck.Apply(lines, results, evidence, _options, startCandidates);
            if (startCandidates != null)
            {
                try
                {
                    await SpeechStartRefiner
                        .ApplyAsync(lines, results, startCandidates, startRefiner!, _options, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (_options.KeepCompletedBatches && cancellationToken.IsCancellationRequested)
                {
                    // Keep the placements already measured.
                }
            }
        }

        RequireSpeechForNeighbourOverride(results);
        Tidy(lines, results, _options, _audio.TotalSeconds);
        if (_options.AdjustStart && evidence != null && speechRestarts is { Count: > 0 })
        {
            try
            {
                await ConfirmLateStartsAsync(lines, spoken, results, evidence, speechRestarts, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_options.KeepCompletedBatches && cancellationToken.IsCancellationRequested)
            {
                // Keep the placements already measured.
            }
        }

        return results;
    }

    /// <summary>
    /// Runs batches in order for the caller while the next few are already going. Disposing
    /// cancels what is still running and waits for it, so nothing touches the results afterwards.
    /// </summary>
    private sealed class BatchesAhead : IAsyncDisposable
    {
        private readonly int _parallel;
        private readonly int _count;
        private readonly Func<int, CancellationToken, Task> _run;
        private readonly CancellationTokenSource _cancellation;
        private readonly Queue<Task> _running = new();
        private bool _serial;

        public BatchesAhead(int parallel, int count, Func<int, CancellationToken, Task> run, CancellationToken cancellationToken)
        {
            _parallel = parallel;
            _count = count;
            _run = run;
            _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        }

        public async Task RunAsync(int index)
        {
            if (_running.Count == 0 && (_serial || index == _count - 1))
            {
                await _run(index, _cancellation.Token).ConfigureAwait(false);
                return;
            }

            // Extraction and alignment are asynchronous. Queue only disjoint batches.
            while (!_serial && _running.Count < _parallel && index + _running.Count < _count)
            {
                _running.Enqueue(_run(index + _running.Count, _cancellation.Token));
            }

            try
            {
                await _running.Dequeue().ConfigureAwait(false);
            }
            catch (ForcedAlignerException exception) when (exception.IsMemoryFailure)
            {
                // Pending batches can also have failed. Inspect each in order before
                // starting more work, retrying each memory failure at most once.
                _serial = true;
                await SettleAsync().ConfigureAwait(false);
                _cancellation.Token.ThrowIfCancellationRequested();
                await _run(index, _cancellation.Token).ConfigureAwait(false);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _cancellation.CancelAsync().ConfigureAwait(false);
            await SettleAsync().ConfigureAwait(false);
            _cancellation.Dispose();
        }

        /// <summary>Waits for all that is running; how each went is seen when its turn comes.</summary>
        private async Task SettleAsync()
        {
            foreach (var task in _running)
            {
                await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    internal static void RequireSpeechForNeighbourOverride(LineResult[] results)
    {
        for (var i = 0; i < results.Length; i++)
        {
            if (results[i].Status is (LineStatus.MovedWithNeighbours or LineStatus.DisputedBySpeech) &&
                results[i].AlignerOwn is { } own)
            {
                // The aligner and the neighbours disagree. Without independent evidence,
                // keep the aligner's times as an unchecked proposal. Left unticked, a line the
                // neighbours vouch for still takes their offset: its old place is the one time
                // nothing supports, and keeping it would cut into the next, re-timed line.
                var fallback = results[i].Status == LineStatus.MovedWithNeighbours
                    ? (results[i].StartSeconds, results[i].EndSeconds)
                    : results[i].Fallback;
                results[i] = results[i] with
                {
                    StartSeconds = own.StartSeconds,
                    EndSeconds = own.EndSeconds,
                    Status = IsUnconfirmed(results[i].Status) ? results[i].Status : LineStatus.LargeMoveUnconfirmed,
                    AlignerOwn = null,
                    Fallback = fallback,
                };
            }
        }
    }

    private async Task ConfirmLateStartsAsync(
        IReadOnlyList<Line> lines,
        IReadOnlyList<string> spoken,
        LineResult[] results,
        IReadOnlyList<SpeechToTextCheck.LineEvidence?> evidence,
        IReadOnlyList<double> speechRestarts,
        CancellationToken cancellationToken)
    {
        const double onsetTolerance = 0.30;
        const double proposalTolerance = 0.10;
        const double minLag = 0.25;
        const double minHeardRatio = 0.75;
        var retry = new SubtitleRetimer(_runner, _audio, new Options
        {
            MaxShiftSeconds = onsetTolerance,
            AdjustEnd = false,
            RefineStartsWithAudioLevel = _options.RefineStartsWithAudioLevel,
        });

        for (var i = 0; i < results.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var proposal = results[i];
            var line = lines[i];
            if (proposal.Status != LineStatus.LargeMoveUnconfirmed ||
                line.StartSeconds - proposal.StartSeconds < minLag ||
                evidence[i] is not { AnchorSeconds: { } first, LastWordEndSeconds: { } last, AnchorFraction: 0, HeardRatio: >= minHeardRatio })
            {
                continue;
            }

            // Match the speech restart to both the recognized opening word and the original
            // proposal. A VAD boundary can lag the actual first word by a few hundred ms.
            var onset = speechRestarts
                .Where(t => t >= 0 && t < last && line.StartSeconds - t >= minLag &&
                            Math.Abs(t - first) <= 0.5 &&
                            Math.Abs(t - proposal.StartSeconds) <= onsetTolerance + proposalTolerance)
                .DefaultIfEmpty(double.NaN)
                .MinBy(t => Math.Abs(t - first));
            if (double.IsNaN(onset))
            {
                continue;
            }

            var retryLine = new Line(spoken[i], onset, last);
            var measured = new[] { new LineResult(onset, last, LineStatus.Unchanged) };
            try
            {
                await retry.RetimeBatchAsync(new Batch(0, 0, false, false), new[] { retryLine },
                    new[] { spoken[i] }, new[] { 0 }, measured, cancellationToken, requireMeasuredStart: true).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A failed optional retry leaves the original proposal available for review.
                continue;
            }

            var start = measured[0].StartSeconds;
            var shift = start - line.StartSeconds;
            var end = _options.AdjustEnd
                ? Math.Max(line.EndSeconds + shift, start + GetHoldSeconds(line, _options))
                : line.EndSeconds;
            if (measured[0].Status != LineStatus.Retimed ||
                Math.Abs(start - proposal.StartSeconds) > proposalTolerance ||
                shift >= 0 || -shift > _options.MaxShiftSeconds ||
                end <= start || end > _audio.TotalSeconds ||
                (i > 0 && start < SettledEnd(lines, results, i - 1) + _options.MinGapSeconds) ||
                (i + 1 < results.Length && end + _options.MinGapSeconds > SettledStart(lines, results, i + 1)))
            {
                continue;
            }

            results[i] = proposal with
            {
                StartSeconds = start,
                EndSeconds = end,
                Status = LineStatus.ConfirmedBySpeech,
                StartFromAudioLevel = measured[0].StartFromAudioLevel,
            };
        }
    }

    private async Task RetimeBatchAsync(
        Batch batch,
        IReadOnlyList<Line> lines,
        IReadOnlyList<string> spoken,
        IReadOnlyList<int> alignable,
        LineResult[] results,
        CancellationToken cancellationToken,
        bool requireMeasuredStart = false)
    {
        var firstFed = batch.LeadingSentinel ? batch.First - 1 : batch.First;
        var lastFed = batch.TrailingSentinel ? batch.Last + 1 : batch.Last;

        // Beside a sentinel the padding only has to protect the sentinel; at a natural
        // break it is the whole search range, reaching out into the silence.
        var openPadding = _options.MaxShiftSeconds + 0.5;
        var windowStart = lines[alignable[firstFed]].StartSeconds -
                          (batch.LeadingSentinel ? _options.SentinelPaddingSeconds : openPadding);
        var windowEnd = lines[alignable[lastFed]].EndSeconds +
                        (batch.TrailingSentinel ? _options.SentinelPaddingSeconds : openPadding);

        // Never pad into the speech of a line that is not part of this run.
        if (firstFed > 0)
        {
            windowStart = Math.Max(windowStart, lines[alignable[firstFed - 1]].EndSeconds);
        }

        if (lastFed + 1 < alignable.Count)
        {
            windowEnd = Math.Min(windowEnd, lines[alignable[lastFed + 1]].StartSeconds);
        }

        windowStart = Math.Max(0, windowStart);
        windowEnd = Math.Min(_audio.TotalSeconds, windowEnd);
        if (windowEnd - windowStart < 0.5)
        {
            throw new ForcedAlignerException("The lines lie outside the audio.");
        }

        var fed = new List<string>();
        for (var k = firstFed; k <= lastFed; k++)
        {
            fed.Add(spoken[alignable[k]]);
        }

        var audioFileName = await _audio
            .ExtractWindowAsync(windowStart, windowEnd - windowStart, cancellationToken)
            .ConfigureAwait(false);
        var textFileName = Path.ChangeExtension(audioFileName, ".txt");
        await File.WriteAllLinesAsync(textFileName, fed, cancellationToken).ConfigureAwait(false);

        var srt = await _runner.AlignAsync(audioFileName, textFileName, cancellationToken).ConfigureAwait(false);
        var cues = ForcedAlignmentSrt.ParseCues(srt);
        if (cues.Count != fed.Count)
        {
            // Cue N is line N only while the aligner returns one cue per line.
            throw new ForcedAlignerException($"The forced aligner returned {cues.Count} cues for {fed.Count} lines.");
        }

        const double edgeSeconds = 0.25;
        var windowLength = windowEnd - windowStart;
        var refineStart = _options.RefineStartsWithAudioLevel && _options.AdjustStart;
        var levels = refineStart || _options.AdjustEnd
            ? SpeechOnset.FromWaveFile(audioFileName)
            : null;

        for (var k = batch.First; k <= batch.Last; k++)
        {
            var index = alignable[k];
            var cue = cues[k - firstFed];
            var line = lines[index];

            // Without a sentinel the outermost boundaries are only trustworthy when they
            // come to rest inside the window; pinned to its edge they were never measured.
            var startMeasured = k > firstFed || cue.StartSeconds > edgeSeconds;
            var endMeasured = k < lastFed || cue.EndSeconds < windowLength - edgeSeconds;
            if (requireMeasuredStart && !startMeasured)
            {
                continue;
            }

            var newStart = windowStart + cue.StartSeconds;
            var newEnd = windowStart + cue.EndSeconds;
            // A start that wants to move too far means the aligner did not find this line where
            // the subtitle says it is - its text may not be what is said - so nothing of it is used.
            var start = line.StartSeconds;
            var startFromAudioLevel = false;
            if (_options.AdjustStart && startMeasured)
            {
                if (Math.Abs(newStart - line.StartSeconds) > _options.MaxShiftSeconds)
                {
                    results[index] = new LineResult(line.StartSeconds, line.EndSeconds, LineStatus.ShiftTooLarge);
                    continue;
                }

                start = newStart;

                // The aligner found the line; the audio level says more exactly where it starts.
                // Keep the correction between the previous speech and the end of this cue.
                if (refineStart && levels != null)
                {
                    var earliest = k > firstFed ? cues[k - firstFed - 1].EndSeconds : 0;
                    if (SpeechOnset.Find(levels, cue.StartSeconds, earliest) is { } onset && onset < cue.EndSeconds &&
                        Math.Abs(windowStart + onset - line.StartSeconds) <= _options.MaxShiftSeconds)
                    {
                        start = windowStart + onset;
                        startFromAudioLevel = true;
                    }
                }
            }

            // An end is different. Subtitles are held after the last word so they can be read, so
            // an end after the speech is normal and is not pulled in: it travels with the start,
            // and the line keeps its duration. And a CTC aligner's end is not where the sound
            // stops but where the last letter was recognised - a tenth to half a second before
            // the word has died away - so pulling ends in to it made lines stop too soon. What
            // the aligner's end is good for is the other way round: speech that goes on past
            // where the line would end. The line is then held until it is over.
            var end = line.EndSeconds;
            if (_options.AdjustEnd)
            {
                end = line.EndSeconds + (start - line.StartSeconds);
                var speechEnd = newEnd + EndTailSeconds;

                // A CTC aligner can stretch a last word over the pause to the next line: only
                // hold the line for as long as the voice really goes on.
                if (levels != null && speechEnd > end &&
                    SpeechOnset.VoiceEnd(levels, end - windowStart, newEnd - windowStart) is { } voiceEnd)
                {
                    speechEnd = voiceEnd > end - windowStart
                        ? Math.Min(speechEnd, windowStart + voiceEnd + EndTailSeconds)
                        : end; // no voice going on past the end: nothing to hold it for
                }
                if (endMeasured && speechEnd > end && speechEnd - end <= MaxEndExtensionSeconds)
                {
                    end = speechEnd;
                }
            }

            if (end <= start)
            {
                results[index] = new LineResult(line.StartSeconds, line.EndSeconds, LineStatus.ShiftTooLarge);
                continue;
            }

            results[index] = new LineResult(start, end, LineStatus.Retimed) { StartFromAudioLevel = startFromAudioLevel };
        }
    }

    /// <summary>
    /// Cuts the alignable lines into aligner runs. A run ends at a long gap, or when it is
    /// full - and a run that ended only because it was full borrows the line on the far
    /// side of the cut as a sentinel.
    /// </summary>
    internal static List<Batch> PlanBatches(IReadOnlyList<Line> lines, Options options)
    {
        var batches = new List<Batch>();
        var first = 0;
        while (first < lines.Count)
        {
            var last = first;
            while (last + 1 < lines.Count &&
                   last + 1 - first < options.BatchLines &&
                   lines[last + 1].EndSeconds - lines[first].StartSeconds <= options.MaxBatchSeconds &&
                   !IsBreak(lines, last, options))
            {
                last++;
            }

            var leading = first > 0 && !IsBreak(lines, first - 1, options);
            var trailing = last + 1 < lines.Count && !IsBreak(lines, last, options);
            batches.Add(new Batch(first, last, leading, trailing));
            first = last + 1;
        }

        return batches;
    }

    /// <summary>
    /// Checks every large move against the lines round it.
    ///
    /// A forced aligner places exactly the words it is given. Where the text is not quite what
    /// is said - a condensed line whose speech opens with words the subtitle drops, a stray
    /// "you know" from the line before - it places them confidently in the wrong spot, and the
    /// error is the same on every run, so re-aligning cannot expose it. What can is the
    /// neighbourhood: when the surrounding lines all moved by about the same amount, that is
    /// the offset of the subtitle, and a line that went somewhere else by more than
    /// <see cref="Options.MaxOwnShiftSeconds"/> is given that offset instead - as is a line
    /// that was refused for wanting to go too far. When the neighbours stayed where they were,
    /// the lone large move is kept as an unconfirmed proposal. Where the neighbours do not agree
    /// among themselves there is nothing to measure against, and the aligner's answers stand.
    /// </summary>
    internal static void FollowNeighbours(IReadOnlyList<Line> lines, LineResult[] results, Options options)
    {
        if (!options.AdjustStart)
        {
            return;
        }

        // Taken before anything is changed, so one corrected line never vouches for the next.
        var shifts = new double?[results.Length];
        for (var i = 0; i < results.Length; i++)
        {
            if (results[i].Status == LineStatus.Retimed)
            {
                shifts[i] = results[i].StartSeconds - lines[i].StartSeconds;
            }
        }

        for (var i = 0; i < results.Length; i++)
        {
            var status = results[i].Status;
            if (status != LineStatus.Retimed && status != LineStatus.ShiftTooLarge)
            {
                continue;
            }

            var neighbours = new List<double>();
            for (var step = -1; step <= 1; step += 2)
            {
                var found = 0;
                for (var k = i + step; k >= 0 && k < results.Length && found < options.NeighbourLines; k += step)
                {
                    if (Math.Abs(lines[k].StartSeconds - lines[i].StartSeconds) > options.NeighbourSeconds)
                    {
                        break;
                    }

                    if (shifts[k] is { } shift)
                    {
                        neighbours.Add(shift);
                        found++;
                    }
                }
            }

            if (neighbours.Count < 3)
            {
                continue;
            }

            var offset = Median(neighbours);
            var spread = Median(neighbours.Select(n => Math.Abs(n - offset)).ToList());
            if (spread > options.NeighbourSpreadSeconds)
            {
                continue;
            }

            if (shifts[i] is { } own && Math.Abs(own - offset) <= options.MaxOwnShiftSeconds)
            {
                continue;
            }

            // An offset only exists when it stands clear of the scatter it was measured in.
            var isOffset = Math.Abs(offset) > Math.Max(0.15, spread * 3.0);
            if (isOffset)
            {
                // A narrow median spread can hide a second group of shifts. Require at
                // least three quarters of the neighbours to support the borrowed offset.
                var agreeing = neighbours.Count(shift => Math.Abs(shift - offset) <= options.NeighbourSpreadSeconds);
                if (agreeing * 4 < neighbours.Count * 3)
                {
                    continue;
                }

                // "Adjust end times" off: the end stays, only the start takes the offset
                results[i] = new LineResult(
                    Math.Max(0, lines[i].StartSeconds + offset),
                    options.AdjustEnd ? lines[i].EndSeconds + offset : lines[i].EndSeconds,
                    LineStatus.MovedWithNeighbours)
                {
                    AlignerOwn = status == LineStatus.Retimed ? (results[i].StartSeconds, results[i].EndSeconds) : null,
                };
            }
            else if (status == LineStatus.Retimed)
            {
                // The neighbours are where they were, and this line alone wants to go far. Nothing
                // here can tell a mistimed line from one with unsubtitled speech beside it, so
                // the aligner's answer is kept as a proposal rather than applied or thrown away.
                results[i] = results[i] with { Status = LineStatus.LargeMoveUnconfirmed };
            }
        }
    }

    private static double Median(List<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2.0;
    }

    /// <summary>True when the gap after line <paramref name="index"/> is long enough to cut at.</summary>
    private static bool IsBreak(IReadOnlyList<Line> lines, int index, Options options)
        => lines[index + 1].StartSeconds - lines[index].EndSeconds > options.BreakGapSeconds;

    /// <summary>
    /// The aligner reports where speech starts and stops; a subtitle also has to stay up long
    /// enough to be read and must not collide with its neighbours. Only lines that were moved
    /// are touched, and a line is never shown for longer than it originally was unless it
    /// would otherwise fall below the minimum duration.
    /// </summary>
    internal static void Tidy(IReadOnlyList<Line> lines, LineResult[] results, Options options, double audioSeconds)
    {
        for (var i = 0; i < results.Length; i++)
        {
            var result = results[i];
            if (!IsMove(result.Status))
            {
                continue;
            }

            var start = result.StartSeconds;
            var end = result.EndSeconds;

            // Overlaps the user made on purpose are left alone; only ones introduced here, or
            // small ones that are just mistiming, are undone.
            if (i > 0 && !OverlapsOnPurpose(lines[i - 1], lines[i]))
            {
                start = Math.Max(start, SettledEnd(lines, results, i - 1) + options.MinGapSeconds);
            }

            var room = double.MaxValue;
            if (i + 1 < results.Length && !OverlapsOnPurpose(lines[i], lines[i + 1]))
            {
                room = SettledStart(lines, results, i + 1) - options.MinGapSeconds;
            }

            if (audioSeconds > 0)
            {
                room = Math.Min(room, audioSeconds);
            }

            // With "Adjust end times" off the end is not held at all - it only gives way to the
            // next line - or every line whose start moved later had its end moved along after all.
            var readingEnd = start + GetHoldSeconds(lines[i], options);
            if (options.AdjustEnd)
            {
                var speechEnd = end;
                end = Math.Max(end, readingEnd);

                // Speech-to-text heard the last word end later: the line is still being spoken.
                if (result.HeardEndSeconds is { } heardEnd && heardEnd > end && heardEnd > start &&
                    heardEnd - end <= MaxEndExtensionSeconds)
                {
                    end = heardEnd;
                    speechEnd = heardEnd;
                }

                // Never held up longer than the maximum duration by the rules here - only when it
                // came in longer, or the speech itself runs longer.
                var longest = Math.Max(
                    Math.Max(options.MaxDurationSeconds, lines[i].EndSeconds - lines[i].StartSeconds),
                    speechEnd - start);
                if (options.MaxDurationSeconds > 0 && end - start > longest)
                {
                    end = start + longest;
                }
            }

            end = Math.Min(end, room);

            if (end <= start)
            {
                results[i] = result with { StartSeconds = lines[i].StartSeconds, EndSeconds = lines[i].EndSeconds, Status = LineStatus.ShiftTooLarge };
                continue;
            }

            var moved = Math.Abs(start - lines[i].StartSeconds) >= 0.001 || Math.Abs(end - lines[i].EndSeconds) >= 0.001;
            results[i] = result with { StartSeconds = start, EndSeconds = end, Status = moved ? result.Status : LineStatus.Unchanged };
        }
    }

    /// <summary>
    /// How long a line has to stay up to be read. The minimum duration and the maximum reading
    /// speed are rules, and hold a line for as long as they need. The comfortable reading speed
    /// is only a wish: it holds a line for as long as it used to be shown, never longer.
    /// </summary>
    internal static double GetHoldSeconds(Line line, Options options)
    {
        var characters = CountCharacters(line.Text);
        var floor = options.MinDurationSeconds;
        if (options.MaxCharsPerSecond > 0)
        {
            floor = Math.Max(floor, characters / options.MaxCharsPerSecond);
        }

        if (options.MaxDurationSeconds > 0)
        {
            floor = Math.Min(floor, options.MaxDurationSeconds);
        }

        var wish = options.ReadingCharsPerSecond > 0 ? characters / options.ReadingCharsPerSecond : 0;
        var originalDuration = line.EndSeconds - line.StartSeconds;
        return Math.Max(floor, Math.Min(wish, originalDuration));
    }

    /// <summary>Characters as the rest of Subtitle Edit counts them for characters per second.</summary>
    private static double CountCharacters(string? text)
        => string.IsNullOrEmpty(text) ? 0 : (double)HtmlUtil.RemoveHtmlTags(text, true).CountCharacters(true);

    /// <summary>The line has new times to offer, ticked or not.</summary>
    public static bool IsMove(LineStatus status)
        => status is LineStatus.Retimed
            or LineStatus.MovedWithNeighbours
            or LineStatus.LargeMoveUnconfirmed
            or LineStatus.ConfirmedBySpeech
            or LineStatus.DisputedBySpeech
            or LineStatus.PlacedBySpeech
            or LineStatus.MovedWithSync
            or LineStatus.AdjustedByHand;

    /// <summary>The new times are offered unticked, for the user to check.</summary>
    public static bool IsUnconfirmed(LineStatus status)
        => status is LineStatus.LargeMoveUnconfirmed or LineStatus.DisputedBySpeech;

    /// <summary>Apply only moves that need no review, retaining any rough sync fallback.</summary>
    public static Placement[] DefaultPlacements(IReadOnlyList<Line> lines, IReadOnlyList<LineResult> results)
    {
        return results.Select((r, i) => IsMove(r.Status) && !IsUnconfirmed(r.Status)
            ? new Placement(r.StartSeconds, r.EndSeconds, true)
            : new Placement(
                r.Fallback?.StartSeconds ?? lines[i].StartSeconds, r.Fallback?.EndSeconds ?? lines[i].EndSeconds, false)).ToArray();
    }

    // An unconfirmed line is offered unticked, so it stays where it was unless the user takes
    // the move - and its neighbours make room for where it stays. Keeping clear of both of its
    // positions cut a neighbour short for a move that is, as often as not, wrong; when the user
    // does take it, Settle makes room then.
    private static double SettledStart(IReadOnlyList<Line> lines, LineResult[] results, int index)
        => IsMove(results[index].Status) && !IsUnconfirmed(results[index].Status)
            ? results[index].StartSeconds
            : results[index].Fallback?.StartSeconds ?? lines[index].StartSeconds;

    private static double SettledEnd(IReadOnlyList<Line> lines, LineResult[] results, int index)
        => IsMove(results[index].Status) && !IsUnconfirmed(results[index].Status)
            ? results[index].EndSeconds
            : results[index].Fallback?.EndSeconds ?? lines[index].EndSeconds;

    /// <summary>
    /// Whether two neighbouring lines overlapped on purpose in the subtitle as it came in - two
    /// speakers at once, or a sign over dialogue. Such an overlap is large: at least half a
    /// second and half the shorter line. A smaller one is the mistiming this tool is there to
    /// fix (measured on a re-timed episode: 80 such overlaps of 0.2 s median were kept when
    /// every input overlap counted as meant), so it is cleared like any other.
    /// </summary>
    internal static bool OverlapsOnPurpose(Line earlier, Line later)
    {
        var overlap = earlier.EndSeconds - later.StartSeconds;
        if (overlap <= 0)
        {
            return false;
        }

        var shorter = Math.Min(earlier.EndSeconds - earlier.StartSeconds, later.EndSeconds - later.StartSeconds);
        return overlap >= 0.5 && overlap >= shorter / 2.0;
    }

    /// <summary>
    /// Puts every line that was moved on whole frames, keeping the minimum gap - in frame mode a
    /// time between two frames is shown a frame early or late, and a gap of two frames can come
    /// out as one. A line left where it was is not touched. Frames start at
    /// <paramref name="frameOffsetSeconds"/> - the video's first frame on the player's timeline (#17149).
    /// </summary>
    public static void SnapToFrames(IReadOnlyList<Line> original, Placement[] placements, double framesPerSecond, double minGapSeconds, double frameOffsetSeconds = 0, IReadOnlySet<int>? activeRows = null)
    {
        if (framesPerSecond < 1)
        {
            return;
        }

        framesPerSecond = SubtitleFormat.GetTimeCodeFrameRate(framesPerSecond);
        var frame = 1.0 / framesPerSecond;
        var offset = Math.Max(0, frameOffsetSeconds);
        double ToFrames(double seconds) => (seconds - offset) * framesPerSecond;
        double FromFrames(double frames) => Math.Max(0, frames) * frame + offset;
        var moved = new bool[placements.Length];
        for (var i = 0; i < placements.Length; i++)
        {
            var p = placements[i];
            if (activeRows != null && !activeRows.Contains(i))
            {
                continue;
            }

            moved[i] = Math.Abs(p.StartSeconds - original[i].StartSeconds) >= 0.0005 ||
                       Math.Abs(p.EndSeconds - original[i].EndSeconds) >= 0.0005;
        }

        for (var i = 0; i < placements.Length; i++)
        {
            if (!moved[i])
            {
                continue;
            }

            var p = placements[i];
            var start = FromFrames(Math.Round(ToFrames(p.StartSeconds), MidpointRounding.AwayFromZero));
            var end = FromFrames(Math.Round(ToFrames(p.EndSeconds), MidpointRounding.AwayFromZero));

            // A line left where it was need not sit on a frame, so rounding to the nearest frame
            // could cross the gap Settle kept to it: round away from it instead.
            if (i > 0 && !moved[i - 1] && !OverlapsOnPurpose(original[i - 1], original[i]))
            {
                var earliest = placements[i - 1].EndSeconds + minGapSeconds;
                if (start < earliest - 0.0005 && p.StartSeconds >= earliest - 0.0005)
                {
                    start = FromFrames(Math.Ceiling(ToFrames(earliest) - 0.0001));
                }
            }

            end = Math.Max(end, start + frame);
            if (i + 1 < placements.Length && !moved[i + 1] && !OverlapsOnPurpose(original[i], original[i + 1]))
            {
                var latest = placements[i + 1].StartSeconds - minGapSeconds;
                if (end > latest + 0.0005 && p.EndSeconds <= latest + 0.0005)
                {
                    var flooredEnd = FromFrames(Math.Floor(ToFrames(latest) + 0.0001));
                    end = flooredEnd >= start + frame ? flooredEnd : Math.Max(p.EndSeconds, start + 0.001);
                }
            }

            placements[i] = p with { StartSeconds = start, EndSeconds = end };
        }

        // Rounding each side on its own can take a frame off the gap: the moved earlier line
        // ends a frame sooner, never the later one starts a frame later.
        // A whole-ms setting can be up to half a millisecond above its exact frame
        // count (e.g. 83.417 ms stored as 83 ms, or 66.733 ms stored as 67 ms).
        var gapFrames = Math.Max(0, Math.Ceiling((minGapSeconds - 0.000500001) * framesPerSecond));
        for (var i = 1; i < placements.Length; i++)
        {
            if (!moved[i - 1] || OverlapsOnPurpose(original[i - 1], original[i]))
            {
                continue;
            }

            var previous = placements[i - 1];
            var gap = Math.Round((placements[i].StartSeconds - previous.EndSeconds) * framesPerSecond);
            // An overlap still here was left by Settle on purpose (neither line could give way).
            if (gap >= gapFrames || gap < 0)
            {
                continue;
            }

            var end = placements[i].StartSeconds - (gapFrames * frame);
            if (end >= previous.StartSeconds + frame)
            {
                placements[i - 1] = previous with { EndSeconds = end };
            }
        }
    }

    /// <summary>A start this close before a shot change is moved on to it.</summary>
    public const double ShotChangeSnapLaterSeconds = 0.1;

    /// <summary>A start or end this close to a shot change is moved onto it (an end to just before it).</summary>
    public const double ShotChangeSnapSeconds = 0.2;

    /// <summary>
    /// Puts the starts and ends of the lines that were moved on a shot change when they land very
    /// close to one: a subtitle that appears or goes a few frames off a cut flickers across it.
    /// A start moves back onto a cut up to <see cref="ShotChangeSnapSeconds"/> before it, but on
    /// to one only <see cref="ShotChangeSnapLaterSeconds"/> - a late start is worse than an early
    /// one. An end goes to <paramref name="minGapSeconds"/> before the cut, so the next line can
    /// start on it. Lines left where they were, and lines placed by hand, are not touched; run
    /// <see cref="Settle"/> afterwards.
    /// </summary>
    public static void SnapToShotChanges(IReadOnlyList<Line> original, Placement[] placements, IReadOnlyList<double> shotChanges, double minGapSeconds)
    {
        if (shotChanges.Count == 0)
        {
            return;
        }

        var cuts = shotChanges.OrderBy(c => c).ToArray();
        for (var i = 0; i < placements.Length; i++)
        {
            var p = placements[i];

            // Only a re-timed side snaps: with "Adjust start" (or "Adjust end") off, or when the
            // aligner left that side where it was, it is not moved onto a cut either.
            var startMoved = Math.Abs(p.StartSeconds - original[i].StartSeconds) >= 0.0005;
            var endMoved = Math.Abs(p.EndSeconds - original[i].EndSeconds) >= 0.0005;
            if (!p.CanMove || (!startMoved && !endMoved))
            {
                continue;
            }

            var start = p.StartSeconds;
            var end = p.EndSeconds;

            // The cut the start is closest to, preferring one it may reach.
            double? startCut = null;
            foreach (var cut in startMoved ? cuts : Array.Empty<double>())
            {
                var later = cut - start; // > 0: the cut comes after the start
                var allowed = later >= 0 ? later <= ShotChangeSnapLaterSeconds : -later <= ShotChangeSnapSeconds;
                if (allowed && (startCut == null || Math.Abs(cut - start) < Math.Abs(startCut.Value - start)))
                {
                    startCut = cut;
                }
            }

            if (startCut is { } s && s < end - 0.5)
            {
                start = s;
            }

            double? endCut = null;
            foreach (var cut in endMoved ? cuts : Array.Empty<double>())
            {
                if (Math.Abs(cut - minGapSeconds - end) <= ShotChangeSnapSeconds &&
                    (endCut == null || Math.Abs(cut - end) < Math.Abs(endCut.Value - end)))
                {
                    endCut = cut;
                }
            }

            if (endCut is { } e && e - minGapSeconds > start + 0.5)
            {
                end = e - minGapSeconds;
            }

            placements[i] = p with { StartSeconds = start, EndSeconds = end };
        }
    }

    /// <summary>One line's times on the final timeline, and whether they may still be changed.</summary>
    public record struct Placement(double StartSeconds, double EndSeconds, bool CanMove);

    /// <summary>
    /// Makes the lines as they will actually be saved - each one moved or not, as the user
    /// ticked it - keep clear of one another by at least <paramref name="minGapSeconds"/>.
    /// Lines that overlapped on the way in by a lot (two speakers at once, a sign over
    /// dialogue - see <see cref="OverlapsOnPurpose"/>) are left overlapping.
    ///
    /// Only lines that may move are changed. An end gives way first: it marks when the line
    /// comes down, which can be any time after the speech, while the start is where the speech
    /// begins. Only when the earlier line cannot give way, or would be left with almost nothing,
    /// does the later line start later. When that line may not move either, the two are left
    /// overlapping rather than the earlier one being cut down to nothing.
    /// </summary>
    public static void Settle(IReadOnlyList<Line> original, Placement[] placements, double minGapSeconds)
    {
        const double shortestSeconds = 0.1;
        for (var i = 1; i < placements.Length; i++)
        {
            if (OverlapsOnPurpose(original[i - 1], original[i]))
            {
                continue;
            }

            var previous = placements[i - 1];
            var current = placements[i];
            var latestEnd = current.StartSeconds - minGapSeconds;
            if (previous.EndSeconds <= latestEnd + 0.0005)
            {
                continue;
            }

            if (previous.CanMove && latestEnd >= previous.StartSeconds + shortestSeconds)
            {
                placements[i - 1] = previous with { EndSeconds = latestEnd };
            }
            else if (current.CanMove)
            {
                var start = previous.EndSeconds + minGapSeconds;
                var duration = current.EndSeconds - current.StartSeconds;
                placements[i] = current with
                {
                    StartSeconds = start,
                    EndSeconds = Math.Max(current.EndSeconds, start + Math.Max(shortestSeconds, Math.Min(duration, 1.0))),
                };
            }

            // Neither can give way: the later line stays put (placed by hand, or not taken), and
            // cutting the earlier one down to a few milliseconds is worse than the overlap.
        }
    }

    /// <summary>
    /// What is actually said in a line: no tags, no sound descriptions, no music symbols, no
    /// dialogue dashes. Empty when nothing is left to align.
    /// </summary>
    public static string GetSpokenText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        // Positioned text is a sign or a caption on screen, not speech.
        if (text.Contains("\\pos(", StringComparison.Ordinal) || text.Contains("\\move(", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var s = HtmlUtil.RemoveHtmlTags(text, true);

        // Song lyrics: sung words are no use to a speech aligner, and a song is timed to the music.
        var trimmed = s.Trim();
        if (trimmed.StartsWith('♪') || trimmed.StartsWith('♫') || trimmed.EndsWith('♪') || trimmed.EndsWith('♫') ||
            (trimmed.Length > 1 && trimmed.StartsWith('#') && trimmed.EndsWith('#')))
        {
            return string.Empty;
        }

        s = SoundDescriptionRegex().Replace(s, " ");

        var sb = new StringBuilder(s.Length);
        foreach (var rawLine in s.SplitToLines())
        {
            var line = rawLine.Trim().TrimStart('-', '‐', '–', '—').Trim();
            if (line.Length > 0)
            {
                sb.Append(line).Append(' ');
            }
        }

        s = sb.ToString().Replace("♪", " ").Replace("♫", " ").Replace("#", " ");
        s = WhitespaceRegex().Replace(s, " ").Trim();
        return s.Any(char.IsLetterOrDigit) ? s : string.Empty;
    }

    [GeneratedRegex(@"\[[^\]]*\]|\([^\)]*\)")]
    private static partial Regex SoundDescriptionRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
