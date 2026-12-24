using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <summary>
/// The format of 32-bit float audio from ffmpeg ("-c:a pcm_f32le -f wav"), and the WAV header it
/// came with - written back unchanged, that tells ffmpeg the same rate and speaker layout again.
/// </summary>
public sealed record PcmFormat(int SampleRate, int Channels, uint ChannelMask, byte[] Header)
{
    private const uint FrontCenter = 0x4;
    private const uint Lfe = 0x8;

    // Left/right speakers that belong together: front, back, front of center and side.
    private static readonly (uint Left, uint Right)[] SpeakerPairs = { (0x1, 0x2), (0x10, 0x20), (0x40, 0x80), (0x200, 0x400) };

    public int BytesPerFrame => Channels * sizeof(float);

    public static async Task<PcmFormat> ReadHeaderAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new List<byte>();
        async Task<byte[]> Read(int count)
        {
            var bytes = new byte[count];
            await stream.ReadExactlyAsync(bytes, cancellationToken);
            header.AddRange(bytes);
            return bytes;
        }

        await Read(12); // "RIFF", size, "WAVE"
        int channels = 0, sampleRate = 0;
        uint mask = 0;
        while (true)
        {
            var chunk = await Read(8);
            var id = System.Text.Encoding.ASCII.GetString(chunk, 0, 4);
            if (id == "data")
            {
                break;
            }

            var size = BinaryPrimitives.ReadInt32LittleEndian(chunk.AsSpan(4));
            if (size is < 0 or > 1_000_000)
            {
                throw new InvalidDataException("Unexpected WAV header");
            }

            var body = await Read(size + (size & 1));
            if (id == "fmt ")
            {
                channels = BinaryPrimitives.ReadInt16LittleEndian(body.AsSpan(2));
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(4));
                mask = size >= 24 ? BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(20)) : 0;
            }
        }

        if (channels <= 0 || sampleRate <= 0)
        {
            throw new InvalidDataException("No audio format in the WAV header");
        }

        return new PcmFormat(sampleRate, channels, mask, header.ToArray());
    }

    /// <summary>
    /// The channels to separate together: left/right pairs, and the rest on their own. The low
    /// frequency channel is left out - there is no speech in it.
    /// </summary>
    public List<int[]> GetChannelGroups()
    {
        var speakers = GetSpeakers();
        if (speakers.Count == 0)
        {
            return Channels == 2
                ? new List<int[]> { new[] { 0, 1 } }
                : Enumerable.Range(0, Channels).Select(p => new[] { p }).ToList();
        }

        var groups = new List<int[]>();
        for (var i = 0; i < speakers.Count; i++)
        {
            var pair = SpeakerPairs.FirstOrDefault(p => p.Left == speakers[i]);
            var right = pair.Right == 0 ? -1 : speakers.IndexOf(pair.Right);
            if (right >= 0)
            {
                groups.Add(new[] { i, right });
            }
            else if (speakers[i] != Lfe && !groups.Any(p => p.Contains(i)))
            {
                groups.Add(new[] { i });
            }
        }

        return groups;
    }

    /// <summary>Where to put a voice when the sound itself does not tell: the center, else the front.</summary>
    public int[] GetVoiceChannels()
    {
        var center = GetSpeakers().IndexOf(FrontCenter);
        return center >= 0 ? new[] { center } : GetChannelGroups()[0];
    }

    private List<uint> GetSpeakers()
    {
        var speakers = Enumerable.Range(0, 32).Select(p => 1u << p).Where(p => (ChannelMask & p) != 0).ToList();
        return speakers.Count == Channels ? speakers : new List<uint>();
    }
}

/// <summary>Interleaved float samples.</summary>
public sealed class PcmBuffer
{
    public PcmBuffer(float[] samples, int channels)
    {
        Samples = samples;
        Channels = channels;
    }

    public float[] Samples { get; }
    public int Channels { get; }
    public int Frames => Samples.Length / Channels;

    public static async Task<PcmBuffer> ReadRawAsync(string fileName, int channels, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(fileName, cancellationToken);
        var samples = new float[bytes.Length / (sizeof(float) * channels) * channels];
        bytes.AsSpan(0, samples.Length * sizeof(float)).CopyTo(MemoryMarshal.AsBytes(samples.AsSpan()));
        return new PcmBuffer(samples, channels);
    }

    public Task WriteRawAsync(string fileName, CancellationToken cancellationToken) =>
        File.WriteAllBytesAsync(fileName, MemoryMarshal.AsBytes(Samples.AsSpan()).ToArray(), cancellationToken);
}

/// <summary>New audio for one stretch of the track.</summary>
/// <param name="StartFrame">Where it goes in the whole track.</param>
/// <param name="Samples">What to add, interleaved.</param>
/// <param name="OriginalGain">How much of the original to keep, for each frame.</param>
public sealed record AudioPatch(long StartFrame, float[] Samples, float[] OriginalGain)
{
    public long EndFrame => StartFrame + OriginalGain.Length;
}

/// <summary>Puts the patches into audio that streams by, so a whole film never has to be in memory.</summary>
public sealed class AudioPatcher
{
    private readonly List<AudioPatch> _patches;
    private readonly int _channels;
    private long _position;

    public AudioPatcher(IEnumerable<AudioPatch> patches, int channels)
    {
        _patches = patches.OrderBy(p => p.StartFrame).ToList();
        _channels = channels;
    }

    public void Process(Span<float> samples)
    {
        var frames = samples.Length / _channels;
        foreach (var patch in _patches)
        {
            if (patch.StartFrame >= _position + frames)
            {
                break;
            }

            var from = Math.Max(patch.StartFrame, _position);
            var to = Math.Min(patch.EndFrame, _position + frames);
            for (var frame = from; frame < to; frame++)
            {
                var patchFrame = (int)(frame - patch.StartFrame);
                var target = (int)(frame - _position) * _channels;
                for (var channel = 0; channel < _channels; channel++)
                {
                    samples[target + channel] = (samples[target + channel] * patch.OriginalGain[patchFrame]) +
                                                patch.Samples[(patchFrame * _channels) + channel];
                }
            }
        }

        _position += frames;
    }
}
