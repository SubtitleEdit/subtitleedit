using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.UiLogic.Common;

namespace Nikse.SubtitleEdit.Logic.Media;

/// <summary>
/// http://soundfile.sapp.org/doc/WaveFormat
/// </summary>
public class WaveHeader2
{
    private const int ConstantHeaderSize = 20;
    public const int AudioFormatPcm = 1;
    public const int AudioFormatIeeeFloat = 3;
    private const int AudioFormatExtensible = 0xFFFE;

    // Bytes 2-15 of a SubFormat GUID on the KSDATAFORMAT base
    // (xxxxxxxx-0000-0010-8000-00AA00389B71), whose first two bytes are the wrapped format tag.
    private static readonly byte[] KsDataFormatBaseGuidTail =
        { 0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71 };

    public string ChunkId { get; private set; }
    public uint ChunkSize { get; private set; }
    public string Format { get; private set; }
    public string FmtId { get; private set; }
    public int FmtChunkSize { get; private set; }

    /// <summary>
    /// 1 = PCM (uncompressed)
    /// 0x0101 = IBM mu-law format
    /// 0x0102 = IBM a-law format
    /// 0x0103 = IBM AVC Adaptive Differential Pulse Code Modulation format
    /// 0xFFFE = WAVE_FORMAT_EXTENSIBLE, Determined by SubFormat
    /// </summary>
    public int AudioFormat { get; private set; }

    /// <summary>
    /// True when the file's format tag was WAVE_FORMAT_EXTENSIBLE and <see cref="AudioFormat"/>
    /// holds the unwrapped SubFormat tag. Consumers that hand the file to an external tool with
    /// a stricter WAV reader can use this to normalize the file first.
    /// </summary>
    public bool IsExtensibleFormat { get; private set; }

    public int NumberOfChannels { get; private set; }

    /// <summary>
    /// Number of samples per second
    /// </summary>
    public int SampleRate { get; private set; }

    /// <summary>
    /// Should be SampleRate * BlockAlign
    /// </summary>
    public int ByteRate { get; private set; }

    /// <summary>
    /// 8 bytes per block (32 bit); 6 bytes per block (24 bit); 4 bytes per block (16 bit)
    /// </summary>
    public int BlockAlign { get; private set; }

    public int BitsPerSample { get; private set; }

    public string DataId { get; private set; }

    /// <summary>
    /// Size of sound data
    /// </summary>
    public uint DataChunkSize { get; private set; }

    public int DataStartPosition { get; private set; }

    public WaveHeader2(Stream stream)
    {
        stream.Position = 0;

        // Read constant header
        Span<byte> buffer = stackalloc byte[ConstantHeaderSize];
        int bytesRead = stream.Read(buffer);
        if (bytesRead < buffer.Length)
        {
            throw new InvalidDataException("Stream is too small");
        }

        // Parse constant header - use Span slicing to avoid array indexing
        ChunkId = Encoding.UTF8.GetString(buffer.Slice(0, 4));
        ChunkSize = BitConverter.ToUInt32(buffer.Slice(4));
        Format = Encoding.UTF8.GetString(buffer.Slice(8, 4));
        FmtId = Encoding.UTF8.GetString(buffer.Slice(12, 4));
        FmtChunkSize = BitConverter.ToInt32(buffer.Slice(16));

        // Every size in this header comes straight off disk, and a waveform cache file left
        // half-written by a crash (#14751) has garbage in it. Sizing an allocation from an
        // unchecked field is how a corrupt cache turns into a multi-hundred-megabyte array and
        // a frozen UI, so each one is bounded by the bytes the file actually has before it is
        // used. 16 is the smallest legal fmt chunk and the last field read below sits at 14..15.
        if (FmtChunkSize < 16 || ConstantHeaderSize + (long)FmtChunkSize + 8 > stream.Length)
        {
            throw new InvalidDataException(
                $"Invalid wave header: fmt chunk size {FmtChunkSize} does not fit in a {stream.Length} byte stream.");
        }

        // Read fmt chunk - allocate only if needed (usually 16-18 bytes, max ~40)
        Span<byte> fmtBuffer = FmtChunkSize <= 128
            ? stackalloc byte[FmtChunkSize]
            : new byte[FmtChunkSize];
        _ = stream.Read(fmtBuffer);

        // Parse fmt chunk. The format tag is unsigned - read as a signed short, WAVE_FORMAT_EXTENSIBLE
        // (0xFFFE) would arrive as -2 and match nothing.
        AudioFormat = BitConverter.ToUInt16(fmtBuffer);
        NumberOfChannels = BitConverter.ToInt16(fmtBuffer.Slice(2));
        SampleRate = BitConverter.ToInt32(fmtBuffer.Slice(4));
        ByteRate = BitConverter.ToInt32(fmtBuffer.Slice(8));
        BlockAlign = BitConverter.ToInt16(fmtBuffer.Slice(12));
        BitsPerSample = BitConverter.ToInt16(fmtBuffer.Slice(14));

        // WAVE_FORMAT_EXTENSIBLE only says "the real tag is in the SubFormat GUID", whose first two
        // bytes hold it. ffmpeg writes this form for more than two channels and for 24-bit, so
        // without unwrapping it a perfectly ordinary 24-bit or 5.1 wav looks unreadable.
        // Layout after wBitsPerSample: cbSize (16), wValidBitsPerSample (18), dwChannelMask (20),
        // SubFormat GUID (24). Only a GUID on the KSDATAFORMAT base is a wrapped format tag - a
        // vendor GUID that merely starts with 0x0001 must not be misread as PCM.
        if (AudioFormat == AudioFormatExtensible && fmtBuffer.Length >= 40 &&
            fmtBuffer.Slice(26, 14).SequenceEqual(KsDataFormatBaseGuidTail))
        {
            AudioFormat = BitConverter.ToUInt16(fmtBuffer.Slice(24));
            IsExtensibleFormat = true;
        }

        // Read data chunk header
        Span<byte> dataHeader = stackalloc byte[8];
        stream.Position = ConstantHeaderSize + FmtChunkSize;
        _ = stream.Read(dataHeader);

        DataId = Encoding.UTF8.GetString(dataHeader.Slice(0, 4));
        DataChunkSize = BitConverter.ToUInt32(dataHeader.Slice(4));
        DataStartPosition = ConstantHeaderSize + FmtChunkSize + 8;

        // Search for 'data' chunk if not found immediately
        long currentPos = ConstantHeaderSize + FmtChunkSize;
        while (DataId != "data" && currentPos + DataChunkSize + 16 < stream.Length)
        {
            currentPos += DataChunkSize + 8;
            stream.Position = currentPos;
            _ = stream.Read(dataHeader);

            DataId = Encoding.UTF8.GetString(dataHeader.Slice(0, 4));
            DataChunkSize = BitConverter.ToUInt32(dataHeader.Slice(4));
            DataStartPosition = (int)currentPos + 8;
        }

        // A truncated file still declares the full data size - the peak writer emits the header
        // with the final sample count up front and streams the samples after it, so a crash
        // mid-write leaves a header promising bytes that never landed. Cap the promise at what
        // is really there: the peaks that survived still load, and nothing sizes an array from
        // a number the file cannot back.
        var availableDataBytes = Math.Max(0, stream.Length - DataStartPosition);
        if (DataChunkSize > availableDataBytes)
        {
            DataChunkSize = (uint)availableDataBytes;
        }

        // BlockAlign below divides LengthInSamples, and LengthInSeconds divides by BytesPerSecond;
        // a zeroed-out fmt chunk would make both a divide-by-zero deep inside a peak load.
        if (NumberOfChannels <= 0 || BitsPerSample <= 0)
        {
            throw new InvalidDataException(
                $"Invalid wave header: {NumberOfChannels} channel(s), {BitsPerSample} bits per sample.");
        }

        // Recalculate BlockAlign (older versions wrote incorrect values)
        BlockAlign = BytesPerSample * NumberOfChannels;
    }

    public int BytesPerSample
    {
        get
        {
            // round up to the next byte (20 bit WAVs are like 24 bit WAVs with the 4 least significant bits unused)
            return (BitsPerSample + 7) / 8;
        }
    }

    public long BytesPerSecond
    {
        get
        {
            return (long)SampleRate * BlockAlign;
        }
    }

    public double LengthInSeconds
    {
        get
        {
            return (double)DataChunkSize / BytesPerSecond;
        }
    }

    public long LengthInSamples
    {
        get
        {
            return DataChunkSize / BlockAlign;
        }
    }

    internal static void WriteHeader(Stream toStream, int sampleRate, int numberOfChannels, int bitsPerSample, int sampleCount)
    {
        const int headerSize = 44;
        int bytesPerSample = (bitsPerSample + 7) / 8;
        int blockAlign = numberOfChannels * bytesPerSample;
        int byteRate = sampleRate * blockAlign;
        int dataSize = sampleCount * bytesPerSample * numberOfChannels;
        byte[] header = new byte[headerSize];
        WriteStringToByteArray(header, 0, "RIFF");
        WriteInt32ToByteArray(header, 4, headerSize + dataSize - 8); // size of RIFF chunk's data
        WriteStringToByteArray(header, 8, "WAVE");
        WriteStringToByteArray(header, 12, "fmt ");
        WriteInt32ToByteArray(header, 16, 16); // size of fmt chunk's data
        WriteInt16ToByteArray(header, 20, 1); // format, 1 = PCM
        WriteInt16ToByteArray(header, 22, numberOfChannels);
        WriteInt32ToByteArray(header, 24, sampleRate);
        WriteInt32ToByteArray(header, 28, byteRate);
        WriteInt16ToByteArray(header, 32, blockAlign);
        WriteInt16ToByteArray(header, 34, bitsPerSample);
        WriteStringToByteArray(header, 36, "data");
        WriteInt32ToByteArray(header, 40, dataSize);
        toStream.Write(header, 0, headerSize);
    }

    private static void WriteInt16ToByteArray(byte[] headerData, int index, int value)
    {
        byte[] buffer = BitConverter.GetBytes((short)value);
        Buffer.BlockCopy(buffer, 0, headerData, index, buffer.Length);
    }

    private static void WriteInt32ToByteArray(byte[] headerData, int index, int value)
    {
        byte[] buffer = BitConverter.GetBytes(value);
        Buffer.BlockCopy(buffer, 0, headerData, index, buffer.Length);
    }

    private static void WriteStringToByteArray(byte[] headerData, int index, string value)
    {
        byte[] buffer = Encoding.ASCII.GetBytes(value);
        Buffer.BlockCopy(buffer, 0, headerData, index, buffer.Length);
    }
}

/// <summary>
/// Writes a waveform/spectrogram cache file through a temp file in the same folder, so the
/// destination only ever exists complete.
/// </summary>
/// <remarks>
/// Both cache formats put their length up front and stream the payload after it, so writing
/// straight to the destination means a crash (or a full disk, or a killed process) leaves a
/// file whose header promises far more than it holds - and since the load path only checks
/// that the file *exists*, that ruin is then re-read on every single open of the same video,
/// forever (#14751). Renaming a finished temp file over the destination is atomic on both
/// NTFS and POSIX, so an interrupted write leaves the old cache - or no cache - but never a
/// half-written one.
/// </remarks>
internal static class WaveCacheFile
{
    /// <summary>Suffix of the in-progress file; the cleanup in settings globs it away too.</summary>
    internal const string TempSuffix = ".tmp";

    internal static void Write(string filePath, Action<Stream> writeContent)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // Deliberately deterministic rather than unique: a crash can only ever strand one temp
        // file per cached video, and the next extraction of that video reuses the same name.
        // It also keeps the temp file beside the destination, which is what lets the move be a
        // rename instead of a cross-volume copy.
        var tempFilePath = filePath + TempSuffix;
        try
        {
            using (var stream = File.Create(tempFilePath))
            {
                writeContent(stream);
            }

            File.Move(tempFilePath, filePath, true);
        }
        catch
        {
            try
            {
                File.Delete(tempFilePath);
            }
            catch
            {
                // ignore - a stranded temp file is overwritten by the next run
            }

            throw;
        }
    }
}

public class WavePeakData2 : IWavePeakSource
{
    public WavePeakData2(int sampleRate, IList<WavePeak2> peaks)
    {
        SampleRate = sampleRate;
        LengthInSeconds = (double)peaks.Count / sampleRate;
        Peaks = peaks;
        CalculateHighestPeak();
    }

    public int SampleRate { get; private set; }

    public double LengthInSeconds { get; private set; }

    public IList<WavePeak2> Peaks { get; private set; }

    public int HighestPeak { get; private set; }

    /// <summary>
    /// True for the flat stand-in made by <see cref="CreatePlaceholder"/>: it only gives the
    /// timeline a time scale (so subtitles, ruler and cursor can be drawn and edited before any
    /// audio is extracted) and holds no audio - nothing should be drawn from or measured on it.
    /// </summary>
    public bool IsPlaceholder { get; private set; }

    /// <summary>
    /// Silent in-memory peaks covering <paramref name="totalSeconds"/>, used when the waveform is
    /// not generated (auto-generate off) so the timeline still shows the subtitles (#16710).
    /// Never written to the cache: a cached placeholder would load as a real waveform on the next
    /// open and stop the real one from ever being generated.
    /// </summary>
    public static WavePeakData2 CreatePlaceholder(double totalSeconds)
    {
        var peaksPerSecond = Math.Max(1, Se.Settings.Waveform.WaveformMinimumSampleRate);
        var count = (int)Math.Ceiling(Math.Max(1, totalSeconds) * peaksPerSecond);
        return new WavePeakData2(peaksPerSecond, new WavePeak2[count]) { IsPlaceholder = true };
    }

    /// <summary>
    /// Returns a Span over the underlying peak storage so hot loops can skip the
    /// IList&lt;T&gt; interface dispatch. Supports the two concrete types currently in
    /// use (List&lt;WavePeak2&gt; and WavePeak2[]); falls back to copying for any other
    /// IList implementation.
    /// </summary>
    public ReadOnlySpan<WavePeak2> AsSpan()
    {
        if (Peaks is WavePeak2[] array)
        {
            return array;
        }

        if (Peaks is List<WavePeak2> list)
        {
            return CollectionsMarshal.AsSpan(list);
        }

        var copy = new WavePeak2[Peaks.Count];
        Peaks.CopyTo(copy, 0);
        return copy;
    }

    private void CalculateHighestPeak()
    {
        HighestPeak = CalculateHighestPeak(AsSpan());
    }

    /// <summary>
    /// max(|Max|, |Min|) over all peaks. Runs in the constructor, i.e. on every peak load and
    /// every peak generation - millions of peaks for a long video - so it works on the raw
    /// shorts (a <see cref="WavePeak2"/> is exactly two shorts) with a SIMD min/max reduction
    /// instead of enumerating through the IList indirection per peak.
    /// </summary>
    internal static int CalculateHighestPeak(ReadOnlySpan<WavePeak2> peaks)
    {
        var shorts = MemoryMarshal.Cast<WavePeak2, short>(peaks);
        var highest = 0;
        var i = 0;

        if (Vector.IsHardwareAccelerated && shorts.Length >= Vector<short>.Count)
        {
            var maxVec = new Vector<short>(short.MinValue);
            var minVec = new Vector<short>(short.MaxValue);
            var lastBlockStart = shorts.Length - Vector<short>.Count;
            for (; i <= lastBlockStart; i += Vector<short>.Count)
            {
                var v = new Vector<short>(shorts.Slice(i));
                maxVec = Vector.Max(maxVec, v);
                minVec = Vector.Min(minVec, v);
            }

            // Fold the lanes in int space: -(int)short.MinValue is 32768, matching what the
            // scalar Math.Abs((int)value) produced before.
            for (var lane = 0; lane < Vector<short>.Count; lane++)
            {
                int mx = maxVec[lane];
                if (mx > highest)
                {
                    highest = mx;
                }

                int mn = -(int)minVec[lane];
                if (mn > highest)
                {
                    highest = mn;
                }
            }
        }

        for (; i < shorts.Length; i++)
        {
            int v = shorts[i];
            var abs = v >= 0 ? v : -v;
            if (abs > highest)
            {
                highest = abs;
            }
        }

        return highest;
    }

    /// <summary>
    /// The cached peaks of a video, or null when none have been generated (or the cache file
    /// cannot be read). For tools opened while the main window's layout has no waveform.
    /// </summary>
    public static WavePeakData2? TryFromCache(string videoFileName, int trackNumber = -1)
    {
        if (string.IsNullOrEmpty(videoFileName))
        {
            return null;
        }

        try
        {
            var peakFileName = WavePeakGenerator2.GetPeakWaveFileName(videoFileName, trackNumber);
            return File.Exists(peakFileName) ? FromDisk(peakFileName) : null;
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Reading cached waveform peaks failed");
            return null;
        }
    }

    public static WavePeakData2 FromDisk(string peakFileName)
    {
        using (var peakGenerator = new WavePeakGenerator2(peakFileName))
        {
            return peakGenerator.LoadPeaks();
        }
    }

    public static WavePeakData2 FromStream(Stream stream)
    {
        using (var peakGenerator = new WavePeakGenerator2(stream))
        {
            return peakGenerator.LoadPeaks();
        }
    }
}

public class SpectrogramData2 : IDisposable
{
    // Sanity bounds for the metadata read back from a cache file - see LoadFromBinaryFile.
    private const int MaxFftSize = 65536;
    private const int MaxImageWidth = 65536;

    private string? _loadFromFilePath;
    private float[]? _rawSamples;

    public SpectrogramData2(int fftSize, int imageWidth, double sampleDuration, IList<SKBitmap> images)
    {
        FftSize = fftSize;
        ImageWidth = imageWidth;
        SampleDuration = sampleDuration;
        Images = images;
    }

    internal SpectrogramData2(int fftSize, int imageWidth, double sampleDuration, float[] rawSamples)
    {
        FftSize = fftSize;
        ImageWidth = imageWidth;
        SampleDuration = sampleDuration;
        _rawSamples = rawSamples;
        Images = [];
    }

    private SpectrogramData2(string loadFromFilePath)
    {
        _loadFromFilePath = loadFromFilePath;
        Images = [];
    }

    public int FftSize { get; private set; }

    public int ImageWidth { get; private set; }

    /// <summary>
    /// Seconds of audio per spectrogram column. Settable so SMPTE drop-frame mode can
    /// compress it by 1.001 in step with the wave peaks - otherwise the two panels share
    /// an X axis but not a time base and drift apart.
    /// </summary>
    public double SampleDuration { get; set; }

    public IList<SKBitmap> Images { get; private set; }

    public bool IsLoaded
    {
        get { return _loadFromFilePath == null && _rawSamples == null; }
    }

    /// <summary>
    /// Materializes the spectrogram images. Returns false when there was nothing usable to load -
    /// the file is missing, or it is there but unreadable. Callers that know the file existed can
    /// treat false as "this cache file is corrupt" and discard it (#14751); before, the failure
    /// was logged and swallowed here, so a ruined file was silently re-read on every open.
    /// </summary>
    public bool Load()
    {
        // Load from raw data if available
        if (_rawSamples != null)
        {
            GenerateImagesFromRawData();
            _rawSamples = null;
            return true;
        }

        // Load from binary file if path is set
        if (_loadFromFilePath != null)
        {
            string filePath = _loadFromFilePath;
            _loadFromFilePath = null;

            try
            {
                if (!File.Exists(filePath))
                {
                    return false;
                }

                LoadFromBinaryFile(filePath);
            }
            catch (Exception exception)
            {
                Se.LogError(exception, $"Unable to load spectrogram from {filePath}");
                return false;
            }
        }

        return true;
    }

    private void LoadFromBinaryFile(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var br = new BinaryReader(fs);

        const int metadataSize = 16; // 2 ints (8 bytes) + 1 double (8 bytes), matching SaveToBinaryFile
        if (fs.Length < metadataSize)
        {
            throw new InvalidDataException($"Spectrogram file is too small ({fs.Length} bytes).");
        }

        // Read metadata
        FftSize = br.ReadInt32();
        ImageWidth = br.ReadInt32();
        SampleDuration = br.ReadDouble();

        // GenerateImagesFromRawData divides the sample count by FftSize * ImageWidth to get the
        // number of images to build, so corrupt metadata is not merely wrong output: a stored
        // 1 x 1 turns one file into millions of SKBitmap allocations and the app never comes
        // back (#14751). The writer only ever stores 256 x 1024; the bounds here stay wide
        // enough that changing those constants needs no change to this check.
        if (FftSize < 2 || FftSize > MaxFftSize || FftSize % 2 != 0 ||
            ImageWidth < 1 || ImageWidth > MaxImageWidth ||
            !double.IsFinite(SampleDuration) || SampleDuration <= 0)
        {
            throw new InvalidDataException(
                $"Invalid spectrogram metadata: fft size {FftSize}, image width {ImageWidth}, sample duration {SampleDuration}.");
        }

        // Read raw samples
        var sampleCount = (int)((fs.Length - metadataSize) / sizeof(float));
        _rawSamples = new float[sampleCount];

        var byteSpan = MemoryMarshal.AsBytes(_rawSamples.AsSpan());
        _ = fs.Read(byteSpan);

        // Generate images from raw data
        GenerateImagesFromRawData();
        _rawSamples = null;
    }

    /// <summary>
    /// float -> double for a whole chunk, widened a vector at a time rather than one element per
    /// iteration. Widening float to double is exact, so the result is bit-identical to the
    /// element-wise copy.
    /// </summary>
    private static void WidenToDouble(ReadOnlySpan<float> source, Span<double> destination)
    {
        var i = 0;
        var step = Vector<float>.Count;
        if (Vector.IsHardwareAccelerated && source.Length >= step)
        {
            var half = Vector<double>.Count;
            for (; i <= source.Length - step; i += step)
            {
                Vector.Widen(new Vector<float>(source.Slice(i, step)), out var low, out var high);
                low.CopyTo(destination.Slice(i, half));
                high.CopyTo(destination.Slice(i + half, half));
            }
        }

        for (; i < source.Length; i++)
        {
            destination[i] = source[i];
        }
    }

    private void GenerateImagesFromRawData()
    {
        if (_rawSamples == null)
        {
            return;
        }

        var chunkSampleCount = FftSize * ImageWidth;
        var chunkCount = _rawSamples.Length / chunkSampleCount;

        var images = new SKBitmap[chunkCount];

        var style = SpectrogramStyles.Parse(Se.Settings.Waveform.SpectrogramStyle);
        var sharedPalette = WavePeakGenerator2.SpectrogramDrawer.GeneratePalette(style);
        var historySamples = style == SeSpectrogramStyle.Ember
            ? (int)Math.Clamp(Math.Ceiling(WavePeakGenerator2.SpectrogramDrawer.EmberTrailSeconds / SampleDuration), 1, ImageWidth) * FftSize
            : 0;
        Parallel.For(0, chunkCount, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, () =>
        {
            return new WavePeakGenerator2.SpectrogramDrawer(FftSize, sharedPalette, style, SampleDuration);
        },
        (iChunk, loopState, drawer) =>
        {
            var offset = iChunk * chunkSampleCount;
            var leadingSamples = Math.Min(offset, historySamples);
            var chunkSamples = new double[chunkSampleCount + leadingSamples];
            WidenToDouble(_rawSamples.AsSpan(offset - leadingSamples, chunkSamples.Length), chunkSamples);

            images[iChunk] = drawer.Draw(chunkSamples, leadingSamples / FftSize);
            return drawer;
        },
        _ => { /* No cleanup needed */ });

        Images = images;
    }

    public void Dispose()
    {
        foreach (var image in Images)
        {
            try
            {
                image.Dispose();
            }
            catch
            {
                // ignore
            }
        }
        Images = Array.Empty<SKBitmap>();
    }

    public static SpectrogramData2 FromDisk(string spectrogramFilePath)
    {
        return new SpectrogramData2(spectrogramFilePath);
    }

    public static void SaveToBinaryFile(string filePath, int fftSize, int imageWidth, double sampleDuration, float[] samples)
    {
        WaveCacheFile.Write(filePath, fs =>
        {
            var bw = new BinaryWriter(fs);

            // Write metadata
            bw.Write(fftSize);
            bw.Write(imageWidth);
            bw.Write(sampleDuration);

            // Write raw samples
            ReadOnlySpan<byte> byteSpan = MemoryMarshal.AsBytes(samples.AsSpan());
            fs.Write(byteSpan);
            bw.Flush();
        });
    }
}

public class WavePeakGenerator2 : IDisposable
{
    #region Movie Hasher -

    // A worker can finish after a channel change cleared the cache. Prefix the
    // hash so the other mix's untracked fallback glob cannot pick up its files.
    private static string CacheKey(string hash) =>
        Se.Settings.General.FfmpegUseCenterChannelOnly ? "fc-" + hash : hash;

    public static string GetPeakWaveFileName(string videoFileName, int trackNumber = -1)
    {
        var dir = Se.WaveformsFolder;
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (!string.IsNullOrEmpty(videoFileName) &&
            (videoFileName.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
             videoFileName.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            return Path.Combine(dir, $"{CacheKey(MovieHasher.GenerateHashFromString(videoFileName))}.wav");
        }

        var hash = CacheKey(MovieHasher.GenerateHash(videoFileName));

        if (trackNumber < 0)
        {
            var bare = Path.Combine(dir, $"{hash}.wav");
            if (File.Exists(bare))
            {
                return bare;
            }

            var files = Directory.GetFiles(dir, $"{hash}-*.wav")
                .OrderBy(p => p)
                .ToList();
            if (files.Count > 0)
            {
                return files[0];
            }
        }

        var wavePeakName = trackNumber >= 0 ? $"{hash}-{trackNumber}.wav" : $"{hash}.wav";

        return Path.Combine(dir, wavePeakName);
    }

    #endregion Movie Hasher

    private readonly Stream _stream;
    public readonly WaveHeader2 Header;

    private delegate int ReadSampleDataValue(byte[] data, ref int index);

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="fileName">Wave file name</param>
    public WavePeakGenerator2(string fileName)
    {
        var stream = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bufferSize: 65536, FileOptions.SequentialScan);
        try
        {
            _stream = stream;
            Header = new WaveHeader2(stream);
        }
        catch
        {
            // A corrupt header throws out of the constructor, so nobody gets an instance to
            // dispose: the FileStream stayed open until its finalizer ran, and a caller that
            // deleted the file right after the failed load hit "used by another process".
            stream.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="stream">Stream of a wave file</param>
    public WavePeakGenerator2(Stream stream)
    {
        _stream = stream;
        Header = new WaveHeader2(_stream);
    }

    /// <summary>
    /// Returns true if the current wave file can be processed. Compressed wave files are not supported.
    /// Both integer PCM and IEEE float samples are read; the float ones come from DAWs, from
    /// "-c:a pcm_f32le" exports, and from anything that keeps headroom above full scale.
    /// </summary>
    public bool IsSupported =>
        (Header.AudioFormat == WaveHeader2.AudioFormatPcm || IsFloatFormat) && Header.Format == "WAVE";

    /// <summary>
    /// IEEE float samples are already normalized to -1..1, so they need their own readers and
    /// their own scale - reading the bit pattern as an integer produces noise, not audio.
    /// </summary>
    private bool IsFloatFormat =>
        Header.AudioFormat == WaveHeader2.AudioFormatIeeeFloat &&
        (Header.BytesPerSample == 4 || Header.BytesPerSample == 8);

    /// <summary>
    /// Generates peaks and saves them to disk.
    /// </summary>
    /// <param name="delayInMilliseconds">Delay in milliseconds (normally zero)</param>
    /// <param name="peakFileName">Path of the output file (writing is skipped if null/empty)</param>
    public WavePeakData2 GeneratePeaks(int delayInMilliseconds, string peakFileName)
    {
        int peaksPerSecond = Math.Min(Se.Settings.Waveform.WaveformMinimumSampleRate, Header.SampleRate);

        // ensure that peaks per second is a factor of the sample rate
        while (Header.SampleRate % peaksPerSecond != 0)
        {
            peaksPerSecond++;
        }

        int delaySampleCount = (int)(Header.SampleRate * (delayInMilliseconds / TimeCode.BaseUnit));

        // ignore negative delays for now (pretty sure it can't happen in mkv and some places pass in -1 by mistake)
        delaySampleCount = Math.Max(delaySampleCount, 0);

        var readSampleDataValue = GetSampleDataReader();
        float sampleAndChannelScale = (float)GetSampleAndChannelScale();
        long fileSampleCount = Header.LengthInSamples;
        long fileSampleOffset = -delaySampleCount;
        int chunkSampleCount = Header.SampleRate / peaksPerSecond;
        var peaks = new List<WavePeak2>((int)((fileSampleCount + delaySampleCount + chunkSampleCount - 1) / chunkSampleCount));
        byte[] data = new byte[chunkSampleCount * Header.BlockAlign];
        float[] chunkSamples = new float[chunkSampleCount * 2];

        _stream.Seek(Header.DataStartPosition, SeekOrigin.Begin);

        // for negative delays, skip samples at the beginning
        if (fileSampleOffset > 0)
        {
            _stream.Seek(fileSampleOffset * Header.BlockAlign, SeekOrigin.Current);
        }

        // Fast path for 16-bit stereo PCM (what SE's own ffmpeg extraction produces for the
        // waveform) - a fused single-pass SIMD peak over the raw shorts, skipping both the
        // per-sample delegate dispatch and the intermediate float buffer (benchmarked at ~10x
        // the two-step span-cast pipeline it replaces). A matching mono fast path was
        // benchmarked at 0.9x the delegate loop (the per-sample work is two stores either way
        // and the delegate call site is monomorphic) and dropped; mono and 8/24/32-bit take
        // the generic delegate loop.
        var fast16Stereo = Header.BytesPerSample == 2 && Header.NumberOfChannels == 2;

        while (fileSampleOffset < fileSampleCount)
        {
            // calculate how many samples to skip at the beginning (for positive delays)
            int startSkipSampleCount = 0;
            if (fileSampleOffset < 0)
            {
                startSkipSampleCount = (int)Math.Min(-fileSampleOffset, chunkSampleCount);
                fileSampleOffset += startSkipSampleCount;
            }

            // calculate how many samples to read from the file
            long fileSamplesRemaining = fileSampleCount - Math.Max(fileSampleOffset, 0);
            int fileReadSampleCount = (int)Math.Min(fileSamplesRemaining, chunkSampleCount - startSkipSampleCount);

            // read samples from the file
            if (fileReadSampleCount > 0)
            {
                int fileReadByteCount = fileReadSampleCount * Header.BlockAlign;
                _ = _stream.Read(data, 0, fileReadByteCount);
                fileSampleOffset += fileReadSampleCount;

                if (fast16Stereo)
                {
                    peaks.Add(CalculatePeak16BitStereo(MemoryMarshal.Cast<byte, short>(data.AsSpan(0, fileReadByteCount)), sampleAndChannelScale));
                    continue;
                }

                int chunkSampleOffset = 0;
                int dataByteOffset = 0;
                while (dataByteOffset < fileReadByteCount)
                {
                    float valuePositive = 0F;
                    float valueNegative = -0F;
                    for (int iChannel = 0; iChannel < Header.NumberOfChannels; iChannel++)
                    {
                        var v = readSampleDataValue(data, ref dataByteOffset);
                        if (v < 0)
                        {
                            valueNegative += v;
                        }
                        else
                        {
                            valuePositive += v;
                        }
                    }

                    chunkSamples[chunkSampleOffset] = valueNegative * sampleAndChannelScale;
                    chunkSampleOffset++;
                    chunkSamples[chunkSampleOffset] = valuePositive * sampleAndChannelScale;
                    chunkSampleOffset++;
                }
            }

            // calculate peaks
            peaks.Add(CalculatePeak(chunkSamples, fileReadSampleCount * 2));
        }


        // save results to file
        if (!string.IsNullOrWhiteSpace(peakFileName))
        {
            WaveCacheFile.Write(peakFileName, stream => WriteWaveformData(stream, peaksPerSecond, peaks));
        }

        return new WavePeakData2(peaksPerSecond, peaks);
    }

    public static void WriteWaveformData(Stream stream, int sampleRate, List<WavePeak2> peaks)
    {
        WaveHeader2.WriteHeader(stream, sampleRate, 2, 16, peaks.Count);
        stream.Write(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(peaks)));
    }

    public static WavePeakData2 GenerateEmptyPeaks(string peakFileName, int totalSeconds)
    {
        var peaksPerSecond = Se.Settings.Waveform.WaveformMinimumSampleRate;
        var totalPeaks = peaksPerSecond * totalSeconds;
        var peaks = new List<WavePeak2>(totalPeaks + 2)
        {
            new WavePeak2(1000, -1000)
        };
        for (var i = 0; i < totalPeaks; i++)
        {
            peaks.Add(new WavePeak2(1, -1));
        }
        peaks.Add(new WavePeak2(1000, -1000));

        // Save results to file. One bulk write of the (Max, Min) short pairs - byte-identical to
        // the old 4-bytes-per-peak loop (a WavePeak2 is exactly the two little-endian shorts the
        // loop wrote), ~16x faster on a multi-hour file.
        WaveCacheFile.Write(peakFileName, stream => WriteWaveformData(stream, peaksPerSecond, peaks));

        return new WavePeakData2(peaksPerSecond, peaks);
    }

    /// <summary>
    /// One peak chunk for 16-bit stereo PCM, in a single SIMD pass over the raw interleaved
    /// shorts: the chunk's peak is max over frames of (posL+posR) and min over frames of
    /// (negL+negR). Per Vector&lt;short&gt; block, widen to ints, split positive/negative-magnitude
    /// parts (negating only after widening - negating short.MinValue at short width overflows),
    /// reinterpret the int vector as longs so each long lane holds one frame's two channel
    /// values, pair-sum them with mask+shift, and max-accumulate per lane. Bit-identical to the
    /// old float pipeline (convert + <see cref="CalculatePeak"/>): the int-sum -> float ->
    /// *scale mapping is weakly monotone (sums are &lt;= 65536, exactly representable in float),
    /// so taking the max in integer space and scaling once picks the same peak.
    /// </summary>
    internal static WavePeak2 CalculatePeak16BitStereo(ReadOnlySpan<short> samples, float scale)
    {
        var frameSamples = samples.Length & ~1;
        if (frameSamples == 0)
        {
            return new WavePeak2();
        }

        long maxPos = 0;
        long maxNegAbs = 0;
        var i = 0;

        if (Vector.IsHardwareAccelerated && frameSamples >= Vector<short>.Count)
        {
            var posMaxVec = Vector<long>.Zero;
            var negMaxVec = Vector<long>.Zero;
            var loMask = new Vector<long>(0xFFFFFFFFL);
            var lastBlockStart = frameSamples - Vector<short>.Count;
            for (; i <= lastBlockStart; i += Vector<short>.Count)
            {
                var v = new Vector<short>(samples.Slice(i));
                Vector.Widen(v, out var lo, out var hi);
                AccumulatePairMax(lo, loMask, ref posMaxVec, ref negMaxVec);
                AccumulatePairMax(hi, loMask, ref posMaxVec, ref negMaxVec);
            }

            for (var lane = 0; lane < Vector<long>.Count; lane++)
            {
                var p = posMaxVec[lane];
                if (p > maxPos)
                {
                    maxPos = p;
                }

                var n = negMaxVec[lane];
                if (n > maxNegAbs)
                {
                    maxNegAbs = n;
                }
            }
        }

        for (; i < frameSamples; i += 2)
        {
            int l = samples[i];
            int r = samples[i + 1];
            var pos = (l > 0 ? l : 0) + (r > 0 ? r : 0);
            var negAbs = (l < 0 ? -l : 0) + (r < 0 ? -r : 0);
            if (pos > maxPos)
            {
                maxPos = pos;
            }

            if (negAbs > maxNegAbs)
            {
                maxNegAbs = negAbs;
            }
        }

        var max = maxPos * scale;
        var min = -(maxNegAbs * scale);
        return new WavePeak2((short)(short.MaxValue * max), (short)(short.MaxValue * min));
    }

    private static void AccumulatePairMax(Vector<int> widened, Vector<long> loMask, ref Vector<long> posMaxVec, ref Vector<long> negMaxVec)
    {
        var pos = Vector.AsVectorInt64(Vector.Max(widened, Vector<int>.Zero));
        var neg = Vector.AsVectorInt64(-Vector.Min(widened, Vector<int>.Zero));
        posMaxVec = Vector.Max(posMaxVec, (pos & loMask) + Vector.ShiftRightLogical(pos, 32));
        negMaxVec = Vector.Max(negMaxVec, (neg & loMask) + Vector.ShiftRightLogical(neg, 32));
    }

    /// <summary>
    /// One spectrogram chunk for 16-bit stereo PCM: channel-summed samples scaled to floats.
    /// The int sum of two shorts is exact, and multiplying it by the double scale matches the
    /// old double-accumulating delegate loop bit for bit.
    /// </summary>
    internal static void ConvertSpectrogramChunk16BitStereo(ReadOnlySpan<short> samples, Span<float> dst, double scale)
    {
        var d = 0;
        for (var s = 0; s + 1 < samples.Length; s += 2)
        {
            dst[d++] = (float)((samples[s] + samples[s + 1]) * scale);
        }
    }

    /// <summary>16-bit mono variant of <see cref="ConvertSpectrogramChunk16BitStereo"/>.</summary>
    internal static void ConvertSpectrogramChunk16BitMono(ReadOnlySpan<short> samples, Span<float> dst, double scale)
    {
        for (var s = 0; s < samples.Length; s++)
        {
            dst[s] = (float)(samples[s] * scale);
        }
    }

    internal static WavePeak2 CalculatePeak(float[] chunk, int count)
    {
        if (count == 0)
        {
            return new WavePeak2();
        }

        // Runs once per peak, over every converted sample of the file (twice the sample count
        // in float slots) during peak generation - a plain min/max reduction, so let SIMD eat
        // it. Float min/max is order-independent for finite values, so the result is identical
        // to the scalar loop.
        var span = chunk.AsSpan(0, count);
        float max = span[0];
        float min = span[0];
        var i = 0;

        if (Vector.IsHardwareAccelerated && span.Length >= Vector<float>.Count)
        {
            var maxVec = new Vector<float>(span[0]);
            var minVec = maxVec;
            var lastBlockStart = span.Length - Vector<float>.Count;
            for (; i <= lastBlockStart; i += Vector<float>.Count)
            {
                var v = new Vector<float>(span.Slice(i));
                maxVec = Vector.Max(maxVec, v);
                minVec = Vector.Min(minVec, v);
            }

            for (var lane = 0; lane < Vector<float>.Count; lane++)
            {
                max = Math.Max(max, maxVec[lane]);
                min = Math.Min(min, minVec[lane]);
            }
        }

        for (; i < span.Length; i++)
        {
            float value = span[i];
            max = Math.Max(max, value);
            min = Math.Min(min, value);
        }

        return new WavePeak2((short)(short.MaxValue * max), (short)(short.MaxValue * min));
    }

    /// <summary>
    /// Loads previously generated peaks from disk.
    /// </summary>
    internal WavePeakData2 LoadPeaks()
    {
        if (Header.BitsPerSample != 16)
        {
            throw new Exception("Peaks file must be 16 bits per sample.");
        }

        if (Header.NumberOfChannels != 1 && Header.NumberOfChannels != 2)
        {
            throw new Exception("Peaks file must have 1 or 2 channels.");
        }

        // The sample rate is the peaks-per-second the whole waveform time base is built on;
        // a corrupt 0 would silently yield an infinite length rather than an error.
        if (Header.SampleRate <= 0)
        {
            throw new InvalidDataException($"Peaks file has an invalid sample rate ({Header.SampleRate}).");
        }

        // load data
        byte[] data = new byte[Header.DataChunkSize];
        _stream.Position = Header.DataStartPosition;
        _ = _stream.Read(data, 0, data.Length);

        // read peak values
        WavePeak2[] peaks = new WavePeak2[Header.LengthInSamples + 5];
        int peakIndex = 0;
        if (Header.NumberOfChannels == 2)
        {
            // max value in left channel, min value in right channel - which is exactly the
            // little-endian (Max, Min) short pair a WavePeak2 is, and exactly how
            // WriteWaveformData wrote the file. So the whole load is one bulk cast + copy
            // instead of two scalar reads per peak (runs on every video open with cached peaks).
            var src = MemoryMarshal.Cast<byte, WavePeak2>(data.AsSpan(0, data.Length - data.Length % 4));
            src.CopyTo(peaks);
            peakIndex = src.Length;
        }
        else
        {
            // single sample value (for backwards compatibility)
            int byteIndex = 0;
            while (byteIndex < data.Length)
            {
                short value = (short)ReadValue16Bit(data, ref byteIndex);
                if (value == short.MinValue)
                {
                    value = -short.MaxValue;
                }

                value = Math.Abs(value);
                peaks[peakIndex++] = new WavePeak2(value, (short)-value);
            }
        }

        return new WavePeakData2(Header.SampleRate, peaks);
    }

    private static int ReadValue8Bit(byte[] data, ref int index)
    {
        int result = sbyte.MinValue + data[index];
        index += 1;
        return result;
    }

    private static int ReadValue16Bit(byte[] data, ref int index)
    {
        short result = Unsafe.ReadUnaligned<short>(ref data[index]);
        index += 2;
        return result;
    }

    private static int ReadValue24Bit(byte[] data, ref int index)
    {
        int result =
            ((data[index] << 8) |
             (data[index + 1] << 16) |
             (data[index + 2] << 24)) >> 8;
        index += 3;
        return result;
    }

    private static int ReadValue32Bit(byte[] data, ref int index)
    {
        int result = Unsafe.ReadUnaligned<int>(ref data[index]);
        index += 4;
        return result;
    }

    // The float readers normalize to the 32-bit integer range so they compose with the shared
    // scale, and clamp first: float wav files legitimately carry samples past full scale (that is
    // the point of the format), and an out-of-range float-to-int cast is undefined in C#.
    private static int ReadValueFloat32(byte[] data, ref int index)
    {
        float result = Unsafe.ReadUnaligned<float>(ref data[index]);
        index += 4;
        return ScaleFloatSample(result);
    }

    private static int ReadValueFloat64(byte[] data, ref int index)
    {
        double result = Unsafe.ReadUnaligned<double>(ref data[index]);
        index += 8;
        return ScaleFloatSample(result);
    }

    private static int ScaleFloatSample(double value)
    {
        if (double.IsNaN(value))
        {
            return 0;
        }

        return (int)(Math.Clamp(value, -1.0, 1.0) * int.MaxValue);
    }

    private double GetSampleScale()
    {
        // Float samples arrive already normalized to the 32-bit integer range from the readers
        // above, whatever their storage width, so they take one scale rather than one per width.
        if (IsFloatFormat)
        {
            return 1.0 / int.MaxValue;
        }

        return (1.0 / Math.Pow(2.0, Header.BytesPerSample * 8 - 1));
    }

    private double GetSampleAndChannelScale()
    {
        return GetSampleScale() / Header.NumberOfChannels;
    }

    private ReadSampleDataValue GetSampleDataReader()
    {
        if (IsFloatFormat)
        {
            return Header.BytesPerSample == 8 ? ReadValueFloat64 : ReadValueFloat32;
        }

        switch (Header.BytesPerSample)
        {
            case 1:
                return ReadValue8Bit;
            case 2:
                return ReadValue16Bit;
            case 3:
                return ReadValue24Bit;
            case 4:
                return ReadValue32Bit;
            default:
                throw new InvalidDataException("Cannot read bits per sample of " + Header.BitsPerSample);
        }
    }

    public void Dispose()
    {
        Close();
    }

    public void Close()
    {
        if (_stream != null)
        {
            _stream.Close();
        }
    }

    //////////////////////////////////////// SPECTRUM ///////////////////////////////////////////////////////////

    public SpectrogramData2 GenerateSpectrogram(int delayInMilliseconds, string spectrogramFilePath, System.Threading.CancellationToken token)
    {
        const int fftSize = 256; // image height = fft size / 2
        const int imageWidth = 1024;

        int delaySampleCount = (int)(Header.SampleRate * (delayInMilliseconds / TimeCode.BaseUnit));

        // ignore negative delays for now (pretty sure it can't happen in mkv and some places pass in -1 by mistake)
        delaySampleCount = Math.Max(delaySampleCount, 0);

        var readSampleDataValue = GetSampleDataReader();
        double sampleAndChannelScale = GetSampleAndChannelScale();
        long fileSampleCount = Header.LengthInSamples;
        long fileSampleOffset = -delaySampleCount;
        int chunkSampleCount = fftSize * imageWidth;
        int chunkCount = (int)Math.Ceiling((double)(fileSampleCount + delaySampleCount) / chunkSampleCount);
        byte[] data = new byte[chunkSampleCount * Header.BlockAlign];
        float[] allSamples = new float[chunkCount * chunkSampleCount];
        int allSamplesOffset = 0;

        _stream.Seek(Header.DataStartPosition, SeekOrigin.Begin);

        // for negative delays, skip samples at the beginning
        if (fileSampleOffset > 0)
        {
            _stream.Seek(fileSampleOffset * Header.BlockAlign, SeekOrigin.Current);
        }

        for (var iChunk = 0; iChunk < chunkCount; iChunk++)
        {
            // calculate padding at the beginning (for positive delays)
            int startPaddingSampleCount = 0;
            if (fileSampleOffset < 0)
            {
                startPaddingSampleCount = (int)Math.Min(-fileSampleOffset, chunkSampleCount);
                fileSampleOffset += startPaddingSampleCount;
            }

            // calculate how many samples to read from the file
            long fileSamplesRemaining = fileSampleCount - Math.Max(fileSampleOffset, 0);
            int fileReadSampleCount = (int)Math.Min(fileSamplesRemaining, chunkSampleCount - startPaddingSampleCount);

            // calculate padding at the end (when the data isn't an even multiple of our chunk size)
            int endPaddingSampleCount = chunkSampleCount - startPaddingSampleCount - fileReadSampleCount;

            // add padding at the beginning
            if (startPaddingSampleCount > 0)
            {
                Array.Clear(allSamples, allSamplesOffset, startPaddingSampleCount);
                allSamplesOffset += startPaddingSampleCount;
            }

            // read samples from the file
            if (fileReadSampleCount > 0)
            {
                int fileReadByteCount = fileReadSampleCount * Header.BlockAlign;
                _ = _stream.Read(data, 0, fileReadByteCount);
                fileSampleOffset += fileReadSampleCount;

                // 16-bit PCM fast paths, mirroring GeneratePeaks: this loop visits every sample
                // of the extracted audio on first spectrogram build, and the delegate dispatch
                // per channel per sample dominated it.
                if (Header.BytesPerSample == 2 && Header.NumberOfChannels == 2)
                {
                    var shorts = MemoryMarshal.Cast<byte, short>(data.AsSpan(0, fileReadByteCount));
                    ConvertSpectrogramChunk16BitStereo(shorts, allSamples.AsSpan(allSamplesOffset, shorts.Length / 2), sampleAndChannelScale);
                    allSamplesOffset += shorts.Length / 2;
                }
                else if (Header.BytesPerSample == 2 && Header.NumberOfChannels == 1)
                {
                    var shorts = MemoryMarshal.Cast<byte, short>(data.AsSpan(0, fileReadByteCount));
                    ConvertSpectrogramChunk16BitMono(shorts, allSamples.AsSpan(allSamplesOffset, shorts.Length), sampleAndChannelScale);
                    allSamplesOffset += shorts.Length;
                }
                else
                {
                    int dataByteOffset = 0;
                    while (dataByteOffset < fileReadByteCount)
                    {
                        double value = 0D;
                        for (int iChannel = 0; iChannel < Header.NumberOfChannels; iChannel++)
                        {
                            value += readSampleDataValue(data, ref dataByteOffset);
                        }
                        allSamples[allSamplesOffset] = (float)(value * sampleAndChannelScale);
                        allSamplesOffset += 1;
                    }
                }
            }

            // add padding at the end
            if (endPaddingSampleCount > 0)
            {
                Array.Clear(allSamples, allSamplesOffset, endPaddingSampleCount);
                allSamplesOffset += endPaddingSampleCount;
            }

            if (token.IsCancellationRequested)
            {
                break;
            }
        }

        double sampleDuration = (double)fftSize / Header.SampleRate;


        // Save raw data to binary file
        if (!token.IsCancellationRequested)
        {
            SpectrogramData2.SaveToBinaryFile(spectrogramFilePath, fftSize, imageWidth, sampleDuration, allSamples);
        }

        var result = new SpectrogramData2(fftSize, imageWidth, sampleDuration, allSamples);
        result.Load(); // Generate images immediately for display
        return result;
    }

    public class SpectrogramDrawer
    {
        private const double RaisedCosineWindowScale = 0.5;
        private const int MagnitudeIndexRange = 256;

        private readonly int _nfft;
        private readonly MagnitudeToIndexMapper _mapper;
        private readonly RealFFT _fft;
        private readonly uint[] _paletteRgba;
        internal const double EmberTrailSeconds = 0.14;

        private readonly SeSpectrogramStyle _style;
        private readonly int _emberDecay;
        private readonly (int First, double[] Weights)[] _melFilters;
        private byte[] _levels = [];
        private readonly double[] _segment;
        private readonly double[] _window;
        private readonly double[] _magnitude1;
        private readonly double[] _magnitude2;

        public static string GetSpectrogramFileName(string videoFileName, int trackNumber = -1)
        {
            var dir = Se.SpectrogramsFolder;
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (!string.IsNullOrEmpty(videoFileName) &&
                (videoFileName.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                 videoFileName.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                return Path.Combine(dir, $"{CacheKey(MovieHasher.GenerateHashFromString(videoFileName))}.spectrogram");
            }

            var hash = CacheKey(MovieHasher.GenerateHash(videoFileName));

            if (trackNumber < 0)
            {
                // Same preference order as GetPeakWaveFileName: the untracked file first, then
                // the first per-track one. Preferring the glob here while the peak resolver
                // preferred the bare file meant the two panels could show different audio
                // tracks of the same video.
                var bare = Path.Combine(dir, $"{hash}.spectrogram");
                if (File.Exists(bare) || Directory.Exists(bare))
                {
                    return bare;
                }

                var files = Directory.GetFiles(dir, $"{hash}-*.spectrogram")
                    .OrderBy(p => p)
                    .ToList();
                if (files.Count > 0)
                {
                    return files[0];
                }

                return bare;
            }

            return Path.Combine(dir, $"{hash}-{trackNumber}.spectrogram");
        }

        public SpectrogramDrawer(int nfft, SKColor[] palette)
            : this(nfft, palette, SeSpectrogramStyle.Classic, 0)
        {
        }

        internal SpectrogramDrawer(int nfft, SKColor[] palette, SeSpectrogramStyle style, double secondsPerColumn)
        {
            _nfft = nfft;
            _style = style;
            _emberDecay = (int)Math.Clamp(Math.Ceiling(secondsPerColumn * 255 / EmberTrailSeconds), 1, 255);
            _melFilters = style == SeSpectrogramStyle.Ember ? CreateMelFilters(nfft / 2, secondsPerColumn) : [];
            _mapper = new MagnitudeToIndexMapper(100.0, MagnitudeIndexRange - 1);
            _fft = new RealFFT(nfft);

            // The palette pre-packed into the bitmap's own RGBA byte order, so Draw can store a
            // whole pixel with one 32-bit write instead of four byte writes.
            _paletteRgba = new uint[palette.Length];
            Span<byte> rgba = stackalloc byte[4];
            for (var i = 0; i < palette.Length; i++)
            {
                rgba[0] = palette[i].Red;
                rgba[1] = palette[i].Green;
                rgba[2] = palette[i].Blue;
                rgba[3] = palette[i].Alpha;
                _paletteRgba[i] = MemoryMarshal.Read<uint>(rgba);
            }

            _segment = new double[nfft];
            _window = CreateRaisedCosineWindow(nfft);
            _magnitude1 = new double[nfft / 2];
            _magnitude2 = new double[nfft / 2];

            double scaleCorrection = 1.0 / (RaisedCosineWindowScale * _fft.ForwardScaleFactor);
            for (int i = 0; i < _window.Length; i++)
            {
                _window[i] *= scaleCorrection;
            }
        }

        public SKBitmap Draw(double[] samples) => Draw(samples, 0);

        internal unsafe SKBitmap Draw(double[] samples, int leadingColumns)
        {
            var inputWidth = samples.Length / _nfft;
            var width = inputWidth - leadingColumns;
            var height = _nfft / 2;
            var quarterWindow = _nfft / 4;
            var bmp = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            var pixels = (byte*)bmp.GetPixels().ToPointer();
            var stride = bmp.RowBytes;
            var hasEffect = _style is SeSpectrogramStyle.Glassline or SeSpectrogramStyle.Ember;
            var levelCount = _melFilters.Length > 0 ? _melFilters.Length : height;
            if (hasEffect && _levels.Length < inputWidth * levelCount)
            {
                _levels = new byte[inputWidth * levelCount];
            }

            for (var x = 0; x < inputWidth; x++)
            {
                var offset = x * _nfft;
                ProcessSegment(samples, offset - (x > 0 ? quarterWindow : 0), _magnitude1);
                ProcessSegment(samples, offset + (x < inputWidth - 1 ? quarterWindow : 0), _magnitude2);

                if (_style == SeSpectrogramStyle.Ember)
                {
                    for (var band = 0; band < _melFilters.Length; band++)
                    {
                        var (first, weights) = _melFilters[band];
                        var power = 0.0;
                        for (var i = 0; i < weights.Length; i++)
                        {
                            var bin = first + i;
                            power += (_magnitude1[bin] * _magnitude1[bin] + _magnitude2[bin] * _magnitude2[bin]) * weights[i];
                        }

                        var level = _mapper.Map(Math.Sqrt(power / 2));
                        _levels[band * inputWidth + x] = (byte)Math.Clamp(level, 0, MagnitudeIndexRange - 1);
                    }
                }
                else if (hasEffect)
                {
                    for (var bin = 0; bin < height; bin++)
                    {
                        var level = _mapper.Map((_magnitude1[bin] + _magnitude2[bin]) / 2.0);
                        _levels[bin * inputWidth + x] = (byte)Math.Clamp(level, 0, MagnitudeIndexRange - 1);
                    }
                }
                else
                {
                    var pixel = pixels + (height - 1) * stride + x * 4;
                    for (var bin = 0; bin < height; bin++)
                    {
                        *(uint*)pixel = _paletteRgba[_mapper.Map((_magnitude1[bin] + _magnitude2[bin]) / 2.0)];
                        pixel -= stride;
                    }
                }
            }

            if (_style == SeSpectrogramStyle.Glassline)
            {
                DrawGlassline(bmp, pixels, stride, width, height);
            }
            else if (_style == SeSpectrogramStyle.Ember)
            {
                DrawEmber(pixels, stride, inputWidth, height, leadingColumns);
            }

            bmp.NotifyPixelsChanged();
            return bmp;
        }

        private unsafe void DrawGlassline(SKBitmap bitmap, byte* pixels, int stride, int width, int height)
        {
            var logRange = Math.Log(height);
            var lastRow = height - 1;
            var previousPeaks = new float[height];
            var currentPeaks = new float[height];
            Array.Fill(previousPeaks, -1);

            // Give the lower frequencies room, keeping the full range visible.
            for (var row = 0; row < height; row++)
            {
                var bin = Math.Exp(logRange * (lastRow - row) / Math.Max(1, lastRow)) - 1;
                var lower = Math.Min(lastRow, (int)bin);
                var upper = Math.Min(lastRow, lower + 1);
                var fraction = bin - lower;
                var pixel = (uint*)(pixels + row * stride);
                for (var x = 0; x < width; x++)
                {
                    var first = _levels[lower * width + x];
                    var second = _levels[upper * width + x];
                    var level = first + (second - first) * fraction;
                    pixel[x] = _paletteRgba[(int)(level * 0.78)];
                }
            }

            using var canvas = new SKCanvas(bitmap);
            using var pen = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(197, 255, 229),
                StrokeWidth = 1,
                StrokeCap = SKStrokeCap.Round,
            };

            for (var x = 0; x < width; x++)
            {
                Array.Fill(currentPeaks, -1);
                for (var bin = 1; bin < lastRow; bin++)
                {
                    var level = _levels[bin * width + x];
                    var low = _levels[(bin - 1) * width + x];
                    var high = _levels[(bin + 1) * width + x];
                    if (level < 145 || level <= low || level < high || level - Math.Min(low, high) < 4)
                    {
                        continue;
                    }

                    // Sub-bin peak interpolation keeps the traces from jumping between rows.
                    var difference = 0.5 * (high - low) / (2 * level - low - high);
                    var y = (float)(lastRow * (1 - Math.Log(1 + bin + difference) / logRange));
                    currentPeaks[bin] = y;
                    var previous = previousPeaks[bin];
                    if (previous < 0)
                    {
                        var below = previousPeaks[bin - 1];
                        var above = previousPeaks[bin + 1];
                        previous = below >= 0 && (above < 0 || Math.Abs(y - below) < Math.Abs(y - above)) ? below : above;
                    }

                    if (previous >= 0 && Math.Abs(y - previous) <= 5)
                    {
                        canvas.DrawLine(x - 0.5f, previous, x + 0.5f, y, pen);
                    }
                    else
                    {
                        canvas.DrawPoint(x + 0.5f, y, pen);
                    }
                }

                (previousPeaks, currentPeaks) = (currentPeaks, previousPeaks);
            }
        }

        private static (int First, double[] Weights)[] CreateMelFilters(int fftBins, double secondsPerColumn)
        {
            // Keep the focus on speech. A band pools FFT power with a triangular weight before
            // conversion to decibels, rather than stretching an already-colored image.
            const int bandCount = 40;
            var filters = new (int First, double[] Weights)[Math.Min(bandCount, fftBins)];
            var maxHz = Math.Min(8000, (fftBins - 0.5) / secondsPerColumn);
            var maxMel = Math.Log(1 + maxHz / 700);
            double AtBandEdge(int edge) =>
                700 * (Math.Exp(maxMel * edge / (filters.Length + 1)) - 1) * secondsPerColumn;

            for (var band = 0; band < filters.Length; band++)
            {
                var left = AtBandEdge(band);
                var center = AtBandEdge(band + 1);
                var right = AtBandEdge(band + 2);
                var first = Math.Max(0, (int)Math.Floor(left));
                var last = Math.Min(fftBins - 1, (int)Math.Ceiling(right));
                var weights = new double[last - first + 1];
                var total = 0.0;
                for (var i = 0; i < weights.Length; i++)
                {
                    var bin = first + i;
                    // Sample the overlap across the width of each FFT bin. Even a narrow
                    // triangle between two low bins then gets power from its neighbors.
                    var start = Math.Max(left, bin - 0.5);
                    var end = Math.Min(right, bin + 0.5);
                    if (end > start)
                    {
                        var mid = (start + end) / 2;
                        weights[i] = (end - start) * (mid <= center
                            ? (mid - left) / (center - left)
                            : (right - mid) / (right - center));
                        total += weights[i];
                    }
                }

                for (var i = 0; i < weights.Length; i++)
                {
                    weights[i] /= total;
                }

                filters[band] = (first, weights);
            }

            return filters;
        }

        private unsafe void DrawEmber(byte* pixels, int stride, int inputWidth, int height, int leadingColumns)
        {
            for (var band = 0; band < _melFilters.Length; band++)
            {
                var row = band * inputWidth;
                var bottom = height - band * height / _melFilters.Length;
                var top = height - (band + 1) * height / _melFilters.Length;
                var previous = (int)_levels[row];
                var heat = 0;
                for (var x = 0; x < inputWidth; x++)
                {
                    var level = _levels[row + x];
                    var attack = Math.Min(255, Math.Max(0, level - previous - 9) * 3);
                    heat = Math.Max(attack, heat - _emberDecay);
                    previous = level;
                    if (x >= leadingColumns)
                    {
                        // The bed retains sustained sound. Gold comes from energy arriving,
                        // then falls away to a copper trail, even when the signal stops.
                        var bed = 45 + Math.Max(0, level - 45) * 3 / 5;
                        var intensity = Math.Min(MagnitudeIndexRange - 1, bed + heat * 4 / 5);
                        var color = _paletteRgba[intensity];
                        for (var y = top; y < bottom; y++)
                        {
                            ((uint*)(pixels + y * stride))[x - leadingColumns] = color;
                        }
                    }
                }
            }
        }

        private void ProcessSegment(double[] samples, int offset, double[] magnitude)
        {
            // read a segment of the recorded signal
            for (int i = 0; i < _nfft; i++)
            {
                _segment[i] = samples[offset + i] * _window[i];
            }

            // transform to the frequency domain
            _fft.ComputeForward(_segment);

            // compute the magnitude of the spectrum
            MagnitudeSpectrum(_segment, magnitude);
        }

        private static double[] CreateRaisedCosineWindow(int n)
        {
            double twoPiOverN = Math.PI * 2.0 / n;
            double[] dst = new double[n];
            for (int i = 0; i < n; i++)
            {
                dst[i] = 0.5 * (1.0 - Math.Cos(twoPiOverN * i));
            }

            return dst;
        }

        private static void MagnitudeSpectrum(double[] segment, double[] magnitude)
        {
            magnitude[0] = Math.Sqrt(SquareSum(segment[0], segment[1]));
            for (int i = 2; i < segment.Length; i += 2)
            {
                magnitude[i / 2] = Math.Sqrt(SquareSum(segment[i], segment[i + 1]) * 2.0);
            }
        }

        private static double SquareSum(double a, double b)
        {
            return a * a + b * b;
        }

        internal static SKColor[] GeneratePalette(SeSpectrogramStyle style)
        {
            var palette = new SKColor[MagnitudeIndexRange];
            for (var i = 0; i < palette.Length; i++)
            {
                palette[i] = style switch
                {
                    SeSpectrogramStyle.ClassicViridis => PaletteValueViridis(i, MagnitudeIndexRange),
                    SeSpectrogramStyle.ClassicPlasma => PaletteValuePlasma(i, MagnitudeIndexRange),
                    SeSpectrogramStyle.ClassicInferno => PaletteValueInferno(i, MagnitudeIndexRange),
                    SeSpectrogramStyle.ClassicTurbo => PaletteValueTurbo(i, MagnitudeIndexRange),
                    SeSpectrogramStyle.Neon => PaletteValueNeon(i, MagnitudeIndexRange),
                    SeSpectrogramStyle.Glassline => PaletteValueGradient(i, GlasslineStops),
                    SeSpectrogramStyle.Ember => PaletteValueGradient(i, EmberStops),
                    _ => PaletteValue(i, MagnitudeIndexRange),
                };
            }

            return palette;
        }

        private static readonly SKColor[] GlasslineStops =
        [
            new(16, 26, 33), new(25, 48, 55), new(50, 114, 108), new(103, 185, 162), new(211, 248, 223),
        ];

        private static readonly SKColor[] EmberStops =
        [
            new(23, 21, 24), new(72, 39, 38), new(151, 72, 46), new(235, 155, 81), new(255, 241, 190),
        ];

        private static SKColor PaletteValueGradient(int index, SKColor[] stops)
        {
            var position = Math.Clamp((index - 45) / 180.0, 0, 1) * (stops.Length - 1);
            var first = Math.Min((int)position, stops.Length - 2);
            var fraction = position - first;
            var low = stops[first];
            var high = stops[first + 1];

            return new SKColor(
                (byte)(low.Red + (high.Red - low.Red) * fraction),
                (byte)(low.Green + (high.Green - low.Green) * fraction),
                (byte)(low.Blue + (high.Blue - low.Blue) * fraction));
        }

        private static SKColor PaletteValue(int x, int range)
        {
            double g;
            double r;
            double b;

            double r4 = range / 4.0;
            const double u = 255;

            if (x < r4)
            {
                b = x / r4;
                g = 0;
                r = 0;
            }
            else if (x < 2 * r4)
            {
                b = (1 - (x - r4) / r4);
                g = 1 - b;
                r = 0;
            }
            else if (x < 3 * r4)
            {
                b = 0;
                g = (2 - (x - r4) / r4);
                r = 1 - g;
            }
            else
            {
                b = (x - 3 * r4) / r4;
                g = 0;
                r = 1 - b;
            }

            r = ((int)(Math.Sqrt(r) * u)) & 0xff;
            g = ((int)(Math.Sqrt(g) * u)) & 0xff;
            b = ((int)(Math.Sqrt(b) * u)) & 0xff;

            return new SKColor((byte)r, (byte)g, (byte)b);
        }

        /// <summary>
        /// Fancy green-to-orange palette matching the Fancy waveform style:
        /// silence → dark green (0,70,0) → vivid green → amber → orange (255,165,0) → bright warm peak
        /// </summary>
        private static SKColor PaletteValueViridis(int x, int range)
        {
            double t = (double)x / range;

            double r, g, b;

            if (t < 0.18)
            {
                // Black → dark green  (matching WaveformColor base: 0,70,0)
                double localT = t / 0.18;
                r = 0.0;
                g = 0.274 * localT;
                b = 0.0;
            }
            else if (t < 0.42)
            {
                // Dark green → vivid green
                double localT = (t - 0.18) / 0.24;
                r = 0.06 * localT;
                g = 0.274 + (0.780 - 0.274) * localT;
                b = 0.06 * localT;
            }
            else if (t < 0.62)
            {
                // Vivid green → yellow-green (red rises, blue fades)
                double localT = (t - 0.42) / 0.20;
                r = 0.06 + (0.55 - 0.06) * localT;
                g = 0.780 + (0.920 - 0.780) * localT;
                b = 0.06 * (1.0 - localT);
            }
            else if (t < 0.80)
            {
                // Yellow-green → amber
                double localT = (t - 0.62) / 0.18;
                r = 0.55 + (0.95 - 0.55) * localT;
                g = 0.920 - (0.920 - 0.740) * localT;
                b = 0.0;
            }
            else if (t < 0.93)
            {
                // Amber → orange  (matching WaveformFancyHighColor: 255,165,0)
                double localT = (t - 0.80) / 0.13;
                r = 0.95 + (1.000 - 0.95) * localT;
                g = 0.740 - (0.740 - 0.647) * localT;
                b = 0.0;
            }
            else
            {
                // Orange → bright warm highlight at peak
                double localT = (t - 0.93) / 0.07;
                r = 1.0;
                g = 0.647 + (0.880 - 0.647) * localT;
                b = 0.50 * localT;
            }

            r = Math.Max(0, Math.Min(1, r));
            g = Math.Max(0, Math.Min(1, g));
            b = Math.Max(0, Math.Min(1, b));

            return new SKColor((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }

        /// <summary>
        /// Neon palette: black → deep violet → electric cyan → neon green → white-hot peak
        /// </summary>
        private static SKColor PaletteValueNeon(int x, int range)
        {
            double t = (double)x / range;
            double r, g, b;

            if (t < 0.20)
            {
                // Black → deep violet
                double lt = t / 0.20;
                r = 0.35 * lt;
                g = 0.0;
                b = 0.55 * lt;
            }
            else if (t < 0.42)
            {
                // Deep violet → electric blue-cyan
                double lt = (t - 0.20) / 0.22;
                r = 0.35 - 0.35 * lt;
                g = 0.60 * lt;
                b = 0.55 + 0.45 * lt;
            }
            else if (t < 0.65)
            {
                // Electric cyan → neon green
                double lt = (t - 0.42) / 0.23;
                r = 0.10 * lt;
                g = 0.60 + 0.40 * lt;
                b = 1.00 - 0.85 * lt;
            }
            else if (t < 0.87)
            {
                // Neon green → bright yellow
                double lt = (t - 0.65) / 0.22;
                r = 0.10 + 0.90 * lt;
                g = 1.00;
                b = 0.15 * lt;
            }
            else
            {
                // Bright yellow → white-hot peak
                double lt = (t - 0.87) / 0.13;
                r = 1.0;
                g = 1.0;
                b = 0.15 + 0.85 * lt;
            }

            r = Math.Max(0, Math.Min(1, r));
            g = Math.Max(0, Math.Min(1, g));
            b = Math.Max(0, Math.Min(1, b));

            return new SKColor((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }

        /// <summary>
        /// Plasma color palette - perceptually uniform color scheme from deep blue/purple through pink to yellow
        /// </summary>
        private static SKColor PaletteValuePlasma(int x, int range)
        {
            double t = (double)x / range;

            // Plasma polynomial approximation
            double r = 0.050383 + t * (2.176514 + t * (-2.689460 + t * (6.130348 + t * (-11.107290 + t * (10.024779 + t * (-3.657430))))));
            double g = 0.029803 + t * (0.280267 + t * (2.645293 + t * (-5.336825 + t * (4.481445 + t * (-1.355430)))));
            double b = 0.527975 + t * (0.600417 + t * (1.412440 + t * (-11.930240 + t * (20.434160 + t * (-12.791690)))));

            // Fade to black at low magnitudes so silence renders as black rather than blue
            double fade = Math.Min(1.0, t / 0.15);
            r *= fade;
            g *= fade;
            b *= fade;

            // Clamp and convert to bytes
            r = Math.Max(0, Math.Min(1, r));
            g = Math.Max(0, Math.Min(1, g));
            b = Math.Max(0, Math.Min(1, b));

            return new SKColor((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }

        /// <summary>
        /// Inferno color palette - high contrast black to white through red, orange, and yellow
        /// </summary>
        private static SKColor PaletteValueInferno(int x, int range)
        {
            double t = (double)x / range;

            // Inferno polynomial approximation
            double r = 0.001462 + t * (1.217761 + t * (1.795470 + t * (-7.361869 + t * (13.446884 + t * (-9.555991 + t * 2.455710)))));
            double g = 0.000466 + t * (0.125098 + t * (3.875940 + t * (-10.418160 + t * (11.001100 + t * (-4.909755)))));
            double b = 0.013866 + t * (2.565590 + t * (-6.945260 + t * (9.287860 + t * (-5.684940 + t * 1.316750))));

            // Clamp and convert to bytes
            r = Math.Max(0, Math.Min(1, r));
            g = Math.Max(0, Math.Min(1, g));
            b = Math.Max(0, Math.Min(1, b));

            return new SKColor((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }

        /// <summary>
        /// Turbo color palette - high contrast rainbow-like palette optimized for maximum perceptual contrast
        /// </summary>
        private static SKColor PaletteValueTurbo(int x, int range)
        {
            double t = (double)x / range;

            // Enhanced Turbo with more contrast and color saturation
            // Using a modified approach with wider color gamut
            double r, g, b;

            if (t < 0.125)
            {
                // Deep blue to cyan
                double localT = t / 0.125;
                r = 0.0;
                g = 0.3 * localT;
                b = 0.5 + 0.5 * localT;
            }
            else if (t < 0.25)
            {
                // Cyan to green
                double localT = (t - 0.125) / 0.125;
                r = 0.0;
                g = 0.3 + 0.7 * localT;
                b = 1.0 - 0.5 * localT;
            }
            else if (t < 0.375)
            {
                // Green to yellow-green
                double localT = (t - 0.25) / 0.125;
                r = 0.6 * localT;
                g = 1.0;
                b = 0.5 - 0.5 * localT;
            }
            else if (t < 0.5)
            {
                // Yellow-green to yellow
                double localT = (t - 0.375) / 0.125;
                r = 0.6 + 0.4 * localT;
                g = 1.0;
                b = 0.0;
            }
            else if (t < 0.625)
            {
                // Yellow to orange
                double localT = (t - 0.5) / 0.125;
                r = 1.0;
                g = 1.0 - 0.3 * localT;
                b = 0.0;
            }
            else if (t < 0.75)
            {
                // Orange to red-orange
                double localT = (t - 0.625) / 0.125;
                r = 1.0;
                g = 0.7 - 0.4 * localT;
                b = 0.2 * localT;
            }
            else if (t < 0.875)
            {
                // Red-orange to magenta
                double localT = (t - 0.75) / 0.125;
                r = 1.0;
                g = 0.3 - 0.3 * localT;
                b = 0.2 + 0.5 * localT;
            }
            else
            {
                // Magenta to bright pink/white
                double localT = (t - 0.875) / 0.125;
                r = 1.0;
                g = 0.4 * localT;
                b = 0.7 + 0.3 * localT;
            }

            // Apply gamma correction for better perceptual uniformity and increased contrast
            r = Math.Pow(r, 0.8);
            g = Math.Pow(g, 0.8);
            b = Math.Pow(b, 0.8);

            // Clamp and convert to bytes
            r = Math.Max(0, Math.Min(1, r));
            g = Math.Max(0, Math.Min(1, g));
            b = Math.Max(0, Math.Min(1, b));

            return new SKColor((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }

        /// Maps magnitudes in the range [-decibelRange .. 0] dB to palette index values in the range [0 .. indexMax]
        private class MagnitudeToIndexMapper
        {
            private readonly double _minMagnitude;
            private readonly double _multiplier;
            private readonly double _addend;

            public MagnitudeToIndexMapper(double decibelRange, int indexMax)
            {
                double mappingScale = indexMax / decibelRange;
                _minMagnitude = Math.Pow(10.0, -decibelRange / 20.0);
                _multiplier = 20.0 * mappingScale;
                _addend = decibelRange * mappingScale;
            }

            public int Map(double magnitude)
            {
                return magnitude >= _minMagnitude ? (int)(Math.Log10(magnitude) * _multiplier + _addend) : 0;
            }

            // Less optimized but readable version of the above
            public static int Map(double magnitude, double decibelRange, int indexMax)
            {
                if (Math.Abs(magnitude) < 0.01)
                {
                    return 0;
                }

                double decibelLevel = 20.0 * Math.Log10(magnitude);
                return decibelLevel >= -decibelRange ? (int)(indexMax * (decibelLevel + decibelRange) / decibelRange) : 0;
            }
        }
    }
}
