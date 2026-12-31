using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;
using System.Globalization;
using System.Text;

namespace UITests.Features.Tools.ImproveTimeCodes;

public class ParallelBatchesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>Puts every line 0.2 s later than it was, and counts how many runs overlap.</summary>
    private sealed class FakeAligner(string folder, IReadOnlyList<SubtitleRetimer.Line> lines) : IForcedAlignmentRunner, IForcedAlignmentAudioSource
    {
        private readonly Dictionary<string, double> _windowStarts = new();
        private int _running;

        /// <summary>Told the first line of the batch and whether others are running; true fails the run.</summary>
        public Func<int, bool, bool>? Fail { get; init; }

        public int MostAtOnce { get; private set; }
        public int Runs { get; private set; }
        public int StillRunning => _running;
        public double TotalSeconds => 600;

        public Task<IReadOnlyList<OpenAiSttChunker.SilenceInterval>> DetectSilenceAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<OpenAiSttChunker.SilenceInterval>>(Array.Empty<OpenAiSttChunker.SilenceInterval>());

        public Task<string> ExtractWindowAsync(double startSeconds, double durationSeconds, CancellationToken cancellationToken)
        {
            lock (_windowStarts)
            {
                var fileName = Path.Combine(folder, $"w{_windowStarts.Count}.wav");
                _windowStarts[fileName] = startSeconds;
                return Task.FromResult(fileName);
            }
        }

        public async Task<string> AlignAsync(string audioFileName, string textFileName, CancellationToken cancellationToken)
        {
            double windowStart;
            lock (_windowStarts)
            {
                windowStart = _windowStarts[audioFileName];
                Runs++;
                MostAtOnce = Math.Max(MostAtOnce, ++_running);
            }

            try
            {
                var fed = await File.ReadAllLinesAsync(textFileName, cancellationToken);
                var numbers = fed.Select(t => int.Parse(t.Split(' ')[^1], CultureInfo.InvariantCulture)).ToList();
                await Task.Delay(50, cancellationToken);
                if (Fail?.Invoke(numbers[0], Volatile.Read(ref _running) > 1) == true)
                {
                    throw new ForcedAlignerException("out of memory", string.Empty, 1);
                }

                var sb = new StringBuilder();
                for (var i = 0; i < fed.Length; i++)
                {
                    var line = lines[numbers[i]];
                    sb.AppendLine((i + 1).ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine($"{Format(line.StartSeconds + 0.2 - windowStart)} --> {Format(line.EndSeconds + 0.2 - windowStart)}");
                    sb.AppendLine(fed[i]);
                    sb.AppendLine();
                }

                return sb.ToString();
            }
            finally
            {
                lock (_windowStarts)
                {
                    _running--;
                }
            }
        }

        private static string Format(double seconds)
            => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"hh\:mm\:ss\,fff", CultureInfo.InvariantCulture);
    }

    // Eight batches of five lines, each after a long gap.
    private static readonly List<SubtitleRetimer.Line> Lines = Enumerable.Range(0, 40)
        .Select(i => new SubtitleRetimer.Line($"Line number {i}", 10 + (i * 3) + (i / 5 * 10), 12 + (i * 3) + (i / 5 * 10)))
        .ToList();

    private static Task<IReadOnlyList<SubtitleRetimer.LineResult>> RetimeAsync(
        FakeAligner aligner, int parallel, IProgress<SubtitleRetimer.Progress>? progress = null, CancellationToken cancellationToken = default)
        => new SubtitleRetimer(aligner, aligner, new SubtitleRetimer.Options { ParallelBatches = parallel, RefineStartsWithAudioLevel = false, AdjustEnd = false })
            .RetimeAsync(Lines, progress, cancellationToken);

    [Fact]
    public async Task ParallelBatches_GiveTheSameResultAsOneAtATime()
    {
        var one = new FakeAligner(_folder, Lines);
        var expected = await RetimeAsync(one, 1, cancellationToken: TestContext.Current.CancellationToken);
        var three = new FakeAligner(Directory.CreateDirectory(Path.Combine(_folder, "p")).FullName, Lines);
        var actual = await RetimeAsync(three, 3, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, one.MostAtOnce);
        Assert.InRange(three.MostAtOnce, 2, 3);
        Assert.Equal(expected, actual);
        Assert.All(actual, r => Assert.Equal(SubtitleRetimer.LineStatus.Retimed, r.Status));
    }

    [Fact]
    public async Task MemoryFailuresRetryAloneAndReduceConcurrencyForRemainingBatches()
    {
        var attempts = new int[40];
        var aligner = new FakeAligner(_folder, Lines)
        {
            Fail = (first, besideOthers) =>
            {
                if (first >= 20)
                {
                    Assert.False(besideOthers);
                }

                return Interlocked.Increment(ref attempts[first]) == 1 && first is 5 or 10;
            },
        };

        var results = await RetimeAsync(aligner, 3, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(10, aligner.Runs);
        Assert.All(results, r => Assert.Equal(SubtitleRetimer.LineStatus.Retimed, r.Status));
    }

    [Fact]
    public async Task InvalidInputIsNotRetried()
    {
        var aligner = new FakeAligner(_folder, Lines)
        {
            Fail = (first, _) => first == 5 ? throw new ForcedAlignerException("Invalid input") : false,
        };

        var results = await RetimeAsync(aligner, 3, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(8, aligner.Runs);
        Assert.Equal(SubtitleRetimer.LineStatus.Failed, results[5].Status);
    }

    [Fact]
    public async Task ParallelBatches_ABatchThatAlwaysFailsOnlyLosesItsOwnLines()
    {
        var aligner = new FakeAligner(_folder, Lines) { Fail = (first, _) => first == 15 };

        var results = await RetimeAsync(aligner, 3, cancellationToken: TestContext.Current.CancellationToken);

        for (var i = 0; i < results.Count; i++)
        {
            Assert.Equal(i is >= 15 and < 20 ? SubtitleRetimer.LineStatus.Failed : SubtitleRetimer.LineStatus.Retimed, results[i].Status);
        }
    }

    [Fact]
    public async Task ParallelBatches_AnEngineThatNeverWorksIsNotStartedForEveryBatch()
    {
        var aligner = new FakeAligner(_folder, Lines) { Fail = (_, _) => true };

        await Assert.ThrowsAsync<ForcedAlignerException>(() => RetimeAsync(aligner, 3, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(3, aligner.Runs);
        Assert.Equal(1, aligner.MostAtOnce);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task CancelDuringSecondBatch_KeepsOnlyCompletedPrefixForReview(int parallel)
    {
        using var cancellation = new CancellationTokenSource();
        var aligner = new FakeAligner(_folder, Lines)
        {
            Fail = (first, _) =>
            {
                if (first == 5)
                {
                    cancellation.Cancel();
                    cancellation.Token.ThrowIfCancellationRequested();
                }

                return false;
            },
        };
        var retimer = new SubtitleRetimer(aligner, aligner, new SubtitleRetimer.Options
        {
            ParallelBatches = parallel,
            RefineStartsWithAudioLevel = false,
            AdjustEnd = false,
            KeepCompletedBatches = true,
        });

        var results = await retimer.RetimeAsync(Lines, cancellationToken: cancellation.Token);

        Assert.Equal(5, results.Count);
        Assert.All(results, result => Assert.Equal(SubtitleRetimer.LineStatus.Retimed, result.Status));
        Assert.Equal(0, aligner.StillRunning);
    }

    [Fact]
    public async Task ParallelBatches_NothingIsLeftRunningAfterCancel()
    {
        using var cancellation = new CancellationTokenSource();
        var aligner = new FakeAligner(_folder, Lines)
        {
            Fail = (first, _) =>
            {
                if (first == 10)
                {
                    cancellation.Cancel();
                }

                return false;
            },
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RetimeAsync(aligner, 3, null, cancellation.Token));

        Assert.Equal(0, aligner.StillRunning);
    }
}
