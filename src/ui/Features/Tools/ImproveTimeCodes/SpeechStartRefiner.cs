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
/// All the clips of one shift are put in one file, apart by silence, so the model runs once per
/// shift and not once per line.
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

    /// <summary>Silence between two clips in a file.</summary>
    internal const double GapSeconds = 1.0;

    /// <summary>A run's first word must be heard this close to where the full pass heard it.</summary>
    internal const double SearchSeconds = 0.5;

    /// <summary>Runs that must find the first word.</summary>
    internal const int MinRuns = 3;

    /// <summary>The runs' times for the first word must lie this close together.</summary>
    internal const double MaxSpreadSeconds = 0.08;

    /// <summary>
    /// Sets the start of each candidate the runs agree on. A start is not moved when the runs do
    /// not agree, or when the new start is too far from the line's own (see
    /// <see cref="SpeechToTextCheck.IsStartMoveAllowed"/>).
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

        var clipSeconds = LeadSeconds + TailSeconds;
        var clipSamples = (int)Math.Round(clipSeconds * wave.SampleRate);
        var gapSamples = (int)Math.Round(GapSeconds * wave.SampleRate);
        var extraSamples = (int)Math.Ceiling(Offsets.Max() * wave.SampleRate);

        // Every clip once, long enough for the largest shift.
        var clips = new List<(SpeechToTextCheck.StartCandidate Candidate, string FirstWord, int FromSample, float[] Samples)>();
        foreach (var candidate in candidates)
        {
            var firstWord = FirstWord(lines[candidate.Index].Text);
            if (firstWord.Length == 0)
            {
                continue;
            }

            var from = Math.Max(0, (int)Math.Round((candidate.HeardSeconds - LeadSeconds) * wave.SampleRate));
            clips.Add((candidate, firstWord, from, wave.Read(from, clipSamples + extraSamples)));
        }

        if (clips.Count == 0)
        {
            return;
        }

        var heard = clips.Select(_ => new List<double>()).ToArray();
        for (var run = 0; run < Offsets.Length; run++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var shift = (int)Math.Round(Offsets[run] * wave.SampleRate);
            var joined = new float[gapSamples + (clips.Count * (clipSamples + gapSamples))];
            for (var j = 0; j < clips.Count; j++)
            {
                var at = gapSamples + (j * (clipSamples + gapSamples));
                var source = clips[j].Samples;
                var length = Math.Max(0, Math.Min(clipSamples, source.Length - shift));
                Array.Copy(source, Math.Min(shift, source.Length), joined, at, length);
            }

            var fileName = Path.Combine(context.WorkFolder, $"se-start-check-{Guid.NewGuid():N}-{run}.wav");
            IReadOnlyList<SpeechToTextCheck.HeardWord>? words;
            try
            {
                PcmWave.Write(fileName, joined, wave.SampleRate);
                words = await context.Transcribe(fileName, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                TryDelete(fileName);
                TryDelete(Path.Combine(context.WorkFolder, Path.GetFileNameWithoutExtension(fileName) + "-words.srt"));
            }

            if (words == null)
            {
                continue;
            }

            for (var j = 0; j < clips.Count; j++)
            {
                var clipStart = (gapSamples + (j * (clipSamples + gapSamples))) / (double)wave.SampleRate;
                var audioStart = (clips[j].FromSample + shift) / (double)wave.SampleRate;
                if (FindWord(words, clips[j].FirstWord, clipStart, clipSeconds, audioStart, clips[j].Candidate.HeardSeconds) is { } time)
                {
                    heard[j].Add(time);
                }
            }
        }

        for (var j = 0; j < clips.Count; j++)
        {
            if (Agree(heard[j]) is not { } median)
            {
                continue;
            }

            var candidate = clips[j].Candidate;
            var heardAt = median - candidate.Bias;
            if (SpeechToTextCheck.IsStartMoveAllowed(lines[candidate.Index], results[candidate.Index], heardAt, options))
            {
                results[candidate.Index] = results[candidate.Index] with { StartSeconds = heardAt };
            }
        }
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
