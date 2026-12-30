using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using static Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes.SubtitleRetimer;

namespace UITests.Features.Tools.ImproveTimeCodes;

public class SpeechStartRefinerTests : IDisposable
{
    private const int Rate = 16000;

    /// <summary>The fake audio rises this much per second after the word starts, so a clip tells how far in it was cut.</summary>
    private const float Slope = 0.1f;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "se-start-refiner-test-" + Guid.NewGuid());

    public SpeechStartRefinerTests()
    {
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, true);
        }
        catch
        {
            // Temp files only.
        }
    }

    /// <summary>Silence, then from <paramref name="wordStart"/> a slow ramp - its value is the time into the word.</summary>
    private string MakeAudio(double seconds, double wordStart)
    {
        var samples = new float[(int)(seconds * Rate)];
        for (var i = (int)Math.Round(wordStart * Rate); i < samples.Length; i++)
        {
            samples[i] = Math.Min(0.9f, 0.001f + ((i / (float)Rate) - (float)wordStart) * Slope);
        }

        var fileName = Path.Combine(_folder, "audio.wav");
        SpeechStartRefiner.PcmWave.Write(fileName, samples, Rate);
        return fileName;
    }

    /// <summary>
    /// A model that hears <paramref name="word"/> when the clip starts before it, or at most
    /// <paramref name="heardPast"/> into it - like Parakeet, which still hears a word with its
    /// first few hundredths cut off. Its word times are useless on purpose.
    /// </summary>
    private static SpeechStartRefiner.ClipTranscriber Model(string word, double heardPast, List<double> cutsInto)
    {
        return (fileName, _) =>
        {
            var wave = SpeechStartRefiner.PcmWave.Open(fileName)!;
            var pad = (int)Math.Round(SpeechStartRefiner.PadSeconds * Rate);
            var first = wave.Read(pad, 1)[0];
            var into = first == 0 ? -1 : (first - 0.001) / Slope;
            lock (cutsInto)
            {
                cutsInto.Add(into);
            }

            var words = into <= heardPast
                ? new List<SpeechToTextCheck.HeardWord> { new(word, 9.9, 9.9), new("more", 9.95, 9.99) }
                : new List<SpeechToTextCheck.HeardWord> { new("more", 0.5, 0.7) };
            return Task.FromResult<IReadOnlyList<SpeechToTextCheck.HeardWord>?>(words);
        };
    }

    [Theory]
    [InlineData(4.53, 4.40, 4.18)] // aligner early, heard word far too early (Parakeet's "I" on a noise burst)
    [InlineData(4.53, 4.62, 4.40)] // aligner late
    [InlineData(3.17, 3.32, 3.06)] // "Yeah", aligner late
    public async Task ApplyAsync_FindsTheStart_ByMovingTheCut(double wordStart, double aligned, double heard)
    {
        var lines = new List<Line> { new("I know you've no reason to trust me.", 4.48, 6.1) };
        var results = new[] { new LineResult(aligned, 6.1, LineStatus.Retimed) };
        var candidates = new List<SpeechToTextCheck.StartCandidate> { new(0, heard, 0) };
        var cuts = new List<double>();
        var completedAt = -1;
        var context = new SpeechStartRefiner.Context(MakeAudio(10, wordStart), _folder, Model("i", SpeechStartRefiner.HeardPastStartSeconds, cuts))
        {
            OnClipsCompleted = () => completedAt = cuts.Count,
        };

        await SpeechStartRefiner.ApplyAsync(lines, results, candidates, context, new SubtitleRetimer.Options { MaxShiftSeconds = 2 }, CancellationToken.None);

        Assert.InRange(results[0].StartSeconds, wordStart - 0.09, wordStart + 0.005);
        Assert.InRange(cuts.Count, 3, 8);
        Assert.Equal(cuts.Count, completedAt);
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData(6.24, true)] // end only travelled with the start (4.48 -> 4.62): it travels on
    [InlineData(6.5, false)] // end held for speech that goes on: it stays
    public async Task ApplyAsync_AMovedStart_TakesATravellingEndAlong(double end, bool travels)
    {
        var lines = new List<Line> { new("I know you've no reason to trust me.", 4.48, 6.1) };
        var results = new[] { new LineResult(4.62, end, LineStatus.Retimed) };
        var candidates = new List<SpeechToTextCheck.StartCandidate> { new(0, 4.40, 0) };
        var context = new SpeechStartRefiner.Context(MakeAudio(10, 4.53), _folder, Model("i", SpeechStartRefiner.HeardPastStartSeconds, new List<double>()));

        await SpeechStartRefiner.ApplyAsync(lines, results, candidates, context, new SubtitleRetimer.Options(), CancellationToken.None);

        Assert.InRange(results[0].StartSeconds, 4.44, 4.535);
        Assert.Equal(travels ? end + (results[0].StartSeconds - 4.62) : end, results[0].EndSeconds, 3);
    }

    [Theory]
    [InlineData(4.53, true)] // measured close to the line's own start: confirmed, re-timed
    [InlineData(5.5, false)] // not found near it: left as the aligner gave up on it
    public async Task ApplyAsync_ALineTheAlignerGaveUpOn_IsRetimedWhenTheSweepMeasuresIt(double wordStart, bool retimed)
    {
        var lines = new List<Line> { new("I know you've no reason to trust me.", 4.50, 6.1) };
        var results = new[] { new LineResult(4.50, 6.1, LineStatus.ShiftTooLarge) };
        var candidates = new List<SpeechToTextCheck.StartCandidate> { new(0, 4.52, 0) };
        var context = new SpeechStartRefiner.Context(MakeAudio(10, wordStart), _folder, Model("i", SpeechStartRefiner.HeardPastStartSeconds, new List<double>()));

        await SpeechStartRefiner.ApplyAsync(lines, results, candidates, context, new SubtitleRetimer.Options(), CancellationToken.None);

        Assert.Equal(retimed ? LineStatus.Retimed : LineStatus.ShiftTooLarge, results[0].Status);
        if (!retimed)
        {
            Assert.Equal(4.50, results[0].StartSeconds, 3);
        }
    }

    [Fact]
    public async Task ApplyAsync_WhenTheWordIsNeverHeard_FallsBackToTheOnePassRule()
    {
        var lines = new List<Line> { new("I know you've no reason to trust me.", 4.48, 6.1) };
        var results = new[] { new LineResult(4.62, 6.1, LineStatus.Retimed) };
        var candidates = new List<SpeechToTextCheck.StartCandidate> { new(0, 4.30, 0) };
        var context = new SpeechStartRefiner.Context(MakeAudio(10, 4.53), _folder, Model("sing", 0.05, new List<double>()));

        await SpeechStartRefiner.ApplyAsync(lines, results, candidates, context, new SubtitleRetimer.Options(), CancellationToken.None);

        // 0.32 s late by the heard time: the one-pass rule recovers it.
        Assert.Equal(4.30, results[0].StartSeconds, 3);
    }

    [Fact]
    public async Task ApplyAsync_WhenTheWordStartsOutsideTheSearch_DoesNotGuess()
    {
        var lines = new List<Line> { new("I know you've no reason to trust me.", 4.48, 6.1) };
        var results = new[] { new LineResult(4.40, 6.1, LineStatus.Retimed) };
        var candidates = new List<SpeechToTextCheck.StartCandidate> { new(0, 4.30, 0) };
        var context = new SpeechStartRefiner.Context(MakeAudio(10, 5.5), _folder, Model("i", 0.05, new List<double>()));

        await SpeechStartRefiner.ApplyAsync(lines, results, candidates, context, new SubtitleRetimer.Options(), CancellationToken.None);

        Assert.Equal(4.40, results[0].StartSeconds, 3);
    }

    [Theory]
    [InlineData("Yeah.", true)]
    [InlineData("Ye ah.", true)]
    [InlineData("job. Yeah?", true)]
    [InlineData("job. Ye ah", true)]
    [InlineData("a job. Yeah", false)]
    [InlineData("Thank you.", false)]
    [InlineData("", false)]
    public void StartsWith_AlsoFindsASplitWord(string heard, bool expected)
    {
        var words = heard.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select((w, i) => new SpeechToTextCheck.HeardWord(w, i * 0.2, (i * 0.2) + 0.1))
            .ToList();

        Assert.Equal(expected, SpeechStartRefiner.StartsWith(words, "yeah"));
    }

    [Theory]
    [InlineData(1.70)] // the model stopped hearing the word right at its voice
    [InlineData(1.78)] // ...or 0.08 s into it
    public void VoiceStart_FollowsTheVoiceBackFromTheCut(double cut)
    {
        // Noise, then a 180 Hz voice from 1.66 s.
        var random = new Random(1);
        var samples = new float[3 * Rate];
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (double)Rate;
            samples[i] = (float)(((random.NextDouble() - 0.5) * 0.02) + (t >= 1.66 ? 0.2 * Math.Sin(2 * Math.PI * 180 * t) : 0));
        }

        var fileName = Path.Combine(_folder, "voice.wav");
        SpeechStartRefiner.PcmWave.Write(fileName, samples, Rate);

        var start = SpeechStartRefiner.VoiceStart(SpeechStartRefiner.PcmWave.Open(fileName)!, cut);

        Assert.InRange(start!.Value, 1.57, 1.66);
    }

    [Theory]
    [InlineData(0.2, 1.85, 1.66, 1.74)] // as loud as the voice, like the "rr" in "Sorry": the walk goes on to the vowel
    [InlineData(0.005, 1.88, 1.80, 1.88)] // a near-silent gap is a pause: the voice after it is a word of its own
    public void VoiceStart_StepsOverALoudWeaklyVoicedStretch(double stretchAmplitude, double voiceAgain, double min, double max)
    {
        // Noise, a 180 Hz voice from 1.74 s, unpitched sound from 1.80 s, and the voice again.
        var random = new Random(1);
        var samples = new float[3 * Rate];
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (double)Rate;
            var voice = (t >= 1.74 && t < 1.80) || t >= voiceAgain ? 0.2 * Math.Sin(2 * Math.PI * 180 * t) : 0;
            var stretch = t >= 1.80 && t < voiceAgain ? (random.NextDouble() - 0.5) * 2 * stretchAmplitude : 0;
            samples[i] = (float)(((random.NextDouble() - 0.5) * 0.02) + voice + stretch);
        }

        var fileName = Path.Combine(_folder, "weak.wav");
        SpeechStartRefiner.PcmWave.Write(fileName, samples, Rate);

        var start = SpeechStartRefiner.VoiceStart(SpeechStartRefiner.PcmWave.Open(fileName)!, voiceAgain + 0.01);

        Assert.InRange(start!.Value, min, max);
    }

    [Fact]
    public void PcmWave_ReadsBackWhatWasWritten()
    {
        var fileName = Path.Combine(_folder, "roundtrip.wav");
        SpeechStartRefiner.PcmWave.Write(fileName, new[] { 0f, 0.5f, -0.5f, 0.25f }, Rate);

        var wave = SpeechStartRefiner.PcmWave.Open(fileName)!;
        var samples = wave.Read(1, 10);

        Assert.Equal(Rate, wave.SampleRate);
        Assert.Equal(new[] { 0.5f, -0.5f, 0.25f }, samples);
    }
}
