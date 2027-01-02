using System;
using System.IO;
using System.Text;

namespace Nikse.SubtitleEdit.Core.VobSub
{
    public sealed partial class DvdVideoWriter
    {
        private static int Sectors(int bytes) => (bytes + SectorSize - 1) / SectorSize;

        private void WriteInformation(string folder, Title title)
        {
            var cells = title.CellStarts.Count;
            // Each table starts on its own sector. Program chains and both maps can span sectors.
            const int parts = SectorSize;
            const int chains = 2 * SectorSize;
            const int programMap = 0xfc;
            var playback = programMap + cells;
            var positions = playback + cells * 24;
            var chainSize = 16 + positions + cells * 4;
            var times = chains + Sectors(chainSize) * SectorSize;
            var seconds = (int)((title.End - title.Start - 1) / Clock);
            var addresses = times + Sectors(16 + seconds * 4) * SectorSize;
            var units = addresses + SectorSize;
            var size = units + Sectors(4 + title.Units.Count * 4) * SectorSize;
            var vts = new byte[size];
            Header(vts, "DVDVIDEO-VTS", 2 * Sectors(size) + title.Sectors);
            Put32(vts, 0x80, SectorSize - 1);
            Put32(vts, 0xc4, Sectors(size)); // first title VOB
            Put32(vts, 0xc8, parts / SectorSize);
            Put32(vts, 0xcc, chains / SectorSize);
            Put32(vts, 0xd4, times / SectorSize);
            Put32(vts, 0xe0, addresses / SectorSize);
            Put32(vts, 0xe4, units / SectorSize);
            Attributes(vts, 0x200);

            // One title, one program chain, one program and one cell per chapter.
            Table(vts, parts, 12 + cells * 4);
            Put32(vts, parts + 8, 12);
            Table(vts, chains, chainSize);
            vts[chains + 8] = 0x81; // entry PGC for title 1
            Put32(vts, chains + 12, 16);
            var pgc = chains + 16;
            vts[pgc + 2] = vts[pgc + 3] = (byte)cells;
            PutTime(vts, pgc + 4, title.End - title.Start);
            for (var i = 0; i < _audioCount; i++)
            {
                vts[pgc + 12 + i * 2] = (byte)(0x80 + i);
            }

            for (var i = 0; i < 16; i++)
            {
                Put32(vts, pgc + 0xa4 + 4 * i, 0x108080); // black palette
            }

            Put16(vts, pgc + 0xe4, 0xec);
            Put16(vts, pgc + 0xe6, programMap);
            Put16(vts, pgc + 0xe8, playback);
            Put16(vts, pgc + 0xea, positions);
            Put16(vts, pgc + 0xee, 1); // one post-command
            Put16(vts, pgc + 0xf2, 15);
            Put16(vts, pgc + 0xf4, 0x3001); // Exit at end of title

            Table(vts, addresses, 8 + cells * 12);
            for (var i = 0; i < cells; i++)
            {
                var first = title.Units[title.CellStarts[i]];
                var last = title.Units[(i + 1 == cells ? title.Units.Count : title.CellStarts[i + 1]) - 1];
                Put16(vts, parts + 12 + 4 * i, 1);
                Put16(vts, parts + 14 + 4 * i, i + 1);
                vts[pgc + programMap + i] = (byte)(i + 1);

                var cell = pgc + playback + i * 24;
                vts[cell] = (byte)(i == 0 ? 2 : 8); // initial STC reset, then seamless playback
                PutTime(vts, cell + 4, last.End - first.Start);
                Put32(vts, cell + 8, first.Sector);
                Put32(vts, cell + 16, last.Sector);
                Put32(vts, cell + 20, last.LastSector);
                Put16(vts, pgc + positions + i * 4, 1);
                vts[pgc + positions + i * 4 + 3] = (byte)(i + 1);

                var entry = addresses + 8 + i * 12;
                Put16(vts, entry, 1);
                vts[entry + 2] = (byte)(i + 1);
                Put32(vts, entry + 4, first.Sector);
                Put32(vts, entry + 8, last.LastSector);
            }

            // Time map in one-second steps and complete VOBU sector address map.
            Table(vts, times, 16 + seconds * 4);
            Put32(vts, times + 8, 12);
            vts[times + 12] = 1;
            Put16(vts, times + 14, seconds);
            for (var i = 0; i < seconds; i++)
            {
                var index = UnitAt(title, title.Start + (i + 1L) * Clock);
                Put32(vts, times + 16 + i * 4, title.Units[index].Sector);
            }

            Put32(vts, units, 3 + title.Units.Count * 4);
            for (var i = 0; i < title.Units.Count; i++)
            {
                Put32(vts, units + 4 + i * 4, title.Units[i].Sector);
            }

            Save(folder, "VTS_01_0", vts);
            Save(folder, "VIDEO_TS", Manager(cells));
        }

        private byte[] Manager(int cells)
        {
            // VMGI_MAT, title search pointer table, and title set attributes.
            var vmg = new byte[3 * SectorSize];
            const int firstTitleSector = 32; // VIDEO_TS.IFO and backup with DVD-Video padding
            Header(vmg, "DVDVIDEO-VMG", firstTitleSector);
            Put16(vmg, 0x26, 1);
            Put16(vmg, 0x28, 1);
            vmg[0x2a] = 1;
            Put16(vmg, 0x3e, 1);
            Encoding.ASCII.GetBytes("Subtitle Edit").CopyTo(vmg, 0x40);
            Put32(vmg, 0x80, 0x4fb);
            Put32(vmg, 0x84, 0x400);
            Put32(vmg, 0xc4, 1);
            Put32(vmg, 0xd0, 2);

            // First-play PGC executes JumpTT 1.
            PutTime(vmg, 0x404, 0);
            Put16(vmg, 0x4e4, 0xec);
            Put16(vmg, 0x4ec, 1);
            Put16(vmg, 0x4f2, 15);
            Put16(vmg, 0x4f4, 0x3002);
            vmg[0x4f9] = 1;

            Table(vmg, SectorSize, 20);
            vmg[SectorSize + 8] = 0x3c;
            vmg[SectorSize + 9] = 1;
            Put16(vmg, SectorSize + 10, cells);
            vmg[SectorSize + 14] = vmg[SectorSize + 15] = 1;
            Put32(vmg, SectorSize + 16, firstTitleSector);

            const int attributes = 2 * SectorSize;
            Table(vmg, attributes, 12 + 0x308);
            Put32(vmg, attributes + 8, 12);
            Put32(vmg, attributes + 12, 0x307);
            Attributes(vmg, attributes + 12 + 0x108);
            return vmg;
        }

        private void Attributes(byte[] data, int offset)
        {
            data[offset] = (byte)(0x40 | (_pal ? 0x10 : 0) | (_wide ? 0x0c : 3));
            data[offset + 1] = (byte)_captions;
            data[offset + 3] = (byte)_audioCount;
            for (var i = 0; i < _audioCount; i++)
            {
                data[offset + 5 + i * 8] = 0xc1; // AC-3, 48 kHz, stereo
            }
        }

        private static void Header(byte[] data, string id, int totalSectors)
        {
            Encoding.ASCII.GetBytes(id).CopyTo(data, 0);
            Put32(data, 12, totalSectors - 1);
            Put32(data, 28, data.Length / SectorSize - 1);
            data[33] = 0x11;
        }

        private static void Table(byte[] data, int offset, int length)
        {
            Put16(data, offset, 1);
            Put32(data, offset + 4, length - 1);
        }

        private static void Save(string folder, string name, byte[] bytes)
        {
            File.WriteAllBytes(Path.Combine(folder, name + ".IFO"), bytes);
            File.WriteAllBytes(Path.Combine(folder, name + ".BUP"), bytes);
        }
    }
}
