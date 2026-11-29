using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Media;
using System;
using System.IO;
using System.Numerics;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;

/// <summary>
/// Cuts the hiss a voice-cloning model writes after the last word of a clip.
/// </summary>
/// <remarks>
/// Higgs Audio v3 emits noise codes in its last 5-7 frames before the end-of-audio token, which
/// decodes to a 200-300 ms rising hiss around 2 kHz after the speech (see
/// <see cref="CloneReferenceTail"/>). Preparing the reference makes it rarer but not gone, and
/// SE's silence trim (peak - 40 dB) leaves it, because it sits at about peak - 35 dB. Level alone
/// cannot separate it from a final consonant - a word-final "s" or "t" is about as loud - but
/// brightness can: those sit at 4-7 kHz, the hiss around 2 kHz.
/// <para>
/// So a 20 ms frame counts as speech when it is within <see cref="SpeechBelowPeakDb"/> of the
/// peak, or within <see cref="BrightBelowPeakDb"/> with a spectral centroid of at least
/// <see cref="BrightCentroidHz"/>. Everything later than <see cref="HangoverSeconds"/> after the
/// last speech frame is dropped, the kept hangover fading out over its last
/// <see cref="FadeSeconds"/>. Measured on 24 Danish Higgs clips (four NST voices, six lines): 18
/// trimmed, median cut 260 ms, and Parakeet heard every final word the same as before.
/// </para>
/// </remarks>
public static class CloneOutputTail
{
    public const double FrameSeconds = 0.02;
    public const double SpeechBelowPeakDb = 30.0;
    public const double BrightBelowPeakDb = 42.0;
    public const double BrightCentroidHz = 3500.0;
    public const double HangoverSeconds = 0.08;
    public const double FadeSeconds = 0.04;

    /// <summary>
    /// How many sample frames of <paramref name="mono"/> to keep, or null when there is no tail
    /// to cut (no speech found, or the speech runs to within the hangover of the end).
    /// </summary>
    public static int? FindKeepLength(float[] mono, int sampleRate)
    {
        var frame = (int)(sampleRate * FrameSeconds);
        if (frame <= 0 || mono.Length < frame)
        {
            return null;
        }

        var peak = 0f;
        foreach (var s in mono)
        {
            var a = Math.Abs(s);
            if (a > peak)
            {
                peak = a;
            }
        }

        if (peak <= 0f)
        {
            return null;
        }

        var peakDb = 20 * Math.Log10(peak);
        var frames = mono.Length / frame;
        for (var i = frames - 1; i >= 0; i--)
        {
            if (!IsSpeechFrame(mono, i * frame, frame, sampleRate, peakDb))
            {
                continue;
            }

            var keep = (i + 1) * frame + (int)(sampleRate * HangoverSeconds);
            return keep < mono.Length ? keep : null;
        }

        return null;
    }

    /// <summary>
    /// The clip without its trailing noise, the last <see cref="FadeSeconds"/> faded out; null
    /// when nothing is cut.
    /// </summary>
    public static MusicAudio? Trim(MusicAudio audio)
    {
        var keep = FindKeepLength(audio.ToMono(), audio.SampleRate);
        if (keep == null)
        {
            return null;
        }

        var channels = audio.Channels;
        var samples = new float[keep.Value * channels];
        Array.Copy(audio.Samples, samples, samples.Length);

        var fade = Math.Min(keep.Value, (int)(audio.SampleRate * FadeSeconds));
        for (var f = 0; f < fade; f++)
        {
            var gain = 1f - (float)(f + 1) / fade;
            var baseIndex = (keep.Value - fade + f) * channels;
            for (var c = 0; c < channels; c++)
            {
                samples[baseIndex + c] *= gain;
            }
        }

        return new MusicAudio(audio.SampleRate, channels, samples);
    }

    /// <summary>
    /// Trims <paramref name="fileName"/> in place. Best effort: a file that cannot be read or
    /// written is left as it was.
    /// </summary>
    /// <returns>Milliseconds cut, 0 when nothing was.</returns>
    public static int TrimFile(string fileName, string enginePrefix)
    {
        try
        {
            var audio = MusicAudio.ReadWav(fileName);
            var trimmed = Trim(audio);
            if (trimmed == null)
            {
                return 0;
            }

            var partFileName = fileName + ".part.wav";
            trimmed.WritePcm16Wav(partFileName);
            File.Move(partFileName, fileName, overwrite: true);

            var cutMs = (int)Math.Round((audio.DurationSeconds - trimmed.DurationSeconds) * 1000);
            Se.WriteToolsLog($"{enginePrefix}: cut {cutMs} ms of trailing noise from '{Path.GetFileName(fileName)}'");
            return cutMs;
        }
        catch (Exception ex)
        {
            Se.LogError(ex, $"{enginePrefix}: could not trim trailing noise from '{fileName}'; keeping it as is");
            return 0;
        }
    }

    private static bool IsSpeechFrame(float[] mono, int start, int length, int sampleRate, double peakDb)
    {
        var sum = 0.0;
        for (var i = 0; i < length; i++)
        {
            var s = mono[start + i];
            sum += s * s;
        }

        var levelDb = 20 * Math.Log10(Math.Sqrt(sum / length) + 1e-9) - peakDb;
        if (levelDb >= -SpeechBelowPeakDb)
        {
            return true;
        }

        return levelDb >= -BrightBelowPeakDb && SpectralCentroidHz(mono, start, length, sampleRate) >= BrightCentroidHz;
    }

    /// <summary>Magnitude-weighted mean frequency of one Hann-windowed frame.</summary>
    internal static double SpectralCentroidHz(float[] mono, int start, int length, int sampleRate)
    {
        var size = 1;
        while (size < length)
        {
            size <<= 1;
        }

        var buffer = new Complex[size];
        for (var i = 0; i < length; i++)
        {
            var window = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (length - 1));
            buffer[i] = new Complex(mono[start + i] * window, 0);
        }

        Fft(buffer);

        double weighted = 0, total = 0;
        for (var k = 0; k <= size / 2; k++)
        {
            var magnitude = buffer[k].Magnitude;
            weighted += magnitude * k * sampleRate / size;
            total += magnitude;
        }

        return total > 0 ? weighted / total : 0;
    }

    private static void Fft(Complex[] data)
    {
        var n = data.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (data[i], data[j]) = (data[j], data[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var angle = -2 * Math.PI / len;
            var wLen = new Complex(Math.Cos(angle), Math.Sin(angle));
            for (var i = 0; i < n; i += len)
            {
                var w = Complex.One;
                for (var j = 0; j < len / 2; j++)
                {
                    var u = data[i + j];
                    var v = data[i + j + len / 2] * w;
                    data[i + j] = u + v;
                    data[i + j + len / 2] = u - v;
                    w *= wLen;
                }
            }
        }
    }
}
