using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Nikse.SubtitleEdit.Core.VobSub
{
    /// <summary>
    /// Authors one menu-free title from FFmpeg's DVD muxer. Index the 2048-byte packs
    /// first, then replace the empty PCI/DSI payloads while copying to the title VOBs.
    /// All sector pointers remain relative to the start of the logical title VOB.
    /// </summary>
    public sealed partial class DvdVideoWriter
    {
        private const int SectorSize = 2048;
        private const int Clock = 90000;
        private readonly bool _pal;
        private readonly bool _wide;
        private readonly int _audioCount;
        private readonly int _captions;
        private readonly bool _chapters;

        public DvdVideoWriter(bool pal, bool wide, int audioCount, bool field1, bool field2, bool chapters)
        {
            if (audioCount < 0 || audioCount > 8)
            {
                throw new ArgumentOutOfRangeException(nameof(audioCount));
            }

            if (pal && (field1 || field2))
            {
                throw new ArgumentException("Line 21 captions require NTSC.");
            }

            _pal = pal;
            _wide = wide;
            _audioCount = audioCount;
            _captions = (field1 ? 128 : 0) | (field2 ? 64 : 0);
            _chapters = chapters;
        }

        private sealed class Unit
        {
            public int Sector;
            public long Start = long.MaxValue;
            public long End;
            public int LastSector;
            public int Cell;
            public readonly int[] References = new int[3];
            public readonly int[] Audio = new int[8];
        }

        private sealed class Title
        {
            public readonly List<Unit> Units = new List<Unit>();
            public readonly List<int> CellStarts = new List<int>();
            public long Start => Units[0].Start;
            public long End => Units[Units.Count - 1].End;
            public int Sectors => Units[Units.Count - 1].LastSector + 1;
        }

        /// <summary>Write to a new staging directory. The caller owns cleanup on cancellation or failure.</summary>
        public void Write(string source, string videoTs, TimeSpan duration, Action<double> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Directory.Exists(videoTs))
            {
                throw new IOException("The DVD output directory already exists.");
            }

            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024);
            var title = Index(input, duration, progress, token);
            Directory.CreateDirectory(videoTs);
            input.Position = 0;
            WriteVobs(input, videoTs, title, progress, token);
            token.ThrowIfCancellationRequested();
            WriteInformation(videoTs, title);
        }

        private static long Pts(ReadOnlySpan<byte> p) =>
            ((long)(p[0] & 14) << 29) | ((long)p[1] << 22) | ((long)(p[2] & 254) << 14) |
            ((long)p[3] << 7) | (uint)(p[4] >> 1);

        private Title Index(Stream input, TimeSpan duration, Action<double> progress, CancellationToken token)
        {
            if (input.Length == 0 || input.Length % SectorSize != 0 || input.Length > 9L * 1024 * 1024 * 1024 ||
                duration <= TimeSpan.Zero || duration.TotalSeconds * Clock > uint.MaxValue)
            {
                throw new InvalidDataException("Invalid DVD stream size or duration.");
            }

            var title = new Title();
            var audio = new List<(long Time, int Sector)>[_audioCount];
            for (var i = 0; i < audio.Length; i++)
            {
                audio[i] = new List<(long, int)>();
            }

            var pack = new byte[SectorSize];
            var pictures = new PictureIndex();
            var count = (int)(input.Length / SectorSize);
            long lastPts = -1;
            for (var sector = 0; sector < count; sector++)
            {
                if ((sector & 511) == 0)
                {
                    token.ThrowIfCancellationRequested();
                    progress?.Invoke(0.5 * sector / count);
                }

                if (input.ReadFully(pack, 0, SectorSize) != SectorSize || Read32(pack, 0) != 0x1ba)
                {
                    throw new InvalidDataException("Invalid DVD pack header.");
                }

                var pes = 14 + (pack[13] & 7);
                var stream = Read32(pack, pes);
                if (stream == 0x1bb)
                {
                    // FFmpeg DVD packs contain the system header followed by two private_stream_2 packets.
                    if (Read32(pack, 38) != 0x1bf || Read32(pack, 1024) != 0x1bf ||
                        pack[42] != 3 || pack[43] != 0xd4 || pack[44] != 0 ||
                        pack[1028] != 3 || pack[1029] != 0xfa || pack[1030] != 1)
                    {
                        throw new InvalidDataException("Missing DVD navigation placeholders.");
                    }

                    if (sector > 0)
                    {
                        pictures.Finish();
                    }

                    title.Units.Add(new Unit { Sector = sector });
                    continue;
                }

                if (title.Units.Count == 0)
                {
                    throw new InvalidDataException("The first DVD pack must contain navigation data.");
                }

                if (stream == 0x1be) // padding
                {
                    continue;
                }

                var start = pes + 9 + pack[pes + 8];
                var end = pes + 6 + (pack[pes + 4] << 8) + pack[pes + 5];
                var hasPts = (pack[pes + 7] & 128) != 0;
                if (end > SectorSize || start >= end || (hasPts && pack[pes + 8] < 5))
                {
                    throw new InvalidDataException("Invalid DVD packet length.");
                }

                var unit = title.Units[title.Units.Count - 1];
                var pts = hasPts ? Pts(pack.AsSpan(pes + 9)) : -1;
                if (stream == 0x1e0)
                {
                    if (hasPts)
                    {
                        // B pictures can be presented before the first I picture in an open GOP.
                        unit.Start = Math.Min(unit.Start, pts);
                        lastPts = Math.Max(lastPts, pts);
                    }

                    pictures.Add(unit, pack.AsSpan(start, end - start), sector);
                }
                else if (stream == 0x1bd && pack[start] >= 0x80 && pack[start] < 0x80 + _audioCount)
                {
                    if (hasPts)
                    {
                        audio[pack[start] - 0x80].Add((pts, sector));
                    }
                }
                else
                {
                    throw new InvalidDataException("Expected MPEG-2 video and AC-3 audio in the DVD stream.");
                }
            }

            pictures.Finish();
            var ticks = (long)Math.Round(duration.TotalSeconds * Clock);
            if (title.Start < 0 || title.Start > uint.MaxValue - ticks ||
                Math.Abs(lastPts - title.Start - ticks) > Clock)
            {
                throw new InvalidDataException("DVD timestamps do not match the video duration.");
            }

            for (var i = 0; i < title.Units.Count; i++)
            {
                var unit = title.Units[i];
                var next = i + 1 < title.Units.Count ? title.Units[i + 1] : null;
                unit.End = next?.Start ?? title.Start + ticks;
                unit.LastSector = (next?.Sector ?? count) - 1;
                if (unit.Start >= unit.End || unit.End - unit.Start > Clock * 2)
                {
                    throw new InvalidDataException("Invalid DVD video unit. Try converting the video instead of copying it.");
                }

                if (i == 0 || (_chapters && title.CellStarts.Count < 99 &&
                    unit.Start - title.Start >= title.CellStarts.Count * 300L * Clock))
                {
                    title.CellStarts.Add(i);
                }

                unit.Cell = title.CellStarts.Count;
            }

            for (var track = 0; track < audio.Length; track++)
            {
                var packets = audio[track];
                if (packets.Count == 0)
                {
                    throw new InvalidDataException("Missing DVD audio track.");
                }

                var index = 0;
                foreach (var unit in title.Units)
                {
                    while (index + 1 < packets.Count && packets[index + 1].Time <= unit.Start)
                    {
                        index++;
                    }

                    var offset = packets[index].Sector - unit.Sector;
                    unit.Audio[track] = Math.Abs(offset) >= 0x3fff || Math.Abs(packets[index].Time - unit.Start) > Clock
                        ? 0x3fff : offset < 0 ? 0x8000 - offset : offset;
                }
            }

            return title;
        }

        // Find the final sector of each of the first three I/P pictures. Carry the
        // MPEG start code and picture header across PES (and intervening audio) boundaries.
        private sealed class PictureIndex
        {
            private Unit _unit;
            private int _references;
            private bool _reference;
            private uint _window = uint.MaxValue;
            private int _remaining;
            private int _lastVideoSector;

            public void Finish()
            {
                EndPicture(_lastVideoSector);
                if (_unit == null || _unit.References[0] == 0)
                {
                    throw new InvalidDataException("DVD navigation pack has no reference picture.");
                }

                _unit = null;
                _references = 0;
                _remaining = 0;
                _window = uint.MaxValue;
            }

            private void EndPicture(int sector)
            {
                if (_reference)
                {
                    _unit.References[_references++] = sector - _unit.Sector;
                    _reference = false;
                }
            }

            public void Add(Unit unit, ReadOnlySpan<byte> data, int sector)
            {
                _unit = unit;
                var previousVideoSector = _lastVideoSector;
                _lastVideoSector = sector;
                for (var i = 0; i < data.Length; i++)
                {
                    var b = data[i];
                    if (_references == 3)
                    {
                        return;
                    }

                    _window = (_window << 8) | b;
                    if (_remaining > 0)
                    {
                        if (--_remaining == 0)
                        {
                            var type = (b >> 3) & 7;
                            _reference = type == 1 || type == 2;
                        }
                    }
                    else if (_window == 0x100)
                    {
                        // The previous picture ends before the four-byte start code.
                        // Some packs begin at a picture boundary or in the start code.
                        EndPicture(i >= 4 ? sector : previousVideoSector);
                        _remaining = 2;
                    }
                }
            }
        }

        private static uint Read32(byte[] data, int offset) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset));
        private static void Put32(byte[] data, int offset, long value) =>
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), checked((uint)value));
        private static void Put16(byte[] data, int offset, int value) =>
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset), checked((ushort)value));

        private void PutTime(byte[] data, int offset, long ticks)
        {
            static byte Bcd(long n) => (byte)(n / 10 * 16 + n % 10);
            var seconds = ticks / Clock;
            data[offset] = Bcd(seconds / 3600);
            data[offset + 1] = Bcd(seconds / 60 % 60);
            data[offset + 2] = Bcd(seconds % 60);
            data[offset + 3] = (byte)((_pal ? 0x40 : 0xc0) | Bcd(ticks % Clock / (_pal ? 3600 : 3003)));
        }
    }
}
