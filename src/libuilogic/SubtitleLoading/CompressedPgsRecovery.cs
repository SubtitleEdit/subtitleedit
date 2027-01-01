using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Nikse.SubtitleEdit.UiLogic.SubtitleLoading;

/// <summary>
/// Salvages untimed images from a damaged export containing concatenated zlib
/// display sets interrupted by PG headers. This is not a normal SUP variant.
/// </summary>
public static class CompressedPgsRecovery
{
    private const int MaxInput = 32 * 1024 * 1024;
    private const int MaxOutput = 128 * 1024 * 1024;
    private const int MaxDisplaySet = 8 * 1024 * 1024;

    public static bool IsCandidate(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Span<byte> header = stackalloc byte[12];
        return file.Length is >= 12 and <= MaxInput && file.ReadAtLeast(header, header.Length) == header.Length &&
               IsHeader(header) && header[10] == 0x78 && header[11] == 0xda;
    }

    private static bool IsHeader(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 10 && bytes[0] == 'P' && bytes[1] == 'G' &&
        BinaryPrimitives.ReadUInt32BigEndian(bytes[6..]) == 0;

    public static List<BluRaySupParser.PcsData> Load(string path, StringBuilder log)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (file.Length is < 12 or > MaxInput)
        {
            return [];
        }

        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        if (!IsHeader(bytes) || bytes[10] != 0x78 || bytes[11] != 0xda)
        {
            return [];
        }

        // Headers can appear inside a compressed block. Their timestamps
        // cannot be mapped to individual display sets.
        var length = 0;
        for (var i = 0; i < bytes.Length;)
        {
            if (IsHeader(bytes.AsSpan(i)))
            {
                i += 10;
            }
            else
            {
                bytes[length++] = bytes[i++];
            }
        }

        using var input = new MemberStream(bytes, length);
        var blocks = new List<MatroskaSubtitle>();
        var total = 0;
        using var raw = new MemoryStream();
        var buffer = new byte[16384];
        while (input.Position < input.Length)
        {
            raw.SetLength(0);
            try
            {
                using var zlib = new ZLibStream(input, CompressionMode.Decompress, leaveOpen: true);
                int count;
                while ((count = zlib.Read(buffer)) > 0)
                {
                    if (total + count > MaxOutput || raw.Length + count > MaxDisplaySet)
                    {
                        return [];
                    }

                    raw.Write(buffer, 0, count);
                    total += count;
                }

                if (IsDisplaySet(raw.GetBuffer().AsSpan(0, (int)raw.Length)))
                {
                    // Give each display set a separate time before parsing so
                    // the parser does not coalesce images with identical timestamps.
                    blocks.Add(new MatroskaSubtitle(raw.ToArray(), blocks.Count * 1000L));
                    continue;
                }
            }
            catch (InvalidDataException)
            {
                // Preserve only previously completed display sets.
            }

            log.AppendLine("Stopped at an incomplete or damaged compressed PGS display set.");
            break;
        }

        return BluRaySupParser.ParseBluRaySupFromMatroska(blocks, new MatroskaTrackInfo());
    }

    private static bool IsDisplaySet(ReadOnlySpan<byte> data)
    {
        if (data.Length < 14 || data[0] != 0x16)
        {
            return false;
        }

        while (data.Length >= 3)
        {
            var size = BinaryPrimitives.ReadUInt16BigEndian(data[1..]);
            if (data[0] == 0x80)
            {
                return size == 0 && data.Length == 3;
            }

            if (data[0] is < 0x14 or > 0x17 || size > data.Length - 3 || (data[0] == 0x16 && size < 11))
            {
                return false;
            }

            data = data[(3 + size)..];
        }

        return false;
    }

    // ZLibStream can read ahead into the next member. No compressed
    // lengths are available here, so only expose one byte at a time.
    private sealed class MemberStream(byte[] bytes, int length) : MemoryStream(bytes, 0, length, false)
    {
        // A normal EOF can make ZLibStream return the entire payload even
        // when its checksum is missing. Require the inflater to finish first.
        private int ReadSize(int count)
        {
            if (count > 0 && Position == Length)
            {
                throw new InvalidDataException("Incomplete compressed PGS member.");
            }

            return Math.Min(count, 1);
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            base.Read(buffer, offset, ReadSize(count));

        public override int Read(Span<byte> buffer) => base.Read(buffer[..ReadSize(buffer.Length)]);
    }
}
