using System;
using System.Globalization;
using System.Linq;

namespace Nikse.SubtitleEdit.Core.VobSub
{
    public sealed partial class DvdIsoWriter
    {
        private const int Revision = 0x102;
        private const string Implementation = "*Subtitle Edit";

        private void WriteUdf(byte[] header)
        {
            // ECMA TR/71 volume recognition and main/reserve volume descriptor sequences.
            var identifiers = new[] { "BEA01", "NSR02", "TEA01" };
            for (var i = 0; i < identifiers.Length; i++)
            {
                var pos = (18 + i) * Block;
                Text(header, pos + 1, identifiers[i]);
                header[pos + 6] = 1;
            }

            VolumeSequence(header, 32);
            VolumeSequence(header, 48);
            var integrity = header.AsSpan(64 * Block, Block);
            Timestamp(integrity, 16);
            Le32(integrity, 28, 1); // closed volume
            Le32(integrity, 40, 18 + _files.Count); // next unique ID
            Le32(integrity, 72, 1);
            Le32(integrity, 76, 46);
            Le32(integrity, 84, _sectors - Partition - 1);
            Entity(integrity, 88, Implementation);
            Le32(integrity, 120, _files.Count);
            Le32(integrity, 124, 3);
            Le16(integrity, 128, Revision);
            Le16(integrity, 130, Revision);
            Le16(integrity, 132, Revision);
            Tag(integrity, 9, 64, 134);
            Tag(header.AsSpan(65 * Block), 8, 65);
            Anchor(header.AsSpan(256 * Block), 256);

            // Addresses below this point are partition-relative logical blocks.
            var set = header.AsSpan(Partition * Block, Block);
            Timestamp(set, 16);
            Le16(set, 28, 3);
            Le16(set, 30, 3);
            Le32(set, 32, 1);
            Le32(set, 36, 1);
            CharSet(set, 48);
            DString(set, 112, 128, _label);
            CharSet(set, 240);
            DString(set, 304, 32, _label);
            Extent(set, 400, Block, 2);
            Domain(set, 416);
            Tag(set, 256, 0);
            Tag(header.AsSpan((Partition + 1) * Block), 8, 1);

            DirectoryEntries(header, 2, 0);
            DirectoryEntries(header, 4, 16);
            DirectoryEntries(header, 6, 17);
            foreach (var file in _files)
            {
                FileEntry(header, file.Entry, file.Entry + 10, file.Sector - Partition, file.Size, false);
            }
        }

        private void VolumeSequence(byte[] header, int start)
        {
            var primary = header.AsSpan(start * Block, Block);
            DString(primary, 24, 32, _label);
            Le16(primary, 56, 1);
            Le16(primary, 58, 1);
            Le16(primary, 60, 2);
            Le16(primary, 62, 3);
            Le32(primary, 64, 1);
            Le32(primary, 68, 1);
            var time = ((_time.Year - 1980) << 25) | (_time.Month << 21) | (_time.Day << 16) |
                       (_time.Hour << 11) | (_time.Minute << 5) | (_time.Second / 2);
            DString(primary, 72, 128, time.ToString("X8", CultureInfo.InvariantCulture) + "00000000" + _label);
            CharSet(primary, 200);
            CharSet(primary, 264);
            Timestamp(primary, 376);
            Entity(primary, 388, Implementation);
            Tag(primary, 1, start);

            var info = header.AsSpan((start + 1) * Block, Block);
            Le32(info, 16, 1);
            Entity(info, 20, "*UDF LV Info", true);
            CharSet(info, 52);
            DString(info, 116, 128, _label);
            Entity(info, 352, Implementation);
            Tag(info, 4, start + 1);

            var partition = header.AsSpan((start + 2) * Block, Block);
            Le32(partition, 16, 2);
            Le16(partition, 20, 1);
            Entity(partition, 24, "+NSR02");
            Le32(partition, 184, 1); // read-only
            Le32(partition, 188, Partition);
            Le32(partition, 192, _sectors - Partition - 1);
            Entity(partition, 196, Implementation);
            Tag(partition, 5, start + 2);

            var logical = header.AsSpan((start + 3) * Block, Block);
            Le32(logical, 16, 3);
            CharSet(logical, 20);
            DString(logical, 84, 128, _label);
            Le32(logical, 212, Block);
            Domain(logical, 216);
            Extent(logical, 248, 2 * Block, 0);
            Le32(logical, 264, 6);
            Le32(logical, 268, 1);
            Entity(logical, 272, Implementation);
            Extent(logical, 432, 2 * Block, 64);
            logical[440] = 1; // type 1 partition map
            logical[441] = 6;
            Le16(logical, 442, 1);
            Tag(logical, 6, start + 3, 446);

            var free = header.AsSpan((start + 4) * Block, Block);
            Le32(free, 16, 4);
            Tag(free, 7, start + 4, 24);
            Tag(header.AsSpan((start + 5) * Block), 8, start + 5);
        }

        private static void Anchor(Span<byte> data, int sector)
        {
            Extent(data, 16, 16 * Block, 32);
            Extent(data, 24, 16 * Block, 48);
            Tag(data, 2, sector);
        }

        private void DirectoryEntries(byte[] header, int entry, int id)
        {
            var location = entry + 1;
            var data = header.AsSpan((Partition + location) * Block, Block);
            var used = Identifier(data, location, 2, "", 10); // parent
            if (entry == 2)
            {
                used += Identifier(data.Slice(used), location, 4, "AUDIO_TS", 2);
                used += Identifier(data.Slice(used), location, 6, "VIDEO_TS", 2);
            }
            else if (entry == 6)
            {
                foreach (var file in _files.OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    used += Identifier(data.Slice(used), location, file.Entry, file.Name, 0);
                }
            }

            FileEntry(header, entry, id, location, used, true);
        }

        private static int Identifier(Span<byte> data, int location, int entry, string name, byte flags)
        {
            Le16(data, 16, 1);
            data[18] = flags;
            Extent(data, 20, Block, entry);
            if (name.Length > 0)
            {
                data[19] = (byte)(name.Length + 1);
                data[38] = 8; // OSTA compressed Unicode, eight-bit characters
                Text(data, 39, name);
            }

            var size = (38 + data[19] + 3) & ~3;
            Tag(data, 257, location, size);
            return size;
        }

        private void FileEntry(byte[] header, int entry, int id, int location, int length, bool directory)
        {
            var data = header.AsSpan((Partition + entry) * Block, Block);
            Le16(data, 20, 4); // ICB strategy 4
            Le16(data, 24, 1);
            data[27] = (byte)(directory ? 4 : 5);
            Le16(data, 34, 0x210); // contiguous, non-relocatable, short allocation descriptor
            Le32(data, 36, -1);
            Le32(data, 40, -1);
            Le32(data, 44, directory ? 0x14a5 : 0x1084);
            Le16(data, 48, entry == 2 ? 3 : 1);
            Le32(data, 56, length);
            Le32(data, 64, (length + Block - 1) / Block);
            Timestamp(data, 72);
            Timestamp(data, 84);
            Timestamp(data, 96);
            Le32(data, 108, 1);
            Entity(data, 128, Implementation);
            Le32(data, 160, id);
            var attributes = directory ? 0 : 132;
            Le32(data, 168, attributes);
            Le32(data, 172, 8);
            if (!directory)
            {
                var ea = data.Slice(176, attributes);
                Le32(ea, 16, 24);
                Le32(ea, 20, attributes);
                Tag(ea, 262, entry, 24);
                Attribute(ea.Slice(24), "*UDF FreeEASpace", 52);
                Attribute(ea.Slice(76), "*UDF DVD CGMS Info", 56);
            }

            Extent(data, 176 + attributes, length, location);
            Tag(data, 261, entry, 184 + attributes);
        }

        private static void Attribute(Span<byte> data, string name, int length)
        {
            Le32(data, 0, 2048);
            data[4] = 1;
            Le32(data, 8, length);
            Le32(data, 12, length - 48);
            Entity(data, 16, name, true);
            var sum = 0;
            for (var i = 0; i < 48; i++)
            {
                sum += data[i];
            }

            Le16(data, 48, sum);
        }

        private static void Extent(Span<byte> data, int offset, int length, int location)
        {
            Le32(data, offset, length);
            Le32(data, offset + 4, location);
        }

        private static void CharSet(Span<byte> data, int offset) => Text(data, offset + 1, "OSTA Compressed Unicode");

        private static void Entity(Span<byte> data, int offset, string name, bool udf = false)
        {
            Text(data, offset + 1, name);
            if (udf)
            {
                Le16(data, offset + 24, Revision);
            }
        }

        private static void Domain(Span<byte> data, int offset)
        {
            Entity(data, offset, "*OSTA UDF Compliant", true);
            data[offset + 26] = 3;
        }

        private static void DString(Span<byte> data, int offset, int size, string value)
        {
            data[offset] = 8;
            Text(data, offset + 1, value);
            data[offset + size - 1] = (byte)(value.Length + 1);
        }

        private void Timestamp(Span<byte> data, int offset)
        {
            Le16(data, offset, 0x1000); // local time with zero offset from UTC
            Le16(data, offset + 2, _time.Year);
            DateFields(data.Slice(offset + 4));
        }

        private static void Tag(Span<byte> data, int type, int location, int length = 512)
        {
            Le16(data, 0, type);
            Le16(data, 2, 2);
            Le16(data, 6, 1);
            Le16(data, 10, length - 16);
            Le32(data, 12, location);

            // ECMA-167 descriptor CRC-16 covers the body, excluding the tag itself.
            ushort crc = 0;
            for (var i = 16; i < length; i++)
            {
                crc ^= (ushort)(data[i] << 8);
                for (var bit = 0; bit < 8; bit++)
                {
                    crc = (ushort)((crc << 1) ^ ((crc & 0x8000) == 0 ? 0 : 0x1021));
                }
            }

            Le16(data, 8, crc);
            for (var i = 0; i < 16; i++)
            {
                if (i != 4)
                {
                    data[4] += data[i];
                }
            }
        }
    }
}
