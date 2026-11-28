using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using static Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes.SubtitleRetimer;

namespace UITests.Features.Tools.ImproveTimeCodes;

public class SpeechStartRefinerTests : IDisposable
{
    private const int Rate = 16000;
    private const double Frame = 0.08;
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

    private string MakeAudio(double seconds)
    {
        var fileName = Path.Combine(_folder, "audio.wav");
        SpeechStartRefiner.PcmWave.Write(fileName, new float[(int)(seconds * Rate)], Rate);
        return fileName;
    }

    /// <summary>
    /// A speech-to-text model on an 80 ms frame grid: hears each line's first word where it is
    /// really said, snapped down to the frame it falls in - so one run is off by up to 80 ms.
    /// The refiner runs every shift of a clip before the next clip, each clip in its own file.
    /// </summary>
    private static SpeechStartRefiner.ClipTranscriber FrameGridModel(IReadOnlyList<(string Word, double Seconds)> said, List<string> files)
    {
        return (fileName, _) =>
        {
            var call = files.Count;
            files.Add(fileName);
            var (word, seconds) = said[call / SpeechStartRefiner.Offsets.Length];
            var shift = SpeechStartRefiner.Offsets[call % SpeechStartRefiner.Offsets.Length];
            var audioStart = Math.Round((seconds - SpeechStartRefiner.LeadSeconds) * Rate) / Rate + shift;
            var inFile = SpeechStartRefiner.GapSeconds + (seconds - audioStart);
            var snapped = Math.Floor(inFile / Frame) * Frame;
            var words = new List<SpeechToTextCheck.HeardWord> { new(word, snapped, snapped + 0.2) };
            return Task.FromResult<IReadOnlyList<SpeechToTextCheck.HeardWord>?>(words);
        };
    }

    [Theory]
    [InlineData(20.0, 20.25)] // aligner late: start moved earlier
    [InlineData(20.3, 20.0)] // aligner early: start moved later
    public async Task ApplyAsync_SetsTheStart_FromAgreeingShiftedRuns(double said, double aligned)
    {
        var lines = new List<Line> { new("Bring him inside, it is cold.", 20.1, 22.5) };
        var results = new[] { new LineResult(aligned, 22.5, LineStatus.Retimed) };
        var candidates = new List<SpeechToTextCheck.StartCandidate> { new(0, said, 0) };
        var files = new List<string>();
        var context = new SpeechStartRefiner.Context(MakeAudio(30), _folder, FrameGridModel(new[] { ("Bring", said) }, files));

        await SpeechStartRefiner.ApplyAsync(lines, results, candidates, context, new SubtitleRetimer.Options(), CancellationToken.None);

        Assert.Equal(SpeechStartRefiner.Offsets.Length, files.Count);
        Assert.InRange(results[0].StartSeconds, said - 0.045, said + 0.005);
        Assert.All(files, f => Assert.False(File.Exists(f)));
    }

    [Fact]
    public async Task ApplyAsync_EachClip_IsRunInItsOwnFiles()
    {
        var lines = new List<Line> { new("Bring him inside.", 10.1, 12), new("Out looking for the dog.", 20.1, 22) };
        var results = new[] { new LineResult(10.3, 12, LineStatus.Retimed), new LineResult(20.3, 22, LineStatus.Retimed) };
        var candidates = new List<SpeechToTextCheck.StartCandidate> { new(0, 10.0, 0), new(1, 20.0, 0) };
        var files = new List<string>();
        var context = new SpeechStartRefiner.Context(MakeAudio(30), _folder, FrameGridModel(new[] { ("Bring", 10.0), ("Out", 20.0) }, files));

        await SpeechStartRefiner.ApplyAsync(lines, results, candidates, context, new SubtitleRetimer.Options(), CancellationToken.None);

        Assert.Equal(2 * SpeechStartRefiner.Offsets.Length, files.Distinct().Count());
        Assert.InRange(results[0].StartSeconds, 9.955, 10.005);
        Assert.InRange(results[1].StartSeconds, 19.955, 20.005);
    }

    [Theory]
    [InlineData(20.15, 20.15)] // a little late: one coarse time does not move it
    [InlineData(20.3, 20.0)] // clearly late: the full pass's time recovers it
    [InlineData(19.7, 19.7)] // early: one coarse time never moves a start later
    public async Task ApplyAsync_WhenTheRunsDoNotHearTheWord_FallsBackToTheOnePassRule(double aligned, double expected)
    {
        var lines = new List<Line> { new("Bring him inside.", 20.1, 22) };
        var results = new[] { new LineResult(aligned, 22, LineStatus.Retimed) };
        var candidates = new List<SpeechToTextCheck.StartCandidate> { new(0, 20.0, 0) };
        var context = new SpeechStartRefiner.Context(MakeAudio(30), _folder, FrameGridModel(new[] { ("Sing", 20.0) }, new List<string>()));

        await SpeechStartRefiner.ApplyAsync(lines, results, candidates, context, new SubtitleRetimer.Options(), CancellationToken.None);

        Assert.Equal(expected, results[0].StartSeconds, 3);
    }

    [Fact]
    public void ClipStart_NeverCutsIntoTheWordBefore()
    {
        // "Yeah?" runs from 3.06 to 4.10: a cut a second before "I" at 4.18 would split it.
        var heard = new List<SpeechToTextCheck.HeardWord> { new("job.", 2.26, 2.98), new("Yeah?", 3.06, 4.10), new("I", 4.18, 4.5) };

        Assert.Equal(2.86, SpeechStartRefiner.ClipStart(4.18, heard), 3);
        Assert.Equal(3.26, SpeechStartRefiner.ClipStart(4.26, new List<SpeechToTextCheck.HeardWord> { new("job.", 2.26, 2.98) }), 3);
    }

    [Fact]
    public void Agree_NeedsEnoughRunsCloseTogether()
    {
        Assert.Null(SpeechStartRefiner.Agree(new List<double> { 1.0, 1.02 }));
        Assert.Null(SpeechStartRefiner.Agree(new List<double> { 1.0, 1.02, 1.2 }));
        Assert.Equal(1.03, SpeechStartRefiner.Agree(new List<double> { 1.0, 1.02, 1.04, 1.06 })!.Value, 3);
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
