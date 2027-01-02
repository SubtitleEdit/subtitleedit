using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;
using System.Globalization;
using System.Text;

namespace UITests.Features.Tools.ImproveTimeCodes;

public class SubtitleRetimerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>Hands out window file names and remembers where each window was cut.</summary>
    private sealed class FakeAudio : IForcedAlignmentAudioSource
    {
        private readonly string _folder;
        public List<(double Start, double Duration)> Windows { get; } = new();
        public double TotalSeconds { get; init; } = 600;

        public FakeAudio(string folder) => _folder = folder;

        public Task<IReadOnlyList<OpenAiSttChunker.SilenceInterval>> DetectSilenceAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<OpenAiSttChunker.SilenceInterval>>(Array.Empty<OpenAiSttChunker.SilenceInterval>());

        public Task<string> ExtractWindowAsync(double startSeconds, double durationSeconds, CancellationToken cancellationToken)
        {
            Windows.Add((startSeconds, durationSeconds));
            return Task.FromResult(Path.Combine(_folder, $"w{Windows.Count - 1}.wav"));
        }
    }

    /// <summary>
    /// An aligner that knows the truth: each fed text is looked up in <see cref="Truth"/> and
    /// reported relative to the window the audio source last cut.
    /// </summary>
    private sealed class OracleRunner : IForcedAlignmentRunner
    {
        private readonly FakeAudio _audio;
        public Dictionary<string, (double Start, double End)> Truth { get; } = new();
        public List<string[]> Fed { get; } = new();
        public Func<int, bool>? FailBatch { get; init; }
        public int? FailExitCode { get; init; }
        public Func<int, double>? StartOffset { get; init; }

        public OracleRunner(FakeAudio audio) => _audio = audio;

        public Task<string> AlignAsync(string audioFileName, string textFileName, CancellationToken cancellationToken)
        {
            var texts = File.ReadAllLines(textFileName);
            Fed.Add(texts);
            if (FailBatch?.Invoke(Fed.Count - 1) == true)
            {
                throw new ForcedAlignerException("boom", string.Empty, FailExitCode);
            }

            var windowStart = _audio.Windows[^1].Start;
            var sb = new StringBuilder();
            for (var i = 0; i < texts.Length; i++)
            {
                var (start, end) = Truth[texts[i]];
                start += StartOffset?.Invoke(Fed.Count - 1) ?? 0;
                sb.AppendLine((i + 1).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine($"{Format(start - windowStart)} --> {Format(end - windowStart)}");
                sb.AppendLine(texts[i]);
                sb.AppendLine();
            }

            return Task.FromResult(sb.ToString());
        }

        private static string Format(double seconds)
            => TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"hh\:mm\:ss\,fff", CultureInfo.InvariantCulture);
    }

    private static List<SubtitleRetimer.Line> MakeLines(int count, double spacing = 3.0, double duration = 2.0)
        => Enumerable.Range(0, count)
            .Select(i => new SubtitleRetimer.Line($"Line number {i}", 10 + (i * spacing), 10 + (i * spacing) + duration))
            .ToList();

    [Fact]
    public void PlanBatches_FullBatchesBorrowSentinels_GapsDoNot()
    {
        var lines = MakeLines(20);
        // A long silence after line 11.
        for (var i = 12; i < 20; i++)
        {
            lines[i] = lines[i] with { StartSeconds = lines[i].StartSeconds + 30, EndSeconds = lines[i].EndSeconds + 30 };
        }

        var batches = SubtitleRetimer.PlanBatches(lines, new SubtitleRetimer.Options { BatchLines = 8 });

        Assert.Equal(3, batches.Count);
        Assert.Equal(new SubtitleRetimer.Batch(0, 7, false, true), batches[0]);
        Assert.Equal(new SubtitleRetimer.Batch(8, 11, true, false), batches[1]);
        Assert.Equal(new SubtitleRetimer.Batch(12, 19, false, false), batches[2]);
    }

    [Theory]
    [InlineData("<i>Hello</i> there", "Hello there")]
    [InlineData("{\\an8}- Hi.\n- Hello.", "Hi. Hello.")]
    [InlineData("[door slams]", "")]
    [InlineData("♪ ♪", "")]
    [InlineData("(sighs) Fine.", "Fine.")]
    [InlineData("♪ Let it be ♪", "")] // sung, timed to the music - not for a speech aligner
    [InlineData("♪ Smelly cat, smelly cat", "")]
    [InlineData("# Smelly cat #", "")]
    [InlineData("{\\an8}{\\pos(320,40)}CENTRAL PERK", "")] // a sign on screen
    [InlineData("{\\move(0,0,10,10)}Moving", "")]
    [InlineData("#1 fan, that's me.", "1 fan, that's me.")]
    [InlineData("", "")]
    public void GetSpokenText_KeepsOnlyWhatIsSaid(string text, string expected)
        => Assert.Equal(expected, SubtitleRetimer.GetSpokenText(text));

    [Theory]
    [InlineData(10, 13, 12, 14, true)] // a second over, half the shorter line: two speakers at once
    [InlineData(10, 20, 12, 14, true)] // a line inside a long one: a sign over dialogue
    [InlineData(10, 12.2, 12, 14, false)] // 0.2 s: mistiming
    [InlineData(10, 12.6, 12, 16, false)] // 0.6 s of a 2.6 s line: still mistiming
    [InlineData(10, 12, 12.1, 14, false)]
    public void OverlapsOnPurpose_OnlyALargeOverlapIsMeant(double aStart, double aEnd, double bStart, double bEnd, bool expected)
        => Assert.Equal(expected, SubtitleRetimer.OverlapsOnPurpose(new("a", aStart, aEnd), new("b", bStart, bEnd)));

    [Fact]
    public async Task Retime_MovesLinesOntoTheAlignedStarts_AndDiscardsSentinels()
    {
        var lines = MakeLines(12);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        foreach (var l in lines)
        {
            runner.Truth[l.Text] = (l.StartSeconds + 0.3, l.EndSeconds - 0.2);
        }

        var results = await new SubtitleRetimer(runner, audio, new SubtitleRetimer.Options { BatchLines = 8 })
            .RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, runner.Fed.Count);
        Assert.Equal(9, runner.Fed[0].Length); // 8 + trailing sentinel
        Assert.Equal(5, runner.Fed[1].Length); // leading sentinel + 4
        for (var i = 0; i < lines.Count; i++)
        {
            Assert.Equal(SubtitleRetimer.LineStatus.Retimed, results[i].Status);
            Assert.Equal(lines[i].StartSeconds + 0.3, results[i].StartSeconds, 2);
            Assert.Equal(lines[i].EndSeconds + 0.3, results[i].EndSeconds, 2); // the end travels with the start
        }
    }

    [Fact]
    public async Task Retime_AnEndIsNeverPulledInBeforeTheSpeechIsOver()
    {
        // A CTC aligner puts a word's end where its last letter was recognised, before the word
        // has died away. Pulling ends in to that made lines stop too soon.
        var lines = MakeLines(3);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        foreach (var l in lines)
        {
            runner.Truth[l.Text] = (l.StartSeconds, l.EndSeconds - 0.3);
        }

        var results = await new SubtitleRetimer(runner, audio).RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        for (var i = 0; i < lines.Count; i++)
        {
            Assert.Equal(lines[i].EndSeconds, results[i].EndSeconds, 2);
        }
    }

    [Fact]
    public async Task Retime_SpeechThatGoesOnPastTheEnd_HoldsTheLineUntilItIsOver()
    {
        var lines = MakeLines(3);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        foreach (var l in lines)
        {
            runner.Truth[l.Text] = (l.StartSeconds, l.EndSeconds);
        }

        // Line 1 is taken down 0.7 s before its speech is over.
        runner.Truth[lines[1].Text] = (lines[1].StartSeconds, lines[1].EndSeconds + 0.7);

        var results = await new SubtitleRetimer(runner, audio).RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.Equal(lines[1].EndSeconds + 0.7 + SubtitleRetimer.EndTailSeconds, results[1].EndSeconds, 2);
        Assert.True(results[1].EndSeconds < results[2].StartSeconds);
    }

    [Fact]
    public async Task Retime_LeavesALineAlone_WhenItWouldMoveTooFar()
    {
        var lines = MakeLines(4);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        foreach (var l in lines)
        {
            runner.Truth[l.Text] = (l.StartSeconds + 0.1, l.EndSeconds);
        }

        runner.Truth[lines[2].Text] = (lines[2].StartSeconds - 2.6, lines[2].EndSeconds - 2.6);

        var results = await new SubtitleRetimer(runner, audio).RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.Equal(SubtitleRetimer.LineStatus.ShiftTooLarge, results[2].Status);
        Assert.Equal(lines[2].StartSeconds, results[2].StartSeconds);
        Assert.Equal(lines[2].EndSeconds, results[2].EndSeconds);
        Assert.Equal(SubtitleRetimer.LineStatus.Retimed, results[1].Status);
    }

    [Fact]
    public async Task Retime_AnEndHeldForReading_IsNotPulledInToTheSpeech_ItTravelsWithTheStart()
    {
        var lines = MakeLines(3);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        foreach (var l in lines)
        {
            runner.Truth[l.Text] = (l.StartSeconds + 0.2, l.EndSeconds);
        }

        // The speech of line 1 stops 1.2 s before the subtitle goes away.
        runner.Truth[lines[1].Text] = (lines[1].StartSeconds + 0.2, lines[1].EndSeconds - 1.2);

        var results = await new SubtitleRetimer(runner, audio).RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.Equal(SubtitleRetimer.LineStatus.Retimed, results[1].Status);
        Assert.Equal(lines[1].StartSeconds + 0.2, results[1].StartSeconds, 2);
        Assert.Equal(lines[1].EndSeconds + 0.2, results[1].EndSeconds, 2);
    }

    [Fact]
    public async Task Retime_SkipsLinesWithNothingSpoken_AndKeepsTheirTimes()
    {
        var lines = MakeLines(3);
        lines[1] = lines[1] with { Text = "[music]" };
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        runner.Truth[lines[0].Text] = (lines[0].StartSeconds + 0.2, lines[0].EndSeconds);
        runner.Truth[lines[2].Text] = (lines[2].StartSeconds + 0.2, lines[2].EndSeconds);

        var results = await new SubtitleRetimer(runner, audio).RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.Equal(SubtitleRetimer.LineStatus.NoSpeech, results[1].Status);
        Assert.Equal(lines[1].StartSeconds, results[1].StartSeconds);
        Assert.Equal(2, runner.Fed.Single().Length);
    }

    [Fact]
    public async Task Retime_AnEdgeThatIsPinnedToTheWindow_IsNotTrusted()
    {
        var lines = MakeLines(2);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        // The last cue runs on to the end of the window, as a real aligner's does.
        runner.Truth[lines[0].Text] = (lines[0].StartSeconds + 0.2, lines[0].EndSeconds - 0.1);
        runner.Truth[lines[1].Text] = (lines[1].StartSeconds + 0.2, lines[1].EndSeconds + 2.5);

        var results = await new SubtitleRetimer(runner, audio).RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.Equal(lines[1].StartSeconds + 0.2, results[1].StartSeconds, 2);
        Assert.Equal(lines[1].EndSeconds + 0.2, results[1].EndSeconds, 2); // not measured, so it keeps the duration
    }

    [Fact]
    public async Task Retime_KeepsAShortenedLineUpLongEnoughToRead_ButNotIntoTheNextLine()
    {
        var lines = new List<SubtitleRetimer.Line>
        {
            new("A fairly long line that takes a while to read", 10, 13),
            new("Next", 13.1, 15),
        };
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        runner.Truth[lines[0].Text] = (10.1, 11.0);
        runner.Truth[lines[1].Text] = (12.5, 13.4);

        var options = new SubtitleRetimer.Options { MaxShiftSeconds = 3, ReadingCharsPerSecond = 20, MinDurationSeconds = 1.0, MinGapSeconds = 0.1 };
        var results = await new SubtitleRetimer(runner, audio, options).RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        // The end travels with the start to 13.1, but the next line now starts at 12.5.
        Assert.Equal(10.1, results[0].StartSeconds, 2);
        Assert.Equal(12.4, results[0].EndSeconds, 2);
        Assert.Equal(12.5, results[1].StartSeconds, 2);
    }

    private static (List<SubtitleRetimer.Line> Lines, SubtitleRetimer.LineResult[] Results) MakeShifted(params double?[] shifts)
    {
        var lines = MakeLines(shifts.Length);
        var results = lines
            .Select((l, i) => shifts[i] is { } shift
                ? new SubtitleRetimer.LineResult(l.StartSeconds + shift, l.EndSeconds + shift, SubtitleRetimer.LineStatus.Retimed)
                : new SubtitleRetimer.LineResult(l.StartSeconds, l.EndSeconds, SubtitleRetimer.LineStatus.ShiftTooLarge))
            .ToArray();
        return (lines, results);
    }

    [Fact]
    public void FollowNeighbours_AConflictingMoveWithoutSpeechEvidence_IsOfferedUnchecked()
    {
        // The subtitle is a second late throughout; line 3's text opens after words it leaves out.
        var (lines, results) = MakeShifted(-1.0, -1.05, -0.95, -0.2, -1.0, -1.1, -0.9);

        SubtitleRetimer.FollowNeighbours(lines, results, new SubtitleRetimer.Options { MaxShiftSeconds = 2.0 });

        Assert.Equal(SubtitleRetimer.LineStatus.MovedWithNeighbours, results[3].Status);
        Assert.Equal(lines[3].StartSeconds - 1.0, results[3].StartSeconds, 2);
        SubtitleRetimer.RequireSpeechForNeighbourOverride(results);

        Assert.True(SubtitleRetimer.IsUnconfirmed(results[3].Status));
        Assert.Equal(lines[3].StartSeconds - 0.2, results[3].StartSeconds, 2);
        Assert.Equal(lines[3].EndSeconds - 0.2, results[3].EndSeconds, 2);
        Assert.All(results.Where((_, i) => i != 3), r => Assert.Equal(SubtitleRetimer.LineStatus.Retimed, r.Status));
    }

    [Fact]
    public void RequireSpeechForNeighbourOverride_AnUntickedConflict_FallsBackToTheNeighboursOffset()
    {
        // Close-set lines a second late: left at its old place, line 3 would overlap line 4's
        // corrected start, and settling would cut line 4's opening words.
        double[] shifts = [-1.0, -1.05, -0.95, -0.2, -1.0, -1.1, -0.9];
        var lines = MakeLines(shifts.Length, spacing: 2.0, duration: 1.8);
        var results = lines
            .Select((l, i) => new SubtitleRetimer.LineResult(l.StartSeconds + shifts[i], l.EndSeconds + shifts[i], SubtitleRetimer.LineStatus.Retimed))
            .ToArray();
        var options = new SubtitleRetimer.Options { MaxShiftSeconds = 2.0, MinGapSeconds = 0.024 };

        SubtitleRetimer.FollowNeighbours(lines, results, options);
        SubtitleRetimer.RequireSpeechForNeighbourOverride(results);

        Assert.True(SubtitleRetimer.IsUnconfirmed(results[3].Status));
        Assert.Equal(lines[3].StartSeconds - 0.2, results[3].StartSeconds, 2);
        Assert.NotNull(results[3].Fallback);
        Assert.Equal(lines[3].StartSeconds - 1.0, results[3].Fallback!.Value.StartSeconds, 2);
        Assert.Equal(lines[3].EndSeconds - 1.0, results[3].Fallback!.Value.EndSeconds, 2);

        SubtitleRetimer.Tidy(lines, results, options, 100);
        var placements = results.Select((r, i) => SubtitleRetimer.IsMove(r.Status) && !SubtitleRetimer.IsUnconfirmed(r.Status)
            ? new SubtitleRetimer.Placement(r.StartSeconds, r.EndSeconds, true)
            : new SubtitleRetimer.Placement(r.Fallback?.StartSeconds ?? lines[i].StartSeconds, r.Fallback?.EndSeconds ?? lines[i].EndSeconds, false)).ToArray();
        SubtitleRetimer.Settle(lines, placements, options.MinGapSeconds);

        Assert.Equal(lines[4].StartSeconds - 1.0, placements[4].StartSeconds, 2);
        Assert.True(placements[3].EndSeconds + options.MinGapSeconds <= placements[4].StartSeconds + 0.0005);
    }

    [Fact]
    public void RequireSpeechForNeighbourOverride_HeardWhereItWas_KeepsItsOldPlaceAsFallback()
    {
        var results = new[]
        {
            new SubtitleRetimer.LineResult(9, 11, SubtitleRetimer.LineStatus.DisputedBySpeech) { AlignerOwn = (9.8, 11.8) },
        };

        SubtitleRetimer.RequireSpeechForNeighbourOverride(results);

        Assert.Equal(SubtitleRetimer.LineStatus.DisputedBySpeech, results[0].Status);
        Assert.Equal(9.8, results[0].StartSeconds, 3);
        Assert.Null(results[0].Fallback);
    }

    [Fact]
    public void FollowNeighbours_ALineRefusedForGoingTooFar_StillGetsTheOffset()
    {
        var (lines, results) = MakeShifted(-1.0, -1.05, null, -0.95, -1.0);

        SubtitleRetimer.FollowNeighbours(lines, results, new SubtitleRetimer.Options { MaxShiftSeconds = 2.0 });
        SubtitleRetimer.RequireSpeechForNeighbourOverride(results);

        Assert.Equal(SubtitleRetimer.LineStatus.MovedWithNeighbours, results[2].Status);
        Assert.Equal(lines[2].StartSeconds - 1.0, results[2].StartSeconds, 2);
    }

    [Fact]
    public void FollowNeighbours_InASubtitleThatIsInSync_ALoneLargeMoveIsOfferedNotMade()
    {
        var (lines, results) = MakeShifted(0.05, -0.04, 0.02, 0.8, 0.03, -0.05, 0.04);

        SubtitleRetimer.FollowNeighbours(lines, results, new SubtitleRetimer.Options { MaxShiftSeconds = 2.0 });

        Assert.Equal(SubtitleRetimer.LineStatus.LargeMoveUnconfirmed, results[3].Status);
        Assert.Equal(lines[3].StartSeconds + 0.8, results[3].StartSeconds, 2); // the aligner's answer is kept
    }

    [Fact]
    public void Tidy_MakesRoomForWhereAnUnconfirmedLineStays_NotForItsProposal()
    {
        // The proposal (12.9) is offered unticked; were it ticked, Settle would make room then.
        var lines = new List<SubtitleRetimer.Line> { new("First line", 10, 12), new("Second line", 12.1, 14) };
        var results = new[]
        {
            new SubtitleRetimer.LineResult(10.2, 12.6, SubtitleRetimer.LineStatus.Retimed),
            new SubtitleRetimer.LineResult(12.9, 14.8, SubtitleRetimer.LineStatus.LargeMoveUnconfirmed),
        };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { MinGapSeconds = 0.1 }, 0);

        Assert.Equal(12.0, results[0].EndSeconds, 3); // the second line stays at 12.1 unless ticked
    }

    [Fact]
    public void Tidy_AnUnconfirmedProposal_DoesNotCutTheLineBeforeItShort()
    {
        var lines = new List<SubtitleRetimer.Line> { new("First line", 10, 12), new("Second line", 12.5, 14) };
        var results = new[]
        {
            new SubtitleRetimer.LineResult(10.0, 12.2, SubtitleRetimer.LineStatus.Retimed),
            new SubtitleRetimer.LineResult(11.6, 13.1, SubtitleRetimer.LineStatus.DisputedBySpeech),
        };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { MinGapSeconds = 0.1 }, 0);

        Assert.Equal(12.2, results[0].EndSeconds, 3);
    }

    [Fact]
    public void Tidy_MaxCharactersPerSecond_HoldsALineLongerThanItUsedToBe_RoomPermitting()
    {
        // 50 characters in 1.5 s is 33 per second; at most 20 per second needs 2.5 s.
        var lines = new List<SubtitleRetimer.Line>
        {
            new("This line is far too fast to read in the time it has", 10, 11.5),
            new("Next", 20, 21),
        };
        var results = new[]
        {
            new SubtitleRetimer.LineResult(10.2, 11.7, SubtitleRetimer.LineStatus.Retimed),
            new SubtitleRetimer.LineResult(20, 21, SubtitleRetimer.LineStatus.Unchanged),
        };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { MaxCharsPerSecond = 20 }, 0);

        var characters = (double)lines[0].Text.CountCharacters(true);
        Assert.Equal(10.2 + (characters / 20), results[0].EndSeconds, 3);
    }

    [Fact]
    public void Tidy_MaxCharactersPerSecond_NeverRunsIntoTheNextLine()
    {
        var lines = new List<SubtitleRetimer.Line>
        {
            new("This line is far too fast to read in the time it has", 10, 11.5),
            new("Next", 12, 13),
        };
        var results = new[]
        {
            new SubtitleRetimer.LineResult(10.2, 11.7, SubtitleRetimer.LineStatus.Retimed),
            new SubtitleRetimer.LineResult(12, 13, SubtitleRetimer.LineStatus.Unchanged),
        };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { MaxCharsPerSecond = 20, MinGapSeconds = 0.1 }, 0);

        Assert.Equal(11.9, results[0].EndSeconds, 3);
    }

    [Fact]
    public void Tidy_HeardLastWord_HoldsTheLineUntilItWasSaid()
    {
        var lines = new List<SubtitleRetimer.Line> { new("Short", 10, 11), new("Next", 14, 15) };
        var results = new[]
        {
            new SubtitleRetimer.LineResult(10.1, 11.1, SubtitleRetimer.LineStatus.Retimed) { HeardEndSeconds = 12.3 },
            new SubtitleRetimer.LineResult(14, 15, SubtitleRetimer.LineStatus.Unchanged),
        };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options(), 0);

        Assert.Equal(12.3, results[0].EndSeconds, 3);
    }

    [Fact]
    public void Tidy_ReadingRules_NeverHoldALinePastTheMaximumDuration()
    {
        var lines = new List<SubtitleRetimer.Line> { new(new string('x', 120), 10, 13) };
        var results = new[] { new SubtitleRetimer.LineResult(10.2, 13.2, SubtitleRetimer.LineStatus.Retimed) };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { MaxCharsPerSecond = 10, MaxDurationSeconds = 5 }, 0);

        Assert.Equal(15.2, results[0].EndSeconds, 3);
    }

    [Fact]
    public void Tidy_MaximumDuration_DoesNotCutOffTheHeardLastWord()
    {
        var lines = new List<SubtitleRetimer.Line> { new("Short", 10, 13), new("Next", 16, 17) };
        var results = new[]
        {
            new SubtitleRetimer.LineResult(10.1, 12.5, SubtitleRetimer.LineStatus.Retimed) { HeardEndSeconds = 13.6 },
            new SubtitleRetimer.LineResult(16, 17, SubtitleRetimer.LineStatus.Unchanged),
        };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { MaxDurationSeconds = 3 }, 0);

        Assert.Equal(13.6, results[0].EndSeconds, 3);
    }

    [Fact]
    public void Tidy_MaximumDuration_DoesNotCutOffTheAlignedSpeech()
    {
        var lines = new List<SubtitleRetimer.Line> { new("Short", 10, 12) };
        var results = new[] { new SubtitleRetimer.LineResult(10.1, 13.6, SubtitleRetimer.LineStatus.Retimed) };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { MaxDurationSeconds = 3 }, 0);

        Assert.Equal(13.6, results[0].EndSeconds, 3);
    }

    [Fact]
    public void SnapToShotChanges_StartJustAfterACut_MovesBackOntoIt()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12) };
        var placements = new[] { new SubtitleRetimer.Placement(10.15, 12.1, true) };

        SubtitleRetimer.SnapToShotChanges(original, placements, new List<double> { 10.0 }, 0.024);

        Assert.Equal(10.0, placements[0].StartSeconds, 3);
        Assert.Equal(12.1, placements[0].EndSeconds, 3);
    }

    [Fact]
    public void SnapToShotChanges_StartBeforeACut_MovesOnOnlyWhenVeryClose()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 20, 22) };
        var placements = new[] { new SubtitleRetimer.Placement(10.05, 12.1, true), new SubtitleRetimer.Placement(19.95, 22.1, true) };

        // 10.2 is 0.15 s after the start - too far to start that late; 20.0 is only 0.05 s.
        SubtitleRetimer.SnapToShotChanges(original, placements, new List<double> { 10.2, 20.0 }, 0.024);

        Assert.Equal(10.05, placements[0].StartSeconds, 3);
        Assert.Equal(20.0, placements[1].StartSeconds, 3);
    }

    [Fact]
    public void SnapToShotChanges_EndNearACut_StopsJustBeforeIt()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 20, 22) };
        var placements = new[] { new SubtitleRetimer.Placement(10.1, 12.1, true), new SubtitleRetimer.Placement(20.1, 21.9, true) };

        SubtitleRetimer.SnapToShotChanges(original, placements, new List<double> { 12.25, 22.0 }, 0.024);

        Assert.Equal(12.226, placements[0].EndSeconds, 3);
        Assert.Equal(21.976, placements[1].EndSeconds, 3);
    }

    [Fact]
    public void SnapToShotChanges_LeavesLinesThatStayOrWerePlacedByHand()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10.1, 12), new("b", 20.1, 22) };
        var placements = new[]
        {
            new SubtitleRetimer.Placement(10.1, 12, true), // not moved
            new SubtitleRetimer.Placement(20.15, 22.1, false), // placed by hand
        };

        SubtitleRetimer.SnapToShotChanges(original, placements, new List<double> { 10.0, 20.0 }, 0.024);

        Assert.Equal(10.1, placements[0].StartSeconds, 3);
        Assert.Equal(20.15, placements[1].StartSeconds, 3);
    }

    [Fact]
    public void SnapToShotChanges_OnlySnapsTheSideThatWasRetimed()
    {
        // a: only the end moved ("Adjust start" off) - its start stays off the cut at 9.85.
        // b: only the start moved ("Adjust end" off) - its end stays off the cut at 22.1.
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 20, 22) };
        var placements = new[] { new SubtitleRetimer.Placement(10, 12.1, true), new SubtitleRetimer.Placement(20.1, 22, true) };

        SubtitleRetimer.SnapToShotChanges(original, placements, new List<double> { 9.85, 12.25, 20.0, 22.1 }, 0.024);

        Assert.Equal(10.0, placements[0].StartSeconds, 3);
        Assert.Equal(12.226, placements[0].EndSeconds, 3);
        Assert.Equal(20.0, placements[1].StartSeconds, 3);
        Assert.Equal(22.0, placements[1].EndSeconds, 3);
    }

    [Fact]
    public void Settle_AnAppliedLine_GivesWayToALineThatStaysPut()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 12.5, 14), new("c", 14.5, 16) };
        var placements = new[]
        {
            new SubtitleRetimer.Placement(10.2, 12.8, true), // moved, runs into b's old place
            new SubtitleRetimer.Placement(12.5, 14, false), // unticked - stays
            new SubtitleRetimer.Placement(13.9, 15.8, true), // moved earlier, into b
        };

        SubtitleRetimer.Settle(original, placements, 0.1);

        Assert.Equal(12.4, placements[0].EndSeconds, 3);
        Assert.Equal(12.5, placements[1].StartSeconds, 3);
        Assert.Equal(14.0, placements[1].EndSeconds, 3);
        Assert.Equal(14.1, placements[2].StartSeconds, 3);
        Assert.Equal(15.8, placements[2].EndSeconds, 3);
    }

    [Fact]
    public void Settle_LeavesOverlapsTheSubtitleCameInWith()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 13), new("b", 12, 14) };
        var placements = new[] { new SubtitleRetimer.Placement(10.1, 13.1, true), new SubtitleRetimer.Placement(12.1, 14.1, true) };

        SubtitleRetimer.Settle(original, placements, 0.1);

        Assert.Equal(13.1, placements[0].EndSeconds, 3);
        Assert.Equal(12.1, placements[1].StartSeconds, 3);
    }

    [Fact]
    public void Settle_ClosesASmallOverlapTheSubtitleCameInWith()
    {
        // Mistimed on the way in: b started 0.3 s before a ended. Both moved; the overlap is not kept.
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12.3), new("b", 12, 14) };
        var placements = new[] { new SubtitleRetimer.Placement(10.2, 12.5, true), new SubtitleRetimer.Placement(12.3, 14.2, true) };

        SubtitleRetimer.Settle(original, placements, 0.1);

        Assert.Equal(12.2, placements[0].EndSeconds, 3);
        Assert.Equal(12.3, placements[1].StartSeconds, 3);
    }

    [Fact]
    public async Task Retime_ClosesASmallOverlapTheSubtitleCameInWith()
    {
        // Chained lines; line 4 came in starting 0.3 s before line 3 ended. Its speech starts
        // where it should, so the overlap was mistiming and must not survive the re-time.
        var lines = MakeLines(8, spacing: 2.0, duration: 2.0);
        lines[4] = lines[4] with { StartSeconds = lines[4].StartSeconds - 0.3 };
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio);
        for (var i = 0; i < lines.Count; i++)
        {
            var start = 10.0 + (i * 2.0) + 0.1;
            runner.Truth[lines[i].Text] = (start, start + 1.7);
        }

        var results = await new SubtitleRetimer(runner, audio, new SubtitleRetimer.Options { MinGapSeconds = 0.1 })
            .RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.Equal(18.1, results[4].StartSeconds, 2);
        Assert.True(results[4].StartSeconds - results[3].EndSeconds >= 0.099, $"line 3 ends {results[3].EndSeconds}, line 4 starts {results[4].StartSeconds}");
    }

    [Fact]
    public void SnapToFrames_PreservesAnEarlierResultOutsideTheSelection()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 13, 15) };
        SubtitleRetimer.Placement[] placements = [new(10.03, 12.01, false), new(12.01, 14.91, true)];

        SubtitleRetimer.SnapToFrames(original, placements, 25, 0, activeRows: new HashSet<int> { 1 });

        Assert.Equal(10.03, placements[0].StartSeconds);
        Assert.Equal(12.01, placements[0].EndSeconds);
        Assert.Equal(12.04, placements[1].StartSeconds, 6);
    }

    [Fact]
    public void SnapToFrames_PutsMovedLinesOnFrames_AndKeepsTheGap()
    {
        // 25 fps, gap two frames (80 ms). Rounded on its own, a's end would land one frame from b.
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 12.5, 14), new("c", 20, 22) };
        var placements = new[]
        {
            new SubtitleRetimer.Placement(10.21, 12.299, true),
            new SubtitleRetimer.Placement(12.379, 14.03, true),
            new SubtitleRetimer.Placement(20, 22, false), // not moved - left as it is
        };

        SubtitleRetimer.SnapToFrames(original, placements, 25, 0.08);

        Assert.Equal(10.2, placements[0].StartSeconds, 6);
        Assert.Equal(12.28, placements[0].EndSeconds, 6);
        Assert.Equal(12.36, placements[1].StartSeconds, 6);
        Assert.Equal(14.04, placements[1].EndSeconds, 6);
        Assert.Equal(20.0, placements[2].StartSeconds, 6);
    }

    [Fact]
    public void SnapToFrames_NextToALineLeftOffTheFrames_RoundsAwayFromIt()
    {
        // 25 fps, no minimum gap. a and c were not moved and sit between frames; rounding b to the
        // nearest frame would start it 10 ms inside a and end it 5 ms inside c.
        var original = new List<SubtitleRetimer.Line> { new("a", 8, 10.05), new("b", 10.2, 11), new("c", 11.035, 13) };
        var placements = new[]
        {
            new SubtitleRetimer.Placement(8, 10.05, false),
            new SubtitleRetimer.Placement(10.055, 11.03, true),
            new SubtitleRetimer.Placement(11.035, 13, false),
        };

        SubtitleRetimer.SnapToFrames(original, placements, 25, 0);

        Assert.Equal(10.08, placements[1].StartSeconds, 6);
        Assert.Equal(11.0, placements[1].EndSeconds, 6);
        Assert.True(placements[1].StartSeconds >= placements[0].EndSeconds);
        Assert.True(placements[1].EndSeconds <= placements[2].StartSeconds);
    }

    [Fact]
    public void SnapToFrames_VideoStartingAt20Ms_SnapsToItsFrames()
    {
        // #17149: a 25 fps video starting at 0.02 s has its frames at 20, 60, 100... ms.
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12) };
        var placements = new[] { new SubtitleRetimer.Placement(10.21, 12.299, true) };

        SubtitleRetimer.SnapToFrames(original, placements, 25, 0, 0.02);

        Assert.Equal(10.22, placements[0].StartSeconds, 6);
        Assert.Equal(12.30, placements[0].EndSeconds, 6);
    }

    [Fact]
    public void Settle_TwoLinesThatMayNotMove_AreLeftAlone()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 12.5, 14) };
        var placements = new[] { new SubtitleRetimer.Placement(10, 12.6, false), new SubtitleRetimer.Placement(12.5, 14, false) };

        SubtitleRetimer.Settle(original, placements, 0.1);

        Assert.Equal(12.6, placements[0].EndSeconds, 3);
        Assert.Equal(12.5, placements[1].StartSeconds, 3);
    }

    [Fact]
    public void Settle_ALinePlacedByHandRightAfterTheStartOfTheLineBefore_DoesNotSquashIt()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 12.5, 14) };
        var placements = new[]
        {
            new SubtitleRetimer.Placement(10, 12, true),
            new SubtitleRetimer.Placement(10.05, 11.5, false), // dragged by hand into a
        };

        SubtitleRetimer.Settle(original, placements, 0.024);

        Assert.Equal(10.0, placements[0].StartSeconds, 3);
        Assert.Equal(12.0, placements[0].EndSeconds, 3);
        Assert.Equal(10.05, placements[1].StartSeconds, 3);
    }

    [Fact]
    public void Settle_ALinePlacedByHand_StillCutsTheLineBeforeWhenThereIsRoom()
    {
        var original = new List<SubtitleRetimer.Line> { new("a", 10, 12), new("b", 12.5, 14) };
        var placements = new[]
        {
            new SubtitleRetimer.Placement(10, 12, true),
            new SubtitleRetimer.Placement(11, 13, false),
        };

        SubtitleRetimer.Settle(original, placements, 0.1);

        Assert.Equal(10.9, placements[0].EndSeconds, 3);
        Assert.Equal(11.0, placements[1].StartSeconds, 3);
    }

    [Fact]
    public void Tidy_AdjustEndOff_LeavesTheEndWhereItWas()
    {
        // 40 characters at 15 per second want 2.67 s - more than the line ever had
        var lines = new List<SubtitleRetimer.Line> { new("This line takes a good while to read out", 10, 12) };
        var results = new[] { new SubtitleRetimer.LineResult(10.3, 12, SubtitleRetimer.LineStatus.Retimed) };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { AdjustEnd = false, ReadingCharsPerSecond = 15 }, 0);

        Assert.Equal(10.3, results[0].StartSeconds, 3);
        Assert.Equal(12.0, results[0].EndSeconds, 3);
    }

    [Fact]
    public void Tidy_AdjustEndOn_HoldsTheLineForItsOriginalDuration()
    {
        var lines = new List<SubtitleRetimer.Line> { new("This line takes a good while to read out", 10, 12) };
        var results = new[] { new SubtitleRetimer.LineResult(10.3, 12, SubtitleRetimer.LineStatus.Retimed) };

        SubtitleRetimer.Tidy(lines, results, new SubtitleRetimer.Options { ReadingCharsPerSecond = 15 }, 0);

        Assert.Equal(12.3, results[0].EndSeconds, 3);
    }

    [Fact]
    public void FollowNeighbours_WhenTheNeighboursDisagree_TheAlignerIsBelieved()
    {
        var (lines, results) = MakeShifted(-1.2, 0.9, -0.4, 1.4, 0.6, -0.9, 0.1);
        var before = results.ToArray();

        SubtitleRetimer.FollowNeighbours(lines, results, new SubtitleRetimer.Options { MaxShiftSeconds = 2.0 });

        Assert.Equal(before, results);
    }

    [Fact]
    public void FollowNeighbours_TwoGroupsOfShifts_DoNotOverrideTheCuesOwnAlignment()
    {
        // Five neighbours move 0.8 seconds and three move 1.4 seconds. The median
        // spread is zero, but borrowing the median would move the middle cue away
        // from the speech it matched.
        var (lines, results) = MakeShifted(-0.8, -1.4, -0.8, -1.4, -1.4, -0.8, -0.8, -1.4, -0.8);
        var middle = results[4];

        SubtitleRetimer.FollowNeighbours(lines, results, new SubtitleRetimer.Options { MaxShiftSeconds = 2.0 });

        Assert.Equal(middle, results[4]);
    }

    [Fact]
    public void FollowNeighbours_SmallDifferencesBetweenLines_AreLeftToTheAligner()
    {
        var (lines, results) = MakeShifted(-0.2, 0.15, -0.1, 0.3, 0.1, -0.25, 0.2);
        var before = results.ToArray();

        SubtitleRetimer.FollowNeighbours(lines, results, new SubtitleRetimer.Options());

        Assert.Equal(before, results);
    }

    [Theory]
    [InlineData(0, 0, 0, true, true)]
    [InlineData(0.02, 0, 0, false, true)] // The preceding cue would overlap the earlier start.
    [InlineData(0, 0.02, 0, false, true)] // The following cue would be less than 40 ms away.
    [InlineData(0, 0, -0.07, false, true)] // The retry would exceed Max shift.
    [InlineData(0, 0, 0.15, false, true)] // The retry disagrees with the original proposal.
    [InlineData(0, 0, 0, false, false)] // The original proposal still needs review without VAD.
    public async Task Retime_ConfirmsOnlySafeLateStartsAfterSilence(
        double previousOverlap, double nextGap, double retryOffset, bool confirmed, bool withSpeechRestart)
    {
        const double speechStart = 20;
        var lines = new[]
        {
            new SubtitleRetimer.Line("First exchange", 10, 12),
            new SubtitleRetimer.Line("Second exchange", 13, 15),
            new SubtitleRetimer.Line("Third exchange", 16, 18),
            new SubtitleRetimer.Line("", 18.5, previousOverlap > 0 ? speechStart + previousOverlap : 19),
            new SubtitleRetimer.Line("Columbia Houston over", 20.95, 22.95),
            new SubtitleRetimer.Line("", nextGap > 0 ? speechStart + 2 + nextGap : 24, 26),
        };
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio) { StartOffset = batch => batch > 0 ? retryOffset : 0 };
        foreach (var line in lines.Take(3))
        {
            runner.Truth[line.Text] = (line.StartSeconds, line.EndSeconds - 0.3);
        }

        runner.Truth[lines[4].Text] = (speechStart, 21.6);
        var heard = new[]
        {
            new SpeechToTextCheck.HeardWord("Columbia", 20.38, 20.8),
            new SpeechToTextCheck.HeardWord("Houston", 20.9, 21.3),
            new SpeechToTextCheck.HeardWord("over", 21.4, 21.7),
        };
        var options = new SubtitleRetimer.Options { MaxShiftSeconds = 1, MinGapSeconds = 0.04 };

        var results = await new SubtitleRetimer(runner, audio, options).RetimeAsync(lines,
            cancellationToken: TestContext.Current.CancellationToken, heardWords: heard,
            speechRestarts: withSpeechRestart ? new[] { 20.16 } : null);

        Assert.Equal(withSpeechRestart ? 2 : 1, runner.Fed.Count);
        Assert.Equal(confirmed ? SubtitleRetimer.LineStatus.ConfirmedBySpeech : SubtitleRetimer.LineStatus.LargeMoveUnconfirmed,
            results[4].Status);
        if (confirmed)
        {
            Assert.Equal(speechStart, results[4].StartSeconds, precision: 3);
            Assert.Equal(22, results[4].EndSeconds, precision: 3);
            Assert.Equal(new[] { lines[4].Text }, runner.Fed[1]);
        }
    }

    [Fact]
    public void ParseSpeechRestarts_UsesSamplePositionsAndRequiresOneSecondOfSilence()
    {
        var restarts = CrispAsrWordTranscriber.ParseSpeechRestarts("""
            {"crispasr_vad":{"sample_rate":16000,"slices":[
              {"start":16000,"end":32000},
              {"start":36000,"end":48000},
              {"start":64000,"end":88000},
              {"start":80000,"end":100000},
              {"start":115999,"end":130000}
            ]}}
            """);

        Assert.Equal(new[] { 1.0, 4.0 }, restarts);
    }

    [Fact]
    public async Task Retime_OneFailedBatch_LeavesItsLinesAndCarriesOn()
    {
        var lines = MakeLines(12);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio) { FailBatch = b => b == 0 };
        foreach (var l in lines)
        {
            runner.Truth[l.Text] = (l.StartSeconds + 0.3, l.EndSeconds);
        }

        var results = await new SubtitleRetimer(runner, audio, new SubtitleRetimer.Options { BatchLines = 8 })
            .RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.All(results.Take(8), r => Assert.Equal(SubtitleRetimer.LineStatus.Failed, r.Status));
        Assert.All(results.Skip(8), r => Assert.Equal(SubtitleRetimer.LineStatus.Retimed, r.Status));
    }

    [Fact]
    public async Task Retime_EveryBatchFailing_Throws()
    {
        var lines = MakeLines(3);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio) { FailBatch = _ => true };

        await Assert.ThrowsAsync<ForcedAlignerException>(() =>
            new SubtitleRetimer(runner, audio).RetimeAsync(lines, null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Retime_EngineCrashingOnEveryBatch_StopsEarly()
    {
        var lines = MakeLines(80);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio) { FailBatch = _ => true, FailExitCode = -1073740791 };

        await Assert.ThrowsAsync<ForcedAlignerException>(() =>
            new SubtitleRetimer(runner, audio, new SubtitleRetimer.Options { BatchLines = 8 })
                .RetimeAsync(lines, null, TestContext.Current.CancellationToken));

        Assert.Equal(3, runner.Fed.Count);
    }

    [Fact]
    public async Task Retime_EngineCrashAfterAWorkingBatch_CarriesOn()
    {
        var lines = MakeLines(40);
        var audio = new FakeAudio(_folder);
        var runner = new OracleRunner(audio) { FailBatch = b => b > 0, FailExitCode = -1073740791 };
        foreach (var l in lines)
        {
            runner.Truth[l.Text] = (l.StartSeconds + 0.3, l.EndSeconds);
        }

        var results = await new SubtitleRetimer(runner, audio, new SubtitleRetimer.Options { BatchLines = 8 })
            .RetimeAsync(lines, null, TestContext.Current.CancellationToken);

        Assert.True(runner.Fed.Count > 3);
        Assert.All(results.Take(8), r => Assert.Equal(SubtitleRetimer.LineStatus.Retimed, r.Status));
    }

    [Fact]
    public void FormatExitFailure_WindowsCrash_ShowsHexHintAndStderrTail()
    {
        var detail = "line 1\nline 2\n\nline 3\nline 4\nGGML_ASSERT(x) failed\n";

        var message = ForcedAlignerException.FormatExitFailure("The forced aligner failed", -1073740791, detail);

        Assert.StartsWith("The forced aligner failed (exit code 0xC0000409 - the engine crashed).", message);
        Assert.Contains("GGML_ASSERT(x) failed", message);
        Assert.DoesNotContain("line 1", message);
    }

    [Fact]
    public void FormatExitFailure_PlainExitCode_StaysDecimal()
    {
        Assert.Equal(
            "The forced aligner failed (exit code 1).",
            ForcedAlignerException.FormatExitFailure("The forced aligner failed", 1, string.Empty));
    }

    // An engine that exits normally without writing its output is not an engine crash: it must
    // not count towards stopping early, nor say "exit code 0".
    [Fact]
    public void FromProcessExit_ExitCodeZero_IsNoOutputNotEngineFailure()
    {
        var exception = ForcedAlignerException.FromProcessExit("The forced aligner failed", 0, string.Empty);

        Assert.Null(exception.ExitCode);
        Assert.Equal("The forced aligner failed (the engine produced no output).", exception.Message);
    }

    [Fact]
    public void FromProcessExit_NonZeroExitCode_IsEngineFailure()
    {
        var exception = ForcedAlignerException.FromProcessExit("The forced aligner failed", 1, string.Empty);

        Assert.Equal(1, exception.ExitCode);
        Assert.Equal("The forced aligner failed (exit code 1).", exception.Message);
    }

    [Fact]
    public void SnapToFrames_LateNtscLine_UsesExactOffsetGrid()
    {
        SubtitleRetimer.Line[] original = [new("a", 3603, 3604)];
        SubtitleRetimer.Placement[] placements = [new(3603.63, 3604.63, true)];
        SubtitleRetimer.SnapToFrames(original, placements, 23.976, 0, 0.02);
        Assert.Equal(3603.62, placements[0].StartSeconds, 9);
        Assert.Equal(3604.621, placements[0].EndSeconds, 9);
    }

    [Fact]
    public void SnapToFrames_SevenFramesRoundedTo117Ms_DoNotBecomeEight()
    {
        const double frame = 1.001 / 60;
        SubtitleRetimer.Line[] original = [new("a", 0, 1), new("b", 1.5, 3)];
        SubtitleRetimer.Placement[] placements = [new(0, 60 * frame, true), new(67 * frame, 180 * frame, true)];
        SubtitleRetimer.SnapToFrames(original, placements, 59.94, 0.117);
        Assert.Equal(7 * frame, placements[1].StartSeconds - placements[0].EndSeconds, 9);
    }
}
