using Nikse.SubtitleEdit.Core.Common;
using System;
using System.IO;
using System.Threading;

namespace Nikse.SubtitleEdit.Core.VobSub
{
    public sealed partial class DvdVideoWriter
    {
        // A UDF short allocation descriptor must fit in 30 bits. Split on a DVD ECC block.
        private const int SectorsPerFile = 1024 * 1024 * 1024 / SectorSize - 16;
        private const int Pci = 45;
        private const int Dsi = 1031;
        private const int Search = Dsi + 234;
        private const int Sync = Search + 42 * 4;
        private const uint EndOfCell = 0x3fffffff;
        private const uint HasVideo = 0x80000000;

        private void WriteVobs(Stream input, string folder, Title title, Action<double> progress, CancellationToken token)
        {
            var buffer = new byte[128 * 1024];
            var unit = 0;
            var sector = 0;
            while (sector < title.Sectors)
            {
                var number = sector / SectorsPerFile + 1;
                using var output = new FileStream(Path.Combine(folder, $"VTS_01_{number}.VOB"), FileMode.CreateNew, FileAccess.Write);
                var end = Math.Min(title.Sectors, sector + SectorsPerFile);
                while (sector < end)
                {
                    token.ThrowIfCancellationRequested();
                    var sectors = Math.Min(end - sector, buffer.Length / SectorSize);
                    var length = sectors * SectorSize;
                    if (input.ReadFully(buffer, 0, length) != length)
                    {
                        throw new EndOfStreamException();
                    }

                    while (unit < title.Units.Count && title.Units[unit].Sector < sector + sectors)
                    {
                        var offset = (title.Units[unit].Sector - sector) * SectorSize;
                        WriteNavigation(buffer, offset, title, unit++);
                    }

                    output.Write(buffer, 0, length);
                    sector += sectors;
                    progress?.Invoke(0.5 + 0.5 * sector / title.Sectors);
                }
            }
        }

        private void WriteNavigation(byte[] data, int offset, Title title, int index)
        {
            var unit = title.Units[index];
            var elapsed = unit.Start - title.Units[title.CellStarts[unit.Cell - 1]].Start;
            var pci = offset + Pci;
            var dsi = offset + Dsi;
            Array.Clear(data, pci, 1024 - Pci);
            Array.Clear(data, dsi, SectorSize - Dsi);

            // Presentation control information (PCI_GI).
            Put32(data, pci, unit.Sector);
            Put32(data, pci + 12, unit.Start);
            Put32(data, pci + 16, unit.End);
            PutTime(data, pci + 24, elapsed);

            // Data search information (DSI_GI). Decode the 90 kHz SCR base from the pack header.
            var scr = ((long)(data[offset + 4] & 0x38) << 27) | ((long)(data[offset + 4] & 3) << 28) |
                      ((long)data[offset + 5] << 20) | ((long)(data[offset + 6] & 0xf8) << 12) |
                      ((long)(data[offset + 6] & 3) << 13) | ((long)data[offset + 7] << 5) |
                      (uint)(data[offset + 8] >> 3);
            Put32(data, dsi, scr);
            Put32(data, dsi + 4, unit.Sector);
            Put32(data, dsi + 8, unit.LastSector - unit.Sector);
            for (var i = 0; i < 3; i++)
            {
                Put32(data, dsi + 12 + i * 4, unit.References[i]);
            }

            Put16(data, dsi + 24, 1);
            data[dsi + 27] = (byte)unit.Cell;
            PutTime(data, dsi + 28, elapsed);
            Put32(data, dsi + 44, title.Start);
            Put32(data, dsi + 48, title.End);

            // VOBU_SRI pointers are unsigned distances, valid only inside this cell.
            var next = Link(title, unit, index + 1);
            var prev = Link(title, unit, index - 1);
            Put32(data, offset + Search, next | HasVideo);
            Put32(data, offset + Search + 20 * 4, next);
            Put32(data, offset + Search + 21 * 4, prev);
            Put32(data, offset + Search + 41 * 4, prev | HasVideo);
            var forward = index;
            var backward = index;
            for (var i = 0; i < 19; i++)
            {
                // Half-second intervals through 7.5s, then 10, 30, 60 and 120s.
                var halfSeconds = i switch { 15 => 20, 16 => 60, 17 => 120, 18 => 240, _ => i + 1 };
                var distance = halfSeconds * Clock / 2;
                Put32(data, offset + Search + (19 - i) * 4, Seek(title, unit, unit.Start + distance, ref forward));
                Put32(data, offset + Search + (22 + i) * 4, Seek(title, unit, unit.Start - distance, ref backward));
            }

            for (var i = 0; i < _audioCount; i++)
            {
                Put16(data, offset + Sync + i * 2, unit.Audio[i]);
            }
        }

        private static uint Link(Title title, Unit unit, int index)
        {
            if (index < 0 || index >= title.Units.Count || title.Units[index].Cell != unit.Cell)
            {
                return EndOfCell;
            }

            return HasVideo | (uint)Math.Abs(title.Units[index].Sector - unit.Sector);
        }

        private static uint Seek(Title title, Unit unit, long time, ref int closer)
        {
            if (time < title.Start || time >= title.End)
            {
                return EndOfCell;
            }

            var target = UnitAt(title, time);
            var link = Link(title, unit, target);
            // SRI bit 30 signals intervening VOBUs between successive search entries.
            if (link != EndOfCell && Math.Abs(target - closer) > 1)
            {
                link |= 0x40000000;
            }

            closer = target;
            return link;
        }

        private static int UnitAt(Title title, long time)
        {
            var low = 0;
            var high = title.Units.Count - 1;
            while (low < high)
            {
                var mid = (low + high) / 2;
                if (title.Units[mid].End <= time)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid;
                }
            }

            return low;
        }
    }
}
