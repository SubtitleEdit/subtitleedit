using Nikse.SubtitleEdit.UiLogic.Common;
using System;
using System.IO;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

/// <summary>
/// Finds where speech really starts near a start a forced aligner gave, from the audio level.
///
/// A CTC aligner puts a line's start on its own frame grid (20-80 ms) and where it first
/// recognised a letter - wav2vec2 often a tenth to a third of a second after the voice has
/// started. The audio level can locate the rise more precisely. A start in quiet can
/// also move later when a sustained rise follows and the lead-in is quiet even at a lower threshold.
/// </summary>
public static class SpeechOnset
{
    /// <summary>Length of one level frame.</summary>
    public const double FrameSeconds = 0.01;

    /// <summary>The furthest a start is moved back to the rise of the sound.</summary>
    public const double MaxEarlierSeconds = 0.4;

    /// <summary>Quiet this long (20 ms) before a sound makes it the start of the speech.</summary>
    private const int QuietFrames = 2;

    /// <summary>The furthest (250 ms) a start in quiet is moved later, to where the speech begins.</summary>
    private const int MaxLaterFrames = 25;

    /// <summary>Quiet this long (50 ms) after a start, even at the soft level, before it is moved later.</summary>
    private const int MinQuietLeadFrames = 5;

    /// <summary>Loud frames (50 ms) that must follow a later start, so a click or a breath is not taken for it.</summary>
    private const int MinSoundFrames = 5;

    /// <summary>The longest soft consonant taken in front of the voice.</summary>
    private const int MaxLeadFrames = 12;

    /// <summary>
    /// The level of a stretch of audio, in dB per <see cref="FrameSeconds"/>: of the plain signal,
    /// and of the signal with its high frequencies lifted, so a soft "s", "f" or "h" that starts a
    /// word counts as sound too.
    /// </summary>
    public sealed class Levels
    {
        public Levels(float[] plain, float[] bright, float[]? samples = null, int sampleRate = 0)
        {
            Plain = plain;
            Bright = bright;
            Samples = samples;
            SampleRate = sampleRate;
        }

        public float[] Plain { get; }
        public float[] Bright { get; }

        /// <summary>The audio itself, for <see cref="VoiceEnd"/>; null when only the levels are known.</summary>
        public float[]? Samples { get; }

        public int SampleRate { get; }
        public int Count => Plain.Length;
    }

    /// <summary>Reads a 16-bit PCM WAV file; null when it is not one.</summary>
    public static Levels? FromWaveFile(string fileName)
    {
        try
        {
            if (!File.Exists(fileName))
            {
                return null;
            }

            var bytes = File.ReadAllBytes(fileName);
            if (bytes.Length < 44 || bytes[0] != 'R' || bytes[1] != 'I' || bytes[2] != 'F' || bytes[3] != 'F')
            {
                return null;
            }

            var channels = 0;
            var sampleRate = 0;
            var bits = 0;
            var position = 12;
            while (position + 8 <= bytes.Length)
            {
                var id = System.Text.Encoding.ASCII.GetString(bytes, position, 4);
                var size = BitConverter.ToInt32(bytes, position + 4);
                var body = position + 8;
                if (id == "fmt " && size >= 16 && body + 16 <= bytes.Length)
                {
                    channels = BitConverter.ToInt16(bytes, body + 2);
                    sampleRate = BitConverter.ToInt32(bytes, body + 4);
                    bits = BitConverter.ToInt16(bytes, body + 14);
                }
                else if (id == "data")
                {
                    if (channels < 1 || sampleRate < 1000 || bits != 16)
                    {
                        return null;
                    }

                    // ffmpeg writes a data size of 0 or -1 when it streamed the file.
                    var length = size <= 0 || body + size > bytes.Length ? bytes.Length - body : size;
                    var count = length / 2 / channels;
                    var samples = new float[count];
                    for (var i = 0; i < count; i++)
                    {
                        samples[i] = BitConverter.ToInt16(bytes, body + (i * channels * 2)) / 32768f;
                    }

                    return FromSamples(samples, sampleRate);
                }

                position = body + size + (size & 1);
            }

            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static Levels FromSamples(float[] samples, int sampleRate)
    {
        var frameLength = Math.Max(1, (int)Math.Round(sampleRate * FrameSeconds));
        var count = samples.Length / frameLength;
        var plain = new float[count];
        var bright = new float[count];
        var previous = 0f;
        for (var f = 0; f < count; f++)
        {
            double sum = 0;
            double sumBright = 0;
            var offset = f * frameLength;
            for (var i = 0; i < frameLength; i++)
            {
                var x = samples[offset + i];
                var y = x - (0.97f * previous); // pre-emphasis: lifts the high frequencies
                previous = x;
                sum += x * x;
                sumBright += y * y;
            }

            plain[f] = ToDb(sum / frameLength);
            bright[f] = ToDb(sumBright / frameLength);
        }

        return new Levels(plain, bright, samples, sampleRate);
    }

    /// <summary>A stretch this periodic (normalised autocorrelation at the pitch) is voice - background stayed below 0.35.</summary>
    internal const double VoicedThreshold = 0.45;

    /// <summary>Unvoiced this long ends the voice - longer than a "t" or "s" inside a word.</summary>
    internal const double MaxVoiceGapSeconds = 0.15;

    internal const double VoicingWindowSeconds = 0.04;

    /// <summary>
    /// Where the voice that is going on at <paramref name="fromSeconds"/> stops, looking no further
    /// than <paramref name="toSeconds"/>; <paramref name="fromSeconds"/> itself when no voice goes
    /// on there (within <see cref="MaxVoiceGapSeconds"/>), and null when the audio is not known. Voice that only starts after a pause belongs
    /// to the next speech, so it does not count. Voicing - the pitch of a voice - stands out from
    /// steady noise and music where the level does not.
    /// </summary>
    public static double? VoiceEnd(Levels levels, double fromSeconds, double toSeconds)
    {
        if (levels.Samples == null || levels.SampleRate <= 0)
        {
            return null;
        }

        var lastVoiced = fromSeconds;
        var found = false;
        for (var t = fromSeconds; t < toSeconds && t - lastVoiced <= MaxVoiceGapSeconds; t += FrameSeconds)
        {
            if (Voicing(levels.Samples, levels.SampleRate, t) >= VoicedThreshold)
            {
                lastVoiced = t;
                found = true;
            }
        }

        return found ? Math.Min(toSeconds, lastVoiced + VoicingWindowSeconds) : fromSeconds;
    }

    /// <summary>The normalised autocorrelation at the best lag for a 60-400 Hz pitch, in a 40 ms window from <paramref name="seconds"/>.</summary>
    internal static double Voicing(float[] samples, int sampleRate, double seconds)
    {
        var from = (int)Math.Round(seconds * sampleRate);
        var length = (int)Math.Round(VoicingWindowSeconds * sampleRate);
        if (from < 0 || from + length > samples.Length)
        {
            return 0;
        }

        double mean = 0;
        for (var i = 0; i < length; i++)
        {
            mean += samples[from + i];
        }

        mean /= length;
        var best = 0.0;
        for (var lag = sampleRate / 400; lag < sampleRate / 60 && lag < length; lag++)
        {
            double ab = 0, aa = 0, bb = 0;
            for (var i = 0; i + lag < length; i++)
            {
                var a = samples[from + i] - mean;
                var b = samples[from + i + lag] - mean;
                ab += a * b;
                aa += a * a;
                bb += b * b;
            }

            if (aa > 0 && bb > 0)
            {
                best = Math.Max(best, ab / Math.Sqrt(aa * bb));
            }
        }

        return best;
    }

    private static float ToDb(double meanSquare) => (float)(10.0 * Math.Log10(meanSquare + 1e-10));

    /// <summary>
    /// Where the speech that the aligner placed at <paramref name="startSeconds"/> starts, or null
    /// when the level cannot tell. Times are relative to the start of <paramref name="levels"/>.
    /// </summary>
    /// <param name="earliestSeconds">
    /// Never go back past this - the end of the speech before, as far as it is known.
    /// </param>
    public static double? Find(Levels levels, double startSeconds, double earliestSeconds)
    {
        // The voice decides where the speech starts; the lifted highs only add a soft consonant
        // in front of it - on their own they also hear breaths, clicks and hiss.
        var plain = Track.Make(levels.Plain, startSeconds);
        if (plain == null)
        {
            return null;
        }

        var bright = Track.Make(levels.Bright, startSeconds);
        var start = (int)Math.Round(startSeconds / FrameSeconds);
        if (start < 0 || start >= levels.Count)
        {
            return null;
        }

        var earliest = Math.Max(0, Math.Max(start - (int)Math.Round(MaxEarlierSeconds / FrameSeconds), (int)Math.Ceiling(earliestSeconds / FrameSeconds)));
        // An aligner start in a short break inside the word (the closure before a "p" or "t")
        // belongs to the sound just before it - when that sound lasted, as a click in front of
        // quiet does not.
        if (!plain.IsSound(start))
        {
            for (var offset = 1; offset <= QuietFrames && start - offset >= earliest; offset++)
            {
                if (plain.IsSound(start - offset))
                {
                    if (LastsBack(plain, bright, start - offset, MinSoundFrames))
                    {
                        start -= offset;
                    }

                    break;
                }
            }
        }

        if (!plain.IsSound(start))
        {
            // A start too early, in the quiet: the soft first sound may again only show in the spectrum.
            if (FindLater(plain, bright, start, earliest) is not { } later)
            {
                return null;
            }

            later -= FindSpectralLead(levels, later, earliest);
            return Math.Max(earliestSeconds, Math.Max(0, (later - 1) * FrameSeconds));
        }

        // Back to where the sound rose out of quiet, never through a short dip.
        var onset = start;
        while (true)
        {
            if (onset - QuietFrames < earliest)
            {
                return null; // no quiet before it - running speech, or music
            }

            var quiet = true;
            for (var k = 1; k <= QuietFrames; k++)
            {
                quiet &= !plain.IsSound(onset - k);
            }

            if (quiet)
            {
                break;
            }

            onset--;
        }

        // A quiet first sound may show up only in the softer level or the lifted highs.
        // Require it to be attached to the louder speech and short enough to be a lead-in.
        var lead = 0;
        while (onset - lead - 1 >= earliest && lead <= MaxLeadFrames &&
               !IsQuiet(plain, bright, onset - lead - 1))
        {
            lead++;
        }

        var levelLead = lead <= MaxLeadFrames ? lead : 0;
        onset -= Math.Max(levelLead, FindSpectralLead(levels, onset, earliest));

        // The level crosses the line a little after the sound has begun.
        return Math.Max(earliestSeconds, Math.Max(0, (onset - 1) * FrameSeconds));
    }

    // Compare each 10 ms spectrum to the nearby background in the same frequency band.
    // The bands above 500 Hz can reveal a quiet consonant over bass or a steady rumble.
    private static int FindSpectralLead(Levels levels, int onset, int earliest)
    {
        if (levels.Samples is not { } samples || levels.SampleRate < 10000 ||
            onset - MaxLeadFrames < 15)
        {
            return 0;
        }

        int[] bandEdges = { 500, 1200, 2500, 4500 };
        var frameLength = (int)Math.Round(levels.SampleRate * FrameSeconds);
        var fftSize = 1;
        while (fftSize < frameLength)
        {
            fftSize *= 2;
        }

        var fft = new RealFFT(fftSize);
        var spectrum = new double[fftSize];
        var window = Enumerable.Range(0, frameLength)
            .Select(i => 0.5 * (1 - Math.Cos(2 * Math.PI * i / frameLength))).ToArray();
        var referenceEnd = onset - MaxLeadFrames;
        var referenceStart = Math.Max(0, referenceEnd - 25);
        var powers = new double[bandEdges.Length - 1, onset - referenceStart];
        for (var frame = referenceStart; frame < onset; frame++)
        {
            for (var i = 0; i < frameLength; i++)
            {
                spectrum[i] = samples[frame * frameLength + i] * window[i];
            }

            Array.Clear(spectrum, frameLength, fftSize - frameLength);
            fft.ComputeForward(spectrum);
            for (var band = 0; band < bandEdges.Length - 1; band++)
            {
                var low = (bandEdges[band] * fftSize + levels.SampleRate - 1) / levels.SampleRate;
                var high = (bandEdges[band + 1] * fftSize + levels.SampleRate - 1) / levels.SampleRate;
                for (var bin = low; bin < high; bin++)
                {
                    var real = spectrum[bin * 2];
                    var imaginary = spectrum[bin * 2 + 1];
                    powers[band, frame - referenceStart] += real * real + imaginary * imaginary;
                }
            }
        }

        var reference = new double[referenceEnd - referenceStart];
        var longest = 0;
        for (var band = 0; band < bandEdges.Length - 1; band++)
        {
            for (var i = 0; i < reference.Length; i++)
            {
                reference[i] = powers[band, i];
            }

            Array.Sort(reference);
            var threshold = 8 * Math.Max(1e-8, reference[reference.Length * 3 / 4]);
            var lead = 0;
            while (onset - lead - 1 >= Math.Max(earliest, referenceEnd) &&
                   powers[band, onset - lead - 1 - referenceStart] > threshold)
            {
                lead++;
            }

            // Ignore isolated spikes and changes that already occupy the entire look-back.
            if (lead >= 3 && lead < MaxLeadFrames)
            {
                longest = Math.Max(longest, lead);
            }
        }

        return longest;
    }

    /// <summary>
    /// A start the aligner put in the quiet before the speech: moved later to where sustained
    /// sound begins, or null when there is no clear quiet lead-in or no sustained sound near.
    /// A short sound on its own - a click, a lip smack - is stepped over. Returns the first frame of the sound.
    /// </summary>
    private static int? FindLater(Track plain, Track? bright, int start, int earliest)
    {
        if (start < earliest)
        {
            return null;
        }

        var limit = start + MaxLaterFrames;
        var onset = start;
        var minQuiet = MinQuietLeadFrames;
        while (true)
        {
            var quietFrom = onset;
            while (onset <= limit && IsQuiet(plain, bright, onset))
            {
                onset++;
            }

            if (onset > limit || onset - quietFrom < minQuiet)
            {
                return null;
            }

            // Allow a quiet consonant or a rising vowel before the louder part.
            var soundFrames = 0;
            var frame = onset;
            for (; frame < onset + MaxLeadFrames && !IsQuiet(plain, bright, frame); frame++)
            {
                if (plain.IsSound(frame))
                {
                    soundFrames++;
                }
            }

            if (soundFrames >= MinSoundFrames)
            {
                return onset;
            }

            // Too short to be the speech: look on past it, behind a quiet of its own.
            onset = frame;
            minQuiet = QuietFrames;
        }
    }

    /// <summary>Whether the sound at <paramref name="frame"/> goes back at least <paramref name="frames"/> frames without a quiet one.</summary>
    private static bool LastsBack(Track plain, Track? bright, int frame, int frames)
    {
        for (var k = 0; k < frames; k++)
        {
            if (IsQuiet(plain, bright, frame - k))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsQuiet(Track plain, Track? bright, int frame)
        => !plain.IsSoftSound(frame) && bright?.IsSound(frame) != true;

    /// <summary>One level track, with the quiet and loud levels round a start measured.</summary>
    private sealed class Track
    {
        private readonly float[] _levels;
        private readonly float _threshold;
        private readonly float _softThreshold;

        private Track(float[] levels, float threshold, float softThreshold)
        {
            _levels = levels;
            _threshold = threshold;
            _softThreshold = softThreshold;
        }

        public bool IsSound(int frame) => frame >= 0 && frame < _levels.Length && _levels[frame] >= _threshold;

        public bool IsSoftSound(int frame) => frame >= 0 && frame < _levels.Length && _levels[frame] >= _softThreshold;

        /// <summary>Null when speech does not stand out clearly from the quiet round it.</summary>
        public static Track? Make(float[] levels, double startSeconds)
        {
            var start = (int)Math.Round(startSeconds / FrameSeconds);
            if (levels.Length == 0 || start < 0 || start >= levels.Length)
            {
                return null;
            }

            // The quiet: the low end of the level over a few seconds round the start.
            var from = Math.Max(0, start - 200);
            var to = Math.Min(levels.Length, start + 200);
            var floor = Percentile(levels, from, to, 0.1);

            // The speech: the loud end of the first second from the start (or just before it).
            var peak = Percentile(levels, Math.Max(0, start - 10), Math.Min(levels.Length, start + 100), 0.9);
            var contrast = peak - floor;
            if (contrast < 15)
            {
                return null;
            }

            return new Track(levels, floor + Math.Max(9f, contrast * 0.4f), floor + Math.Max(6f, contrast * 0.2f));
        }

        private static float Percentile(float[] levels, int from, int to, double share)
        {
            var sorted = levels.Skip(from).Take(to - from).OrderBy(v => v).ToArray();
            return sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * share))];
        }
    }
}
