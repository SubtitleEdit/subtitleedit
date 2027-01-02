using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Nikse.SubtitleEdit.Core.VobSub
{
    /// <summary>
    /// UDF 1.02 / ISO 9660 bridge for the single-title layout produced by DvdVideoWriter.
    /// Both file systems reference the same sectors. See ECMA TR/71, especially Annex A.
    /// </summary>
    public sealed partial class DvdIsoWriter
    {
        private const int Block = 2048;
        private const int Partition = 272;
        private const int Manager = 304;
        private const int FirstTitle = Manager + 32;
        private readonly string _label;
        private readonly DateTime _time = DateTime.UtcNow;
        private readonly List<DiscFile> _files = new List<DiscFile>();
        private readonly int _sectors;

        private sealed class DiscFile
        {
            public string Path;
            public string Name;
            public int Sector;
            public int Size;
            public int Entry;
        }

        public long ImageSize => (long)_sectors * Block;

        public static string VolumeLabel(string name)
        {
            // Use the common subset of ISO d-characters and a 32-byte UDF d-string.
            var result = new StringBuilder();
            foreach (var c in name.ToUpperInvariant())
            {
                if (result.Length == 30)
                {
                    break;
                }

                result.Append(c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' ? c : '_');
            }

            var label = result.ToString().Trim('_');
            return label.Length == 0 ? "DVD_VIDEO" : label;
        }

        public DvdIsoWriter(string videoTs, string label)
        {
            _label = VolumeLabel(label);
            var position = Manager;
            void Add(string name)
            {
                var file = new FileInfo(Path.Combine(videoTs, name));
                if (!file.Exists || file.Length == 0 || file.Length % Block != 0 || file.Length >= 1L << 30)
                {
                    throw new InvalidDataException($"Missing or invalid DVD file: {name}");
                }

                _files.Add(new DiscFile { Name = name, Path = file.FullName, Sector = position,
                    Size = (int)file.Length, Entry = 8 + _files.Count });
                position += (int)(file.Length / Block);
            }

            // The VMG declares the title set at relative sector 32. Keep its IFO
            // and backup in separate 16-sector error correction blocks.
            Add("VIDEO_TS.IFO");
            if (position > Manager + 16)
            {
                throw new InvalidDataException("Unexpected DVD manager size.");
            }

            position = Manager + 16;
            Add("VIDEO_TS.BUP");
            if (position > FirstTitle)
            {
                throw new InvalidDataException("Unexpected DVD manager backup size.");
            }

            position = FirstTitle;
            Add("VTS_01_0.IFO");
            var count = Directory.GetFiles(videoTs, "VTS_01_*.VOB").Length;
            if (count < 1 || count > 9)
            {
                throw new InvalidDataException("Expected one to nine DVD title VOBs.");
            }

            for (var i = 1; i <= count; i++)
            {
                Add($"VTS_01_{i}.VOB");
            }

            Add("VTS_01_0.BUP");
            _sectors = (position + 16) & ~15; // include the final UDF anchor
        }

        /// <summary>Write a complete image sequentially, leaving the destination open.</summary>
        public void Write(Stream destination, Action<double> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (destination.CanSeek && (destination.Position != 0 || destination.Length != 0))
            {
                throw new ArgumentException("ISO output requires an empty stream.", nameof(destination));
            }

            var header = new byte[Manager * Block];
            WriteIso(header);
            WriteUdf(header);
            destination.Write(header, 0, header.Length);
            var buffer = new byte[256 * 1024];
            long written = header.Length;

            void PadTo(int sector)
            {
                var bytes = checked((int)(sector * (long)Block - written));
                Array.Clear(buffer, 0, bytes);
                destination.Write(buffer, 0, bytes);
                written += bytes;
            }

            foreach (var file in _files)
            {
                PadTo(file.Sector);
                using var input = File.OpenRead(file.Path);
                if (input.Length != file.Size)
                {
                    throw new IOException("DVD file size changed during ISO creation.");
                }

                var remaining = file.Size;
                while (remaining > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var read = input.Read(buffer, 0, Math.Min(remaining, buffer.Length));
                    if (read == 0)
                    {
                        throw new EndOfStreamException();
                    }

                    destination.Write(buffer, 0, read);
                    written += read;
                    remaining -= read;
                    progress?.Invoke((double)written / ImageSize);
                }
            }

            token.ThrowIfCancellationRequested();
            PadTo(_sectors - 1);
            var anchor = new byte[Block];
            Anchor(anchor, _sectors - 1);
            destination.Write(anchor, 0, Block);
            progress?.Invoke(1);
        }

        private static void Text(Span<byte> data, int offset, string text) =>
            Encoding.ASCII.GetBytes(text.AsSpan(), data.Slice(offset));

        private static void Le16(Span<byte> data, int offset, int value) =>
            BinaryPrimitives.WriteUInt16LittleEndian(data.Slice(offset), checked((ushort)value));

        private static void Le32(Span<byte> data, int offset, int value) =>
            BinaryPrimitives.WriteInt32LittleEndian(data.Slice(offset), value);

        private static void Both16(Span<byte> data, int offset, int value)
        {
            Le16(data, offset, value);
            BinaryPrimitives.WriteUInt16BigEndian(data.Slice(offset + 2), (ushort)value);
        }

        private static void Both32(Span<byte> data, int offset, int value)
        {
            Le32(data, offset, value);
            BinaryPrimitives.WriteInt32BigEndian(data.Slice(offset + 4), value);
        }

        private void WriteIso(byte[] header)
        {
            const int root = 259;
            var pvd = header.AsSpan(16 * Block, Block);
            pvd[0] = 1;
            Text(pvd, 1, "CD001");
            pvd[6] = 1;
            pvd.Slice(8, 64).Fill(32);
            Text(pvd, 40, _label);
            Both32(pvd, 80, _sectors);
            Both16(pvd, 120, 1);
            Both16(pvd, 124, 1);
            Both16(pvd, 128, Block);
            Le32(pvd, 140, 257);
            BinaryPrimitives.WriteInt32BigEndian(pvd.Slice(148), 258);
            DirectoryRecord(pvd.Slice(156), "\0", root, Block, true, true);
            pvd.Slice(190, 623).Fill(32);
            Text(pvd, 190, _label);
            Text(pvd, 574, "SUBTITLE EDIT");
            var stamp = _time.ToString("yyyyMMddHHmmssff", CultureInfo.InvariantCulture);
            Text(pvd, 813, stamp);
            Text(pvd, 830, stamp);
            Text(pvd, 847, "0000000000000000");
            Text(pvd, 864, stamp);
            pvd[881] = 1;
            header[17 * Block] = 255;
            Text(header, 17 * Block + 1, "CD001");
            header[17 * Block + 6] = 1;

            var names = new[] { "\0", "AUDIO_TS", "VIDEO_TS" };
            var pathSize = 0;
            for (var i = 0; i < names.Length; i++)
            {
                var sector = root + i;
                var name = names[i];
                var little = header.AsSpan(257 * Block + pathSize);
                var big = header.AsSpan(258 * Block + pathSize);
                little[0] = big[0] = (byte)name.Length;
                Le32(little, 2, sector);
                BinaryPrimitives.WriteInt32BigEndian(big.Slice(2), sector);
                Le16(little, 6, 1);
                BinaryPrimitives.WriteUInt16BigEndian(big.Slice(6), 1);
                Text(little, 8, name);
                Text(big, 8, name);
                pathSize += 8 + name.Length + name.Length % 2;

                var records = header.AsSpan(sector * Block, Block);
                var used = DirectoryRecord(records, "\0", sector, Block, true);
                used += DirectoryRecord(records.Slice(used), "\u0001", root, Block, true);
                if (i == 0)
                {
                    used += DirectoryRecord(records.Slice(used), names[1], root + 1, Block, true);
                    DirectoryRecord(records.Slice(used), names[2], root + 2, Block, true);
                }
                else if (i == 2)
                {
                    foreach (var file in _files.OrderBy(f => f.Name, StringComparer.Ordinal))
                    {
                        used += DirectoryRecord(records.Slice(used), file.Name + ";1", file.Sector, file.Size, false);
                    }
                }
            }

            Both32(pvd, 132, pathSize);
        }

        private int DirectoryRecord(Span<byte> record, string name, int sector, int size, bool directory, bool primary = false)
        {
            // Six zero system-use bytes carry unrestricted DVD copyright management information.
            var length = 33 + name.Length + (name.Length % 2 == 0 ? 1 : 0) + (primary ? 0 : 6);
            record[0] = (byte)length;
            Both32(record, 2, sector);
            Both32(record, 10, size);
            record[18] = (byte)(_time.Year - 1900);
            DateFields(record.Slice(19));
            record[25] = (byte)(directory ? 2 : 0);
            Both16(record, 28, 1);
            record[32] = (byte)name.Length;
            Text(record, 33, name);
            return length;
        }

        private void DateFields(Span<byte> data)
        {
            data[0] = (byte)_time.Month;
            data[1] = (byte)_time.Day;
            data[2] = (byte)_time.Hour;
            data[3] = (byte)_time.Minute;
            data[4] = (byte)_time.Second;
        }
    }
}
