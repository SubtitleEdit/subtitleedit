using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace UITests.Features.Video.TextToSpeech.Engines;

public class CloneOutputTailTests
{
    private const int Rate = 24000;

    [Fact]
    public void QuietDarkNoiseAfterTheSpeech_IsCutAfterTheHangover()
    {
        // A vowel at -6 dBFS, then 250 ms of hiss around 2 kHz at 35 dB under it - the Higgs tail.
        var speech = Tone(300, 1.0, Db(-6));
        var hiss = Band(1500, 2500, 0.25, Db(-41), seed: 1);
        var clip = Concat(speech, hiss);

        var keep = CloneOutputTail.FindKeepLength(clip, Rate);

        Assert.NotNull(keep);
        var expected = speech.Length + (int)(Rate * CloneOutputTail.HangoverSeconds);
        Assert.InRange(keep.Value, expected - Frame, expected + Frame);
    }

    [Fact]
    public void QuietBrightFinalConsonant_IsKept()
    {
        // A word-final "s": 120 ms of 5-7 kHz noise at 36 dB under the vowel, then 200 ms of
        // dark hiss. The cut has to come after the "s", not after the vowel.
        var speech = Tone(300, 1.0, Db(-6));
        var fricative = Band(5000, 7000, 0.12, Db(-42), seed: 2);
        var hiss = Band(1500, 2500, 0.2, Db(-41), seed: 3);
        var clip = Concat(speech, fricative, hiss);

        var keep = CloneOutputTail.FindKeepLength(clip, Rate);

        Assert.NotNull(keep);
        Assert.True(keep.Value >= speech.Length + fricative.Length,
            $"kept {keep.Value} samples, the fricative ends at {speech.Length + fricative.Length}");
    }

    [Fact]
    public void SpeechToTheEnd_IsLeftAlone()
    {
        Assert.Null(CloneOutputTail.FindKeepLength(Tone(300, 1.0, Db(-6)), Rate));
    }

    [Fact]
    public void Silence_IsLeftAlone()
    {
        Assert.Null(CloneOutputTail.FindKeepLength(new float[Rate], Rate));
        Assert.Null(CloneOutputTail.FindKeepLength(new float[10], Rate));
    }

    [Fact]
    public void Trim_FadesTheKeptEndToSilence()
    {
        var clip = Concat(Tone(300, 1.0, Db(-6)), Band(1500, 2500, 0.3, Db(-41), seed: 4));

        var trimmed = CloneOutputTail.Trim(new MusicAudio(Rate, 1, clip));

        Assert.NotNull(trimmed);
        Assert.True(trimmed.Samples.Length < clip.Length);
        Assert.Equal(0f, trimmed.Samples[^1], 6);
        var fade = (int)(Rate * CloneOutputTail.FadeSeconds);
        var beforeFade = trimmed.Samples.Length - fade - 1;
        Assert.Equal(clip[beforeFade], trimmed.Samples[beforeFade]);
    }

    [Fact]
    public void Centroid_SeparatesHissFromFricative()
    {
        var hiss = Band(1500, 2500, 0.02, 0.1f, seed: 5);
        var fricative = Band(5000, 7000, 0.02, 0.1f, seed: 6);

        Assert.True(CloneOutputTail.SpectralCentroidHz(hiss, 0, hiss.Length, Rate) < CloneOutputTail.BrightCentroidHz);
        Assert.True(CloneOutputTail.SpectralCentroidHz(fricative, 0, fricative.Length, Rate) > CloneOutputTail.BrightCentroidHz);
    }

    [Fact]
    public void TrimFile_ShortensTheWavInPlace_AndLeavesACleanEndingAlone()
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-clone-out-tail-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var noisy = Path.Combine(folder, "noisy.wav");
            new MusicAudio(Rate, 1, Concat(Tone(300, 1.0, Db(-6)), Band(1500, 2500, 0.3, Db(-41), seed: 7))).WritePcm16Wav(noisy);
            var clean = Path.Combine(folder, "clean.wav");
            new MusicAudio(Rate, 1, Tone(300, 1.0, Db(-6))).WritePcm16Wav(clean);
            var cleanBytes = File.ReadAllBytes(clean);

            var cutMs = CloneOutputTail.TrimFile(noisy, "Test engine");

            Assert.InRange(cutMs, 180, 260);
            Assert.InRange(MusicAudio.ReadWav(noisy).DurationSeconds, 1.05, 1.12);
            Assert.Equal(0, CloneOutputTail.TrimFile(clean, "Test engine"));
            Assert.Equal(cleanBytes, File.ReadAllBytes(clean));
            Assert.False(File.Exists(noisy + ".part.wav"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static int Frame => (int)(Rate * CloneOutputTail.FrameSeconds);

    private static float Db(double db) => (float)Math.Pow(10, db / 20);

    private static float[] Tone(double hz, double seconds, float amplitude)
    {
        var samples = new float[(int)(Rate * seconds)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = amplitude * (float)Math.Sin(2 * Math.PI * hz * i / Rate);
        }

        return samples;
    }

    /// <summary>Band-limited noise: 40 sines with random frequencies and phases, scaled to <paramref name="rms"/>.</summary>
    private static float[] Band(double lowHz, double highHz, double seconds, float rms, int seed)
    {
        var random = new Random(seed);
        var samples = new float[(int)(Rate * seconds)];
        const int partials = 40;
        for (var p = 0; p < partials; p++)
        {
            var hz = lowHz + random.NextDouble() * (highHz - lowHz);
            var phase = random.NextDouble() * 2 * Math.PI;
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] += (float)Math.Sin(2 * Math.PI * hz * i / Rate + phase);
            }
        }

        var current = Math.Sqrt(samples.Sum(s => (double)s * s) / samples.Length);
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)(samples[i] / current * rms);
        }

        return samples;
    }

    private static float[] Concat(params float[][] parts) => parts.SelectMany(p => p).ToArray();
}
