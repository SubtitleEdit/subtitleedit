using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

/// <summary>
/// Measures where a line's first word starts by cutting the audio in front of it: a clip that
/// starts before the word lets speech-to-text hear the word, one that starts well into it does
/// not. The cut is moved forward and back (a binary search) to the last place the word is still
/// heard. That does not lean on the model's word times at all - Parakeet put an "I" 0.4 s early,
/// on a noise burst before it, while a clip cut there still heard "I".
///
/// The model still hears a word with its first few hundredths cut off, so the start is put
/// <see cref="HeardPastStartSeconds"/> before the last cut. Each clip is its own file with
/// silence round it and no VAD: several clips in one file carried words from one into the
/// next, and VAD put the words of a short clip 0.4 s late. A run takes well under a second;
/// lines are swept side by side. When a sweep does not settle a line, the one-pass rule decides.
/// </summary>
public static class SpeechStartRefiner
{
    /// <summary>Transcribes a 16 kHz mono 16-bit WAV file; null when it failed.</summary>
    public delegate Task<IReadOnlyList<SpeechToTextCheck.HeardWord>?> ClipTranscriber(string waveFileName, CancellationToken cancellationToken);

    /// <param name="AudioFileName">The whole audio as a 16-bit PCM WAV file - the one the heard words came from.</param>
    /// <param name="WorkFolder">Where the clip files are written (and deleted again).</param>
    /// <param name="Parallel">How many clips are transcribed at the same time.</param>
    /// <param name="Progress">Lines swept so far, and how many there are.</param>
    public sealed record Context(string AudioFileName, string WorkFolder, ClipTranscriber Transcribe, int Parallel = 1, IProgress<(int Done, int Total)>? Progress = null)
    {
        /// <summary>Release the speech model before any further forced alignment.</summary>
        public Action? OnClipsCompleted { get; init; }
    }

    /// <summary>The sweep looks this far round both the aligner's start and the heard one.</summary>
    internal const double SearchSeconds = 0.25;

    /// <summary>
    /// Audio after the latest cut - the first word and a little more. Longer is not better:
    /// with 1.2 s, running on into a noise burst, Parakeet heard nothing at all in a clip.
    /// </summary>
    internal const double ContextSeconds = 0.6;

    /// <summary>Silence before and after a clip.</summary>
    internal const double PadSeconds = 0.5;

    /// <summary>The sweep stops when the cut is known this closely.</summary>
    internal const double ResolutionSeconds = 0.02;

    /// <summary>
    /// How far into a word a cut may be and the word still be heard - measured on real speech
    /// with Parakeet: none for "I want", 0.05 s for "Yeah", 0.08 s for "I know", 0.12 s for "Why".
    /// Only used when the voice does not show where the word starts (see <see cref="VoiceStart"/>):
    /// then the larger end, as a start a little early is harmless and one late cuts off a sound.
    /// </summary>
    internal const double HeardPastStartSeconds = 0.1;

    /// <summary>The voice is looked for this close to the last cut that heard the word.</summary>
    internal const double VoiceNearCutSeconds = 0.04;

    /// <summary>
    /// The longest a voiced word start is followed back from that cut - a little more than the
    /// model ever heard past a start, so voice running on from the line before is not taken.
    /// </summary>
    internal const double MaxVoiceBackSeconds = 0.15;

    /// <summary>
    /// The start goes this much before the first clearly voiced window: a soft "y" or "w" glides
    /// in below the voicing threshold, and a subtitle a little early is harmless.
    /// </summary>
    internal const double VoiceLeadSeconds = 0.04;

    /// <summary>
    /// The longest stretch (50 ms) of weakly periodic sound inside a word that the walk back
    /// through the voice steps over - an "r" or "l" is voiced, but less clearly than a vowel.
    /// </summary>
    private const int MaxWeakVoiceFrames = 5;

    /// <summary>A weak stretch longer than one frame is only stepped over while it stays this close (dB) to the voice's level.</summary>
    private const double WeakVoiceLevelDb = 10;

    /// <summary>
    /// Sets the start of each candidate the sweep settles. Where it does not, the full pass's
    /// time may still recover a clipped start. Either way only within
    /// <see cref="SpeechToTextCheck.IsStartMoveAllowed"/>.
    /// </summary>
    public static async Task ApplyAsync(
        IReadOnlyList<SubtitleRetimer.Line> lines,
        SubtitleRetimer.LineResult[] results,
        IReadOnlyList<SpeechToTextCheck.StartCandidate> candidates,
        Context context,
        SubtitleRetimer.Options options,
        CancellationToken cancellationToken)
    {
        if (candidates.Count == 0)
        {
            return;
        }

        var wave = PcmWave.Open(context.AudioFileName);
        if (wave == null)
        {
            return;
        }

        using var gate = new SemaphoreSlim(Math.Max(1, context.Parallel));
        var done = 0;
        context.Progress?.Report((0, candidates.Count));
        var starts = await Task.WhenAll(candidates.Select(async candidate =>
        {
            var heardAt = candidate.HeardSeconds - candidate.Bias;
            var firstWord = FirstWord(lines[candidate.Index].Text);
            if (firstWord.Length == 0)
            {
                return (double?)null;
            }

            var aligned = results[candidate.Index].StartSeconds;
            var from = Math.Max(0, Math.Min(aligned, heardAt) - SearchSeconds);
            var to = Math.Max(aligned, heardAt) + SearchSeconds;
            var end = to + ContextSeconds;
            var start = await SweepAsync(wave, context, gate, firstWord, from, to, end, cancellationToken).ConfigureAwait(false);
            context.Progress?.Report((Interlocked.Increment(ref done), candidates.Count));
            return start;
        })).ConfigureAwait(false);

        context.OnClipsCompleted?.Invoke();
        for (var c = 0; c < candidates.Count; c++)
        {
            var index = candidates[c].Index;
            var swept = starts[c].HasValue;
            var start = starts[c] ?? candidates[c].HeardSeconds - candidates[c].Bias;

            // A line the aligner gave up on is only re-timed when the sweep measured its start -
            // and then also when that is close to where it was: the measurement confirms it.
            var gaveUp = results[index].Status == SubtitleRetimer.LineStatus.ShiftTooLarge;
            var confirmed = gaveUp && swept &&
                            Math.Abs(start - lines[index].StartSeconds) <= options.MaxShiftSeconds &&
                            start < results[index].EndSeconds - 0.1;
            if (confirmed || ((swept || !gaveUp) && SpeechToTextCheck.IsStartMoveAllowed(lines[index], results[index], start, options, swept)))
            {
                // An end that only travelled with the start travels on; one held for speech that
                // goes on was measured, and stays.
                var result = results[index];
                var travelled = options.AdjustEnd &&
                                Math.Abs(result.EndSeconds - (lines[index].EndSeconds + (result.StartSeconds - lines[index].StartSeconds))) < 0.001;
                results[index] = result with
                {
                    StartSeconds = start,
                    EndSeconds = travelled ? result.EndSeconds + (start - result.StartSeconds) : result.EndSeconds,
                    Status = gaveUp ? SubtitleRetimer.LineStatus.Retimed : result.Status,
                };
            }
        }
    }

    /// <summary>
    /// Where <paramref name="word"/> starts between <paramref name="from"/> and <paramref name="to"/>,
    /// or null when a cut at <paramref name="from"/> does not hear it or one at <paramref name="to"/>
    /// still does - then it does not start in between.
    /// </summary>
    internal static async Task<double?> SweepAsync(
        PcmWave wave,
        Context context,
        SemaphoreSlim gate,
        string word,
        double from,
        double to,
        double end,
        CancellationToken cancellationToken)
    {
        if (!await HearsFirstAsync(wave, context, gate, word, from, end, cancellationToken).ConfigureAwait(false) ||
            await HearsFirstAsync(wave, context, gate, word, to, end, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        // Heard at "from", not at "to": the last cut that still hears it lies in between.
        while (to - from > ResolutionSeconds)
        {
            var middle = (from + to) / 2;
            if (await HearsFirstAsync(wave, context, gate, word, middle, end, cancellationToken).ConfigureAwait(false))
            {
                from = middle;
            }
            else
            {
                to = middle;
            }
        }

        return Math.Max(0, VoiceStart(wave, from) ?? from - HeardPastStartSeconds);
    }

    /// <summary>
    /// Where the voice of a word starts, when the last cut that still heard the word,
    /// <paramref name="cut"/>, lies in it: the model hears a word cut 0 to 0.12 s into it, but
    /// a voiced word starts where its voicing does. Null when there is no voice at the cut - a
    /// word that starts with an "s" or "f", or speech the background drowns.
    /// </summary>
    internal static double? VoiceStart(PcmWave wave, double cut)
    {
        var from = Math.Max(0, cut - MaxVoiceBackSeconds - VoiceLeadSeconds);
        var samples = wave.Read((int)Math.Round(from * wave.SampleRate), (int)Math.Round((cut - from + VoiceNearCutSeconds + 0.05) * wave.SampleRate));
        bool IsVoiced(double t) => SpeechOnset.Voicing(samples, wave.SampleRate, t - from) >= SpeechOnset.VoicedThreshold;

        double? voiced = null;
        for (var t = cut - VoiceNearCutSeconds; t <= cut + VoiceNearCutSeconds + 1e-9; t += SpeechOnset.FrameSeconds)
        {
            if (IsVoiced(t))
            {
                voiced = t;
                break;
            }
        }

        if (voiced is not { } start)
        {
            return null;
        }

        // Back through the voice to where it begins. A single weak frame is stepped over; a longer
        // weak stretch only while it is as loud as the voice - the "rr" in "Sorry" - and only to
        // more voice, so a walk never ends in it.
        var voiceLevel = Level(start);
        while (true)
        {
            double? previous = null;
            var loud = true;
            for (var k = 1; k <= MaxWeakVoiceFrames + 1; k++)
            {
                var t = start - (k * SpeechOnset.FrameSeconds);
                if (t < cut - MaxVoiceBackSeconds - 1e-9)
                {
                    break;
                }

                if (IsVoiced(t))
                {
                    previous = k <= 2 || loud ? t : null;
                    break;
                }

                loud &= Level(t) >= voiceLevel - WeakVoiceLevelDb;
            }

            if (previous is not { } voicedBefore)
            {
                break;
            }

            start = voicedBefore;
            voiceLevel = Math.Max(voiceLevel, Level(start));
        }

        return start - VoiceLeadSeconds;

        double Level(double t)
        {
            var offset = Math.Clamp((int)Math.Round((t - from) * wave.SampleRate), 0, samples.Length);
            // Over the same window as the voicing, so a frame's level and its voicing describe the same sound.
            var length = Math.Min(samples.Length - offset, (int)Math.Round(SpeechOnset.VoicingWindowSeconds * wave.SampleRate));
            double sum = 0;
            for (var i = 0; i < length; i++)
            {
                sum += samples[offset + i] * samples[offset + i];
            }

            return 10.0 * Math.Log10((length > 0 ? sum / length : 0) + 1e-10);
        }
    }

    /// <summary>
    /// Whether a clip from <paramref name="cut"/> to <paramref name="end"/> is heard to start with
    /// <paramref name="word"/> - or with it second, after the tail of the word before.
    /// </summary>
    private static async Task<bool> HearsFirstAsync(
        PcmWave wave,
        Context context,
        SemaphoreSlim gate,
        string word,
        double cut,
        double end,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var from = (int)Math.Round(cut * wave.SampleRate);
        var length = (int)Math.Round(end * wave.SampleRate) - from;
        var pad = (int)Math.Round(PadSeconds * wave.SampleRate);
        var samples = wave.Read(from, length);
        var clip = new float[pad + samples.Length + pad];
        Array.Copy(samples, 0, clip, pad, samples.Length);

        IReadOnlyList<SpeechToTextCheck.HeardWord>? words;
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            words = await TranscribeAsync(context, clip, wave.SampleRate, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }

        return words != null && StartsWith(words, word);
    }

    /// <summary>
    /// Whether the heard words start with <paramref name="word"/>, perhaps after one other - also
    /// when the model split it, as Parakeet hears "Yeah" as "Ye ah".
    /// </summary>
    internal static bool StartsWith(IReadOnlyList<SpeechToTextCheck.HeardWord> words, string word)
    {
        var heard = words
            .OrderBy(w => w.StartSeconds)
            .Select(w => SpeechToTextCheck.Normalize(w.Word))
            .Where(w => w.Length > 0)
            .Take(4)
            .ToList();
        for (var first = 0; first < Math.Min(2, heard.Count); first++)
        {
            var joined = string.Empty;
            for (var k = first; k < heard.Count && joined.Length < word.Length; k++)
            {
                joined += heard[k];
                if (joined == word)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static async Task<IReadOnlyList<SpeechToTextCheck.HeardWord>?> TranscribeAsync(Context context, float[] samples, int sampleRate, CancellationToken cancellationToken)
    {
        var fileName = Path.Combine(context.WorkFolder, $"se-start-check-{Guid.NewGuid():N}.wav");
        try
        {
            PcmWave.Write(fileName, samples, sampleRate);
            return await context.Transcribe(fileName, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            TryDelete(fileName);
            TryDelete(Path.Combine(context.WorkFolder, Path.GetFileNameWithoutExtension(fileName) + "-words.srt"));
        }
    }

    private static string FirstWord(string text)
    {
        return SubtitleRetimer.GetSpokenText(text)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(SpeechToTextCheck.Normalize)
            .FirstOrDefault(w => w.Length > 0) ?? string.Empty;
    }

    private static void TryDelete(string fileName)
    {
        try
        {
            if (File.Exists(fileName))
            {
                File.Delete(fileName);
            }
        }
        catch
        {
            // A clip file left in the work folder does no harm.
        }
    }

    /// <summary>Reads stretches of a mono (or first-channel) 16-bit PCM WAV file, and writes one.</summary>
    internal sealed class PcmWave
    {
        private readonly string _fileName;
        private readonly long _dataOffset;
        private readonly long _dataLength;
        private readonly int _channels;

        private PcmWave(string fileName, long dataOffset, long dataLength, int channels, int sampleRate)
        {
            _fileName = fileName;
            _dataOffset = dataOffset;
            _dataLength = dataLength;
            _channels = channels;
            SampleRate = sampleRate;
        }

        public int SampleRate { get; }

        public static PcmWave? Open(string fileName)
        {
            try
            {
                using var stream = File.OpenRead(fileName);
                using var reader = new BinaryReader(stream);
                if (stream.Length < 44 || new string(reader.ReadChars(4)) != "RIFF")
                {
                    return null;
                }

                stream.Position = 12;
                int channels = 0, sampleRate = 0, bits = 0;
                while (stream.Position + 8 <= stream.Length)
                {
                    var id = new string(reader.ReadChars(4));
                    var size = reader.ReadInt32();
                    var body = stream.Position;
                    if (id == "fmt " && size >= 16)
                    {
                        reader.ReadInt16();
                        channels = reader.ReadInt16();
                        sampleRate = reader.ReadInt32();
                        reader.ReadInt32();
                        reader.ReadInt16();
                        bits = reader.ReadInt16();
                    }
                    else if (id == "data")
                    {
                        if (channels < 1 || sampleRate < 1000 || bits != 16)
                        {
                            return null;
                        }

                        // ffmpeg writes a data size of 0 or -1 when it streamed the file.
                        var length = size <= 0 || body + size > stream.Length ? stream.Length - body : size;
                        return new PcmWave(fileName, body, length, channels, sampleRate);
                    }

                    stream.Position = body + size + (size & 1);
                }

                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Samples from <paramref name="from"/> on - fewer, or none, past the end.</summary>
        public float[] Read(int from, int count)
        {
            var frameBytes = 2 * _channels;
            var available = (int)Math.Max(0, Math.Min(count, (_dataLength / frameBytes) - from));
            var samples = new float[available];
            if (available == 0)
            {
                return samples;
            }

            var bytes = new byte[available * frameBytes];
            using (var stream = File.OpenRead(_fileName))
            {
                stream.Position = _dataOffset + ((long)from * frameBytes);
                stream.ReadExactly(bytes);
            }

            for (var i = 0; i < available; i++)
            {
                samples[i] = BitConverter.ToInt16(bytes, i * frameBytes) / 32768f;
            }

            return samples;
        }

        public static void Write(string fileName, float[] samples, int sampleRate)
        {
            using var stream = File.Create(fileName);
            using var writer = new BinaryWriter(stream);
            var dataLength = samples.Length * 2;
            writer.Write("RIFF"u8);
            writer.Write(36 + dataLength);
            writer.Write("WAVE"u8);
            writer.Write("fmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(dataLength);
            foreach (var sample in samples)
            {
                writer.Write((short)Math.Clamp((int)Math.Round(sample * 32768f), short.MinValue, short.MaxValue));
            }
        }
    }
}
