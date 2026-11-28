using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

/// <summary>
/// Measures a line's start again with speech-to-text, more precisely than the one pass over the
/// whole audio could. A speech-to-text model puts words on its own frame grid (40-80 ms), so a
/// single word time can be off by most of a frame. Here the audio round each line in doubt is
/// cut out and transcribed a few times, each time shifted a little against that grid; the times
/// the runs give for the line's first word are only used when they agree, and then their median.
///
/// Each clip is its own file, with silence round it: several clips in one file made Parakeet drop
/// and repeat words and misplace the rest. A run on a few seconds of audio takes well under a
/// second. When the runs do not settle a line, the one-pass rule decides as before.
/// </summary>
public static class SpeechStartRefiner
{
    /// <summary>Transcribes a 16 kHz mono 16-bit WAV file; null when it failed.</summary>
    public delegate Task<IReadOnlyList<SpeechToTextCheck.HeardWord>?> ClipTranscriber(string waveFileName, CancellationToken cancellationToken);

    /// <param name="AudioFileName">The whole audio as a 16-bit PCM WAV file - the one the heard words came from.</param>
    /// <param name="WorkFolder">Where the clip files are written (and deleted again).</param>
    public sealed record Context(string AudioFileName, string WorkFolder, ClipTranscriber Transcribe);

    /// <summary>The shifts against the model's frame grid - spread over one 80 ms frame.</summary>
    internal static readonly double[] Offsets = { 0.0, 0.02, 0.04, 0.06 };

    /// <summary>Audio taken before where the first word was heard.</summary>
    internal const double LeadSeconds = 1.0;

    /// <summary>Audio taken after where the first word was heard - enough for a few words to give context.</summary>
    internal const double TailSeconds = 2.0;

    /// <summary>Silence before and after a clip.</summary>
    internal const double GapSeconds = 1.0;

    /// <summary>
    /// A run's first word must be heard this close to where the full pass heard it - the runs
    /// sharpen that time, they do not overrule it.
    /// </summary>
    internal const double SearchSeconds = 0.25;

    /// <summary>A clip that would start inside the word before starts this long before that word instead.</summary>
    internal const double BeforeWordSeconds = 0.2;

    /// <summary>The longest a clip reaches back for the word before.</summary>
    internal const double MaxLeadSeconds = 3.0;

    /// <summary>Runs that must find the first word.</summary>
    internal const int MinRuns = 3;

    /// <summary>The runs' times for the first word must lie this close together.</summary>
    internal const double MaxSpreadSeconds = 0.08;

    /// <summary>
    /// Sets the start of each candidate the runs agree on. Where they do not, the full pass's
    /// time may still recover a clipped start. Either way only within
    /// <see cref="SpeechToTextCheck.IsStartMoveAllowed"/>.
    /// </summary>
    public static async Task ApplyAsync(
        IReadOnlyList<SubtitleRetimer.Line> lines,
        SubtitleRetimer.LineResult[] results,
        IReadOnlyList<SpeechToTextCheck.StartCandidate> candidates,
        Context context,
        SubtitleRetimer.Options options,
        CancellationToken cancellationToken,
        IReadOnlyList<SpeechToTextCheck.HeardWord>? heardWords = null)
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

        var gapSamples = (int)Math.Round(GapSeconds * wave.SampleRate);
        var extraSamples = (int)Math.Ceiling(Offsets.Max() * wave.SampleRate);
        var heardStarts = heardWords?.OrderBy(w => w.StartSeconds).ToList() ?? new List<SpeechToTextCheck.HeardWord>();

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var times = new List<double>();
            var firstWord = FirstWord(lines[candidate.Index].Text);
            if (firstWord.Length > 0)
            {
                var from = Math.Max(0, (int)Math.Round(ClipStart(candidate.HeardSeconds, heardStarts) * wave.SampleRate));
                var length = (int)Math.Round((candidate.HeardSeconds + TailSeconds) * wave.SampleRate) - from;
                var samples = wave.Read(from, length + extraSamples);
                foreach (var offset in Offsets)
                {
                    var shift = (int)Math.Round(offset * wave.SampleRate);
                    var clip = new float[gapSamples + length + gapSamples];
                    Array.Copy(samples, Math.Min(shift, samples.Length), clip, gapSamples, Math.Max(0, Math.Min(length, samples.Length - shift)));

                    var words = await TranscribeAsync(context, clip, wave.SampleRate, cancellationToken).ConfigureAwait(false);
                    var audioStart = (from + shift) / (double)wave.SampleRate;
                    if (words != null &&
                        FindWord(words, firstWord, GapSeconds, length / (double)wave.SampleRate, audioStart, candidate.HeardSeconds) is { } time)
                    {
                        times.Add(time);
                    }
                }
            }

            var median = Agree(times);
            var refined = median.HasValue;
            var heardAt = (median ?? candidate.HeardSeconds) - candidate.Bias;
            if (SpeechToTextCheck.IsStartMoveAllowed(lines[candidate.Index], results[candidate.Index], heardAt, options, refined))
            {
                results[candidate.Index] = results[candidate.Index] with { StartSeconds = heardAt };
            }
        }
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

    /// <summary>
    /// Where the clip for a word heard at <paramref name="heardSeconds"/> starts: a second before
    /// it - or, when that is inside the word before, just before that word. A clip that starts in
    /// the middle of a word has the model drop the word and misplace the next one.
    /// </summary>
    internal static double ClipStart(double heardSeconds, IReadOnlyList<SpeechToTextCheck.HeardWord> heardWords)
    {
        var cut = heardSeconds - LeadSeconds;
        var start = cut;
        foreach (var word in heardWords)
        {
            if (word.StartSeconds < cut && word.EndSeconds > cut)
            {
                start = Math.Min(start, Math.Max(heardSeconds - MaxLeadSeconds, word.StartSeconds - BeforeWordSeconds));
            }
        }

        return Math.Max(0, start);
    }

    /// <summary>The median of the runs' times, or null when too few found the word or they disagree.</summary>
    internal static double? Agree(List<double> times)
    {
        if (times.Count < MinRuns)
        {
            return null;
        }

        var sorted = times.OrderBy(t => t).ToList();
        if (sorted[^1] - sorted[0] > MaxSpreadSeconds)
        {
            return null;
        }

        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2.0;
    }

    /// <summary>
    /// Where in the audio a run heard <paramref name="word"/> in the clip that starts at
    /// <paramref name="clipStart"/> in the run's file - the one nearest to where the full pass
    /// heard it - or null.
    /// </summary>
    internal static double? FindWord(
        IReadOnlyList<SpeechToTextCheck.HeardWord> words,
        string word,
        double clipStart,
        double clipSeconds,
        double audioStart,
        double expectedSeconds)
    {
        double? best = null;
        foreach (var w in words)
        {
            if (w.StartSeconds < clipStart || w.StartSeconds >= clipStart + clipSeconds ||
                SpeechToTextCheck.Normalize(w.Word) != word)
            {
                continue;
            }

            var time = audioStart + (w.StartSeconds - clipStart);
            if (Math.Abs(time - expectedSeconds) <= SearchSeconds &&
                (best == null || Math.Abs(time - expectedSeconds) < Math.Abs(best.Value - expectedSeconds)))
            {
                best = time;
            }
        }

        return best;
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
