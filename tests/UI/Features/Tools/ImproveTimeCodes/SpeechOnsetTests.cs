using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

namespace UITests.Features.Tools.ImproveTimeCodes;

public class SpeechOnsetTests
{
    private const int Rate = 16000;

    /// <summary>Quiet noise with a loud tone in each given (start, end) range.</summary>
    private static float[] Make(double seconds, params (double Start, double End, double Amplitude)[] sounds)
    {
        var random = new Random(1);
        var samples = new float[(int)(seconds * Rate)];
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (double)Rate;
            var x = (random.NextDouble() - 0.5) * 0.004; // about -55 dB
            foreach (var (start, end, amplitude) in sounds)
            {
                if (t >= start && t < end)
                {
                    x += amplitude * Math.Sin(2 * Math.PI * 180 * t);
                }
            }

            samples[i] = (float)x;
        }

        return samples;
    }

    [Fact]
    public void LateStart_MovesBackToWhereTheSoundRises()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.80, 3.0, 0.1)), Rate);

        var onset = SpeechOnset.Find(levels, 1.92, 0);

        Assert.NotNull(onset);
        Assert.InRange(onset!.Value, 1.77, 1.81);
    }

    [Fact]
    public void LateStart_IncludesTheQuietSoundBeforeALouderVowel()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.72, 1.80, 0.008), (1.80, 3.0, 0.1)), Rate);

        Assert.InRange(SpeechOnset.Find(levels, 1.92, 0)!.Value, 1.70, 1.73);
    }

    [Fact]
    public void Spectrogram_RecoversAQuietLeadOverSteadyLowFrequencyNoise()
    {
        var samples = Make(4, (0, 4, 0.015), (1.80, 3.0, 0.2));
        for (var i = (int)(1.73 * Rate); i < (int)(1.80 * Rate); i++)
        {
            samples[i] += 0.0025f * (float)Math.Sin(2 * Math.PI * 1800 * i / Rate);
        }

        var levels = SpeechOnset.FromSamples(samples, Rate);
        var volumeOnly = new SpeechOnset.Levels(levels.Plain, levels.Bright);

        Assert.InRange(SpeechOnset.Find(volumeOnly, 1.92, 0)!.Value, 1.78, 1.81);
        Assert.InRange(SpeechOnset.Find(levels, 1.92, 0)!.Value, 1.71, 1.74);
    }

    [Fact]
    public void Spectrogram_RecoversAQuietLeadWhenTheStartIsEarly()
    {
        var samples = Make(4, (0, 4, 0.015), (1.80, 3.0, 0.2));
        for (var i = (int)(1.73 * Rate); i < (int)(1.80 * Rate); i++)
        {
            samples[i] += 0.0025f * (float)Math.Sin(2 * Math.PI * 1800 * i / Rate);
        }

        var levels = SpeechOnset.FromSamples(samples, Rate);
        var volumeOnly = new SpeechOnset.Levels(levels.Plain, levels.Bright);

        Assert.InRange(SpeechOnset.Find(volumeOnly, 1.60, 0)!.Value, 1.78, 1.81);
        Assert.InRange(SpeechOnset.Find(levels, 1.60, 0)!.Value, 1.71, 1.74);
    }

    [Fact]
    public void StartInAStopConsonantClosure_FollowsTheSoundBeforeIt()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.70, 1.85, 0.1), (1.87, 3.0, 0.1)), Rate);

        Assert.InRange(SpeechOnset.Find(levels, 1.86, 0)!.Value, 1.67, 1.71);
    }

    [Fact]
    public void StartInQuietAfterAClick_MovesLaterToTheSpeech()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.80, 1.81, 0.1), (1.88, 3.0, 0.1)), Rate);

        Assert.InRange(SpeechOnset.Find(levels, 1.82, 0)!.Value, 1.86, 1.88);
    }

    [Fact]
    public void EarlyStart_MovesForwardAcrossQuiet()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.80, 3.0, 0.1)), Rate);

        Assert.InRange(SpeechOnset.Find(levels, 1.72, 0)!.Value, 1.77, 1.81);
    }

    [Fact]
    public void QuietSpeechAtStart_IsKept()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.72, 1.80, 0.004), (1.80, 3.0, 0.1)), Rate);

        Assert.Null(SpeechOnset.Find(levels, 1.72, 0));
    }

    [Fact]
    public void IsolatedSoundAfterQuiet_IsSteppedOver()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.80, 1.81, 0.1), (1.88, 3.0, 0.1)), Rate);

        Assert.InRange(SpeechOnset.Find(levels, 1.72, 0)!.Value, 1.85, 1.89);
    }

    [Fact]
    public void IsolatedSoundAfterQuiet_WithNoSpeechNear_IsIgnored()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.80, 1.81, 0.1), (2.20, 3.0, 0.1)), Rate);

        Assert.Null(SpeechOnset.Find(levels, 1.72, 0));
    }

    [Fact]
    public void EarlyStart_FarFromTheSpeech_IsLeftAlone()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (2.10, 3.0, 0.1)), Rate);

        Assert.Null(SpeechOnset.Find(levels, 1.72, 0));
    }

    [Fact]
    public void VoiceEnd_FollowsTheVoice_ButNotAcrossAPause()
    {
        // A voice to 3.45 s, a pause, then the next speaker from 4.53 s.
        var levels = SpeechOnset.FromSamples(Make(6, (3.2, 3.45, 0.1), (4.53, 5.5, 0.1)), Rate);

        Assert.InRange(SpeechOnset.VoiceEnd(levels, 3.3, 4.62)!.Value, 3.42, 3.5);
        Assert.Equal(4.0, SpeechOnset.VoiceEnd(levels, 4.0, 4.62));
    }

    [Fact]
    public void VoiceEnd_WithoutTheAudio_IsUnknown()
    {
        var levels = new SpeechOnset.Levels(new float[100], new float[100]);

        Assert.Null(SpeechOnset.VoiceEnd(levels, 0.1, 0.5));
    }

    [Fact]
    public void RunningSpeech_WithNoQuietBefore_IsLeftAlone()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (0.5, 3.0, 0.1)), Rate);

        Assert.Null(SpeechOnset.Find(levels, 1.9, 0));
    }

    [Fact]
    public void NeverGoesBackPastTheSpeechBefore()
    {
        var levels = SpeechOnset.FromSamples(Make(4, (1.80, 3.0, 0.1)), Rate);

        Assert.Null(SpeechOnset.Find(levels, 1.92, 1.85));
    }

    [Fact]
    public void ShortDip_IsNotTakenForTheStart()
    {
        // A 10 ms break inside the word (a stop consonant) is passed over.
        var levels = SpeechOnset.FromSamples(Make(4, (1.70, 1.85, 0.1), (1.86, 3.0, 0.1)), Rate);

        var onset = SpeechOnset.Find(levels, 1.95, 0);

        Assert.NotNull(onset);
        Assert.InRange(onset!.Value, 1.67, 1.71);
    }

    [Fact]
    public void FlatAudio_SaysNothing()
    {
        var levels = SpeechOnset.FromSamples(Make(4), Rate);

        Assert.Null(SpeechOnset.Find(levels, 1.9, 0));
    }

    [Fact]
    public void ReadsAWaveFile()
    {
        var samples = Make(2, (1.0, 1.5, 0.1));
        var fileName = Path.Combine(Path.GetTempPath(), "se-onset-" + Guid.NewGuid() + ".wav");
        try
        {
            using (var writer = new BinaryWriter(File.Create(fileName)))
            {
                writer.Write("RIFF"u8.ToArray());
                writer.Write(36 + (samples.Length * 2));
                writer.Write("WAVEfmt "u8.ToArray());
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(Rate);
                writer.Write(Rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write("data"u8.ToArray());
                writer.Write(samples.Length * 2);
                foreach (var s in samples)
                {
                    writer.Write((short)(s * 32767));
                }
            }

            var levels = SpeechOnset.FromWaveFile(fileName);

            Assert.NotNull(levels);
            Assert.Equal(200, levels!.Count);
            Assert.InRange(SpeechOnset.Find(levels, 1.1, 0)!.Value, 0.97, 1.01);
        }
        finally
        {
            File.Delete(fileName);
        }
    }

    [Fact]
    public void NotAWaveFile_GivesNull()
    {
        Assert.Null(SpeechOnset.FromWaveFile(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid() + ".wav")));
    }
}
