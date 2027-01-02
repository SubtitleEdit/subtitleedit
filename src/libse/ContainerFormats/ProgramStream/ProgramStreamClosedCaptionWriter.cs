using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.IO;

namespace Nikse.SubtitleEdit.Core.ContainerFormats.ProgramStream
{
    /// <summary>
    /// Writes DVD Line 21 GOP data (.m2v/.mpg) or ATSC A/53 picture data (.mpg). A/53 uses
    /// "GA94" picture user data - CEA-608 (what ffmpeg, VLC, MediaInfo and broadcast decoders read
    /// as "EIA-608") and CEA-708. Only the video packets change: the caption data goes in front of
    /// each picture's first slice, and the packets keep their timestamps, so audio and video are
    /// copied as they are.
    /// </summary>
    public static class ProgramStreamClosedCaptionWriter
    {
        /// <summary>
        /// Writes <paramref name="inputFileName"/> with captions to <paramref name="outputFileName"/>.
        /// Caption user data the video already has is replaced.
        /// </summary>
        public static void Write(string inputFileName, string outputFileName, ClosedCaptionBytes captions, Action<double> progress)
        {
            using (var input = new FileStream(inputFileName, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024))
            using (var output = new FileStream(outputFileName, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024))
            {
                Write(input, output, captions, progress);
            }
        }

        /// <param name="input">MPEG program stream with MPEG-2 video</param>
        /// <param name="output">The same program stream with the captions</param>
        /// <param name="field1">Byte pairs for field 1 (CC1/CC2)</param>
        /// <param name="field2">Byte pairs for field 2 (CC3/CC4) - may be empty</param>
        /// <param name="progress">Called with 0.0 - 1.0</param>
        /// <exception cref="InvalidDataException">No MPEG-2 video in a program stream</exception>
        public static void Write(Stream input, Stream output, IReadOnlyList<SccBytePairs.TimedPair> field1, IReadOnlyList<SccBytePairs.TimedPair> field2, Action<double> progress)
        {
            var captions = new ClosedCaptionBytes
            {
                Field1 = new List<SccBytePairs.TimedPair>(field1 ?? Array.Empty<SccBytePairs.TimedPair>()),
                Field2 = new List<SccBytePairs.TimedPair>(field2 ?? Array.Empty<SccBytePairs.TimedPair>()),
            };
            Write(input, output, captions, progress);
        }

        /// <param name="input">MPEG program stream with MPEG-2 video</param>
        /// <param name="output">The same program stream with the captions</param>
        /// <param name="captions">CEA-608 fields 1 and 2 and CEA-708 caption data</param>
        /// <param name="progress">Called with 0.0 - 1.0</param>
        /// <exception cref="InvalidDataException">No MPEG-2 video in a program stream</exception>
        public static void Write(Stream input, Stream output, ClosedCaptionBytes captions, Action<double> progress)
        {
            WriteProgramStream(input, output, captions, progress, false);
        }

        /// <summary>Write DVD Line 21 GOP packets to either raw MPEG-2 (.m2v) or a program stream (.mpg).</summary>
        public static void WriteDvd(Stream input, Stream output, ClosedCaptionBytes captions, bool elementaryStream, Action<double> progress)
        {
            if (!elementaryStream)
            {
                WriteProgramStream(input, output, captions, progress, true);
                return;
            }

            var buffer = new byte[65536];
            var analyzer = AnalyzeElementary(input, buffer, fraction => progress?.Invoke(0.5 * fraction));
            var edits = BuildEdits(analyzer, captions, true);
            input.Position = 0;
            foreach (var edit in edits)
            {
                CopyToOffset(edit.Offset);
                if (edit.Insert != null)
                {
                    output.Write(edit.Insert, 0, edit.Insert.Length);
                }
                else
                {
                    input.Position += edit.DeleteLength;
                }
            }

            CopyToOffset(input.Length);
            progress?.Invoke(1);

            void CopyToOffset(long end)
            {
                while (input.Position < end)
                {
                    var count = input.Read(buffer, 0, (int)Math.Min(end - input.Position, buffer.Length));
                    if (count == 0)
                    {
                        throw new EndOfStreamException();
                    }

                    output.Write(buffer, 0, count);
                    progress?.Invoke(0.5 + 0.5 * input.Position / input.Length);
                }
            }
        }

        private static VideoAnalyzer AnalyzeElementary(Stream input, byte[] buffer, Action<double> progress)
        {
            var analyzer = new VideoAnalyzer();
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                analyzer.Feed(buffer.AsSpan(0, read));
                progress?.Invoke((double)input.Position / input.Length);
            }

            analyzer.Finish();
            return analyzer;
        }

        /// <summary>
        /// Check a full-resolution DVD title before multiplexing. Read actual GOP packets so
        /// the IFO flags also work for already-captioned M2V files and for clipped SCC input.
        /// </summary>
        public static (TimeSpan Duration, bool Field1, bool Field2) InspectDvdTitle(Stream input, bool pal, bool wide, Action<double> progress)
        {
            var buffer = new byte[65536];
            var video = AnalyzeElementary(input, buffer, progress);
            if (!video.IsMpeg2 || video.Width != 720 || video.Height != (pal ? 576 : 480) ||
                video.AspectCode != (wide ? 3 : 2) || video.FrameRateCode != (pal ? 3 : 4) ||
                video.Gops.Count == 0 || video.Gops[0].Index != 0 || video.SequenceChanged)
            {
                throw new InvalidDataException("MPEG-2 video does not match the selected DVD standard or aspect ratio. Disable video copying to convert it.");
            }

            double periods = 0;
            for (var g = 0; g < video.Gops.Count; g++)
            {
                var end = g + 1 < video.Gops.Count ? video.Gops[g + 1].Index : video.Pictures.Count;
                var frames = 0;
                for (var i = video.Gops[g].Index; i < end; i++)
                {
                    if (!video.Pictures[i].IsSecondField)
                    {
                        periods += video.Pictures[i].Periods;
                        frames++;
                    }
                }

                if (frames > (pal ? 15 : 18))
                {
                    throw new InvalidDataException("MPEG-2 GOP is too long for DVD. Disable video copying to convert it.");
                }
            }

            var field1 = false;
            var field2 = false;
            foreach (var unit in video.Deletions)
            {
                input.Position = unit.Start + 4; // skip user_data_start_code
                var count = (int)Math.Min(unit.End - input.Position, 5 + 63 * 6);
                if (count < 11)
                {
                    continue;
                }

                var length = input.ReadFully(buffer, 0, count);
                foreach (var frame in GetCcDataHelper.ParseDvdCaptionUserData(buffer.AsSpan(0, length)))
                {
                    foreach (var pair in frame)
                    {
                        field1 |= pair.Type == 0;
                        field2 |= pair.Type == 1;
                    }
                }

                if (field1 && field2)
                {
                    break;
                }
            }

            return (TimeSpan.FromMilliseconds(periods * video.FrameMilliseconds), field1, field2);
        }

        private static void WriteProgramStream(Stream input, Stream output, ClosedCaptionBytes captions, Action<double> progress, bool dvd)
        {
            var length = Math.Max(1, input.Length);
            var analyzer = new VideoAnalyzer();
            var videoStreamId = ReadVideo(input, analyzer, p => progress?.Invoke(0.5 * p / length));
            analyzer.Finish();
            if (videoStreamId < 0 || !analyzer.IsMpeg2 || analyzer.Pictures.Count == 0)
            {
                throw new InvalidDataException("No MPEG-2 video found in the program stream.");
            }

            var edits = BuildEdits(analyzer, captions, dvd);
            input.Seek(0, SeekOrigin.Begin);
            Rewrite(input, output, videoStreamId, edits, p => progress?.Invoke(0.5 + 0.5 * p / length));
            progress?.Invoke(1.0);
        }

        /// <summary>
        /// Feeds the elementary stream of the first video stream to the analyzer.
        /// </summary>
        /// <returns>The video stream id, or -1 if there is none</returns>
        private static int ReadVideo(Stream input, VideoAnalyzer analyzer, Action<long> progress)
        {
            var reader = new PacketReader(input);
            var videoStreamId = -1;
            long packets = 0;
            while (reader.Next())
            {
                if (IsVideoPacket(reader, ref videoStreamId, out var dataStart))
                {
                    analyzer.Feed(reader.Buffer.AsSpan(6 + dataStart, reader.Length - 6 - dataStart));
                }

                if (++packets % 10000 == 0)
                {
                    progress(input.Position);
                }
            }

            return videoStreamId;
        }

        /// <summary>
        /// True for a PES packet of the video stream with elementary stream data in it (from
        /// <paramref name="dataStart"/>, relative to the 6-byte packet start/length). The first
        /// video stream found is the one used - both passes must pick the same packets.
        /// </summary>
        private static bool IsVideoPacket(PacketReader reader, ref int videoStreamId, out int dataStart)
        {
            dataStart = -1;
            var streamId = reader.StreamId;
            if (streamId < 0xE0 || streamId > 0xEF || reader.Length <= 6 || (videoStreamId >= 0 && videoStreamId != streamId))
            {
                return false;
            }

            videoStreamId = streamId;
            dataStart = ProgramStreamClosedCaptionReader.GetPesDataStart(reader.Buffer.AsSpan(6, reader.Length - 6), out _);
            return dataStart >= 0 && 6 + dataStart <= reader.Length;
        }

        private sealed class Edit
        {
            public long Offset;
            public long DeleteLength;
            public byte[] Insert;
        }

        private static List<Edit> BuildEdits(VideoAnalyzer analyzer, ClosedCaptionBytes captions, bool dvd)
        {
            var edits = new List<Edit>((dvd ? analyzer.Gops.Count : analyzer.Pictures.Count) + analyzer.Deletions.Count);
            foreach (var deletion in analyzer.Deletions)
            {
                edits.Add(new Edit { Offset = deletion.Start, DeleteLength = deletion.End - deletion.Start });
            }

            if (dvd)
            {
                AddDvdCaptions(analyzer, captions, edits);
            }
            else
            {
                AddA53Captions(analyzer, captions, edits);
            }

            // deletions before insertions at the same offset
            edits.Sort((a, b) => a.Offset != b.Offset ? a.Offset.CompareTo(b.Offset) : (a.Insert == null ? 0 : 1).CompareTo(b.Insert == null ? 0 : 1));
            return edits;
        }

        private static void AddDvdCaptions(VideoAnalyzer analyzer, ClosedCaptionBytes captions, List<Edit> edits)
        {
            if (!analyzer.IsMpeg2 || !analyzer.HasSequenceHeader || !analyzer.IsNtsc || analyzer.Gops.Count == 0 || analyzer.Gops[0].Index != 0)
            {
                throw new InvalidDataException("DVD Line 21 requires NTSC MPEG-2 video at 29.97 fps with GOP headers.");
            }

            var builder = new DvdCcDataBuilder(captions);
            // Count displayed fields across GOP boundaries. A repeated field can leave half
            // a frame at the end of one GOP, which must not round up again in the next.
            double periods = 0;
            long slot = 0;
            for (var g = 0; g < analyzer.Gops.Count; g++)
            {
                var gop = analyzer.Gops[g];
                var end = g + 1 < analyzer.Gops.Count ? analyzer.Gops[g + 1].Index : analyzer.Pictures.Count;
                for (var i = gop.Index; i < end; i++)
                {
                    var picture = analyzer.Pictures[i];
                    if (picture.InsertOffset < 0)
                    {
                        throw new InvalidDataException("Incomplete MPEG-2 picture in the DVD video.");
                    }

                    if (!picture.IsSecondField)
                    {
                        periods += picture.Periods;
                    }
                }

                var next = (long)Math.Ceiling(periods);
                var data = builder.NextGop((int)(next - slot));
                edits.Add(new Edit { Offset = gop.Offset, Insert = MakeUserData(data) });
                slot = next;
            }

            if (!builder.HasWrittenCaptions)
            {
                throw new InvalidDataException("No CEA-608 captions fall within the video. Check the caption offset.");
            }
        }

        private static void AddA53Captions(VideoAnalyzer analyzer, ClosedCaptionBytes captions, List<Edit> edits)
        {
            var builder = new A53CcDataBuilder(captions);
            var frameMs = analyzer.FrameMilliseconds;

            // display times: frames sorted by display position, each shown for its own number of frame periods
            var frames = analyzer.Pictures.FindAll(p => !p.IsSecondField && p.InsertOffset >= 0);
            var displayOrder = new List<Picture>(frames);
            displayOrder.Sort((a, b) => a.DisplayIndex != b.DisplayIndex ? a.DisplayIndex.CompareTo(b.DisplayIndex) : a.CodedIndex.CompareTo(b.CodedIndex));

            double periods = 0;
            foreach (var picture in displayOrder)
            {
                var startMs = periods * frameMs;
                periods += picture.Periods;
                var endMs = periods * frameMs;
                edits.Add(new Edit { Offset = picture.InsertOffset, Insert = MakeUserData(builder.NextFrame(startMs, endMs)) });
            }
        }

        /// <summary>
        /// MPEG-2 user data: user_data_start_code and the caption data.
        /// </summary>
        private static byte[] MakeUserData(byte[] ccData)
        {
            var data = new byte[4 + ccData.Length];
            data[2] = 1;
            data[3] = 0xB2;
            Buffer.BlockCopy(ccData, 0, data, 4, ccData.Length);
            return data;
        }

        /// <summary>
        /// Copies the program stream, applying the edits (by elementary stream offset) to the
        /// video packets. A packet that grows past the 16-bit PES length is split in two.
        /// </summary>
        private static void Rewrite(Stream input, Stream output, int videoStreamId, List<Edit> edits, Action<long> progress)
        {
            var reader = new PacketReader(input);
            var es = new byte[65536 + 4096];
            var editIndex = 0;
            long esPosition = 0;
            long deleteUntil = 0;
            long packets = 0;
            var streamId = videoStreamId;
            while (reader.Next())
            {
                if (!IsVideoPacket(reader, ref streamId, out var dataStart))
                {
                    output.Write(reader.Buffer, 0, reader.Length);
                    continue;
                }

                var esStart = esPosition;
                var esEnd = esStart + reader.Length - 6 - dataStart;
                esPosition = esEnd;
                var esLength = 0;
                var current = esStart;
                while (current < esEnd)
                {
                    if (deleteUntil > current)
                    {
                        current = Math.Min(deleteUntil, esEnd);
                        continue;
                    }

                    if (editIndex < edits.Count && edits[editIndex].Offset <= current)
                    {
                        var edit = edits[editIndex++];
                        if (edit.Insert != null)
                        {
                            Append(ref es, ref esLength, edit.Insert, 0, edit.Insert.Length);
                        }
                        else
                        {
                            deleteUntil = Math.Max(deleteUntil, edit.Offset + edit.DeleteLength);
                        }

                        continue;
                    }

                    var next = editIndex < edits.Count ? Math.Min(edits[editIndex].Offset, esEnd) : esEnd;
                    Append(ref es, ref esLength, reader.Buffer, (int)(6 + dataStart + current - esStart), (int)(next - current));
                    current = next;
                }

                WriteVideoPacket(output, reader.Buffer, dataStart, es, esLength);

                if (++packets % 10000 == 0)
                {
                    progress(input.Position);
                }
            }
        }

        private static void Append(ref byte[] buffer, ref int length, byte[] data, int offset, int count)
        {
            if (length + count > buffer.Length)
            {
                Array.Resize(ref buffer, Math.Max(buffer.Length * 2, length + count));
            }

            Buffer.BlockCopy(data, offset, buffer, length, count);
            length += count;
        }

        /// <summary>
        /// Writes the packet's own start code and PES header with the new data. Data that does
        /// not fit in one packet continues in packets without timestamps.
        /// </summary>
        private static void WriteVideoPacket(Stream output, byte[] packet, int headerLength, byte[] es, int esLength)
        {
            const int maxPacketLength = 65535;
            var isMpeg2 = headerLength >= 3 && (packet[6] & 0xC0) == 0x80;
            var header = packet;
            var headerOffset = 6;
            var position = 0;
            do
            {
                var count = Math.Min(esLength - position, maxPacketLength - headerLength);
                var packetLength = headerLength + count;
                output.WriteByte(0);
                output.WriteByte(0);
                output.WriteByte(1);
                output.WriteByte(packet[3]);
                output.WriteByte((byte)(packetLength >> 8));
                output.WriteByte((byte)packetLength);
                output.Write(header, headerOffset, headerLength);
                output.Write(es, position, count);
                position += count;

                // continuation: no PTS/DTS, no data_alignment_indicator
                header = isMpeg2 ? new[] { (byte)(packet[6] & 0xFB), (byte)0, (byte)0 } : new byte[] { 0x0F };
                headerOffset = 0;
                headerLength = header.Length;
            } while (position < esLength);
        }

        /// <summary>
        /// Reads a program stream one unit at a time: pack header, system header/PES packet,
        /// program end code - or a single byte that is not part of any.
        /// </summary>
        private sealed class PacketReader
        {
            private readonly Stream _stream;
            private readonly byte[] _pushBack = new byte[3];
            private int _pushBackLength;

            public PacketReader(Stream stream)
            {
                _stream = stream;
            }

            public byte[] Buffer { get; } = new byte[6 + 65535];
            public int Length { get; private set; }

            /// <summary>
            /// Stream id of the unit (0xB9 - 0xFF), or -1 for a byte outside of any.
            /// </summary>
            public int StreamId { get; private set; }

            public bool Next()
            {
                var read = Read(0, 4);
                if (read == 0)
                {
                    return false;
                }

                if (read < 4 || Buffer[0] != 0 || Buffer[1] != 0 || Buffer[2] != 1 || Buffer[3] < 0xB9)
                {
                    return Junk(read);
                }

                StreamId = Buffer[3];
                if (StreamId == 0xB9) // program end
                {
                    Length = 4;
                    return true;
                }

                if (StreamId == 0xBA) // pack header
                {
                    if (Read(4, 1) < 1)
                    {
                        return Junk(4);
                    }

                    if ((Buffer[4] & 0xC0) == 0x40) // MPEG-2: 14 bytes + stuffing
                    {
                        if (Read(5, 9) < 9)
                        {
                            return Junk(5);
                        }

                        var stuffing = Buffer[13] & 0x07;
                        Length = 14 + Read(14, stuffing);
                        return true;
                    }

                    Length = 5 + Read(5, 7); // MPEG-1: 12 bytes
                    return true;
                }

                if (Read(4, 2) < 2)
                {
                    return Junk(4);
                }

                var packetLength = (Buffer[4] << 8) | Buffer[5];
                Length = 6 + Read(6, packetLength);
                return true;
            }

            private bool Junk(int read)
            {
                // one byte out, look for a start code from the next one
                StreamId = -1;
                Length = 1;
                _pushBackLength = read - 1;
                Array.Copy(Buffer, 1, _pushBack, 0, _pushBackLength);
                return true;
            }

            private int Read(int offset, int count)
            {
                var total = 0;
                while (total < count && _pushBackLength > 0)
                {
                    Buffer[offset + total++] = _pushBack[0];
                    _pushBackLength--;
                    Array.Copy(_pushBack, 1, _pushBack, 0, _pushBackLength);
                }

                while (total < count)
                {
                    var n = _stream.Read(Buffer, offset + total, count - total);
                    if (n <= 0)
                    {
                        break;
                    }

                    total += n;
                }

                return total;
            }
        }

        private sealed class Picture
        {
            public int CodedIndex;
            public long DisplayIndex;
            public int TemporalReference;
            public long InsertOffset = -1; // elementary stream offset of the first slice
            public double Periods = 1; // frame periods shown (repeat_first_field makes it 1.5, 2 or 3)
            public bool IsSecondField;
        }

        /// <summary>
        /// Finds the pictures of an MPEG-2 video elementary stream fed in pieces: display position
        /// (GOP + temporal_reference), display duration, where its slices start, and the A/53
        /// caption user data it already has.
        /// </summary>
        private sealed class VideoAnalyzer
        {
            private const int HeadLength = 8;

            private long _position; // elementary stream offset of the next byte fed
            private int _zeros;
            private bool _awaitCode;
            private long _startCodeOffset;
            private int _code = -1; // unit whose first bytes are collected, -1 = none
            private long _codeOffset;
            private readonly byte[] _head = new byte[HeadLength];
            private int _headLength;

            private Picture _picture;
            private bool _awaitSlice;
            private Picture _firstField;
            private long? _deletionStart;
            private bool _awaitGopPicture;
            public List<(int Index, long Offset)> Gops { get; } = new List<(int, long)>();
            public bool HasSequenceHeader { get; private set; }
            public bool IsNtsc { get; private set; } = true;
            private long _gopBase;
            private long _gopFrames;
            public int Width { get; private set; }
            public int Height { get; private set; }
            public int AspectCode { get; private set; }
            public int FrameRateCode { get; private set; } = 4;
            public bool SequenceChanged { get; private set; }
            private bool _progressiveSequence;

            public bool IsMpeg2 { get; private set; }
            public List<Picture> Pictures { get; } = new List<Picture>();
            public List<(long Start, long End)> Deletions { get; } = new List<(long Start, long End)>();

            public double FrameMilliseconds
            {
                get
                {
                    switch (FrameRateCode)
                    {
                        case 1: return 1001.0 / 24;
                        case 2: return 1000.0 / 24;
                        case 3: return 1000.0 / 25;
                        case 5: return 1000.0 / 30;
                        case 6: return 1000.0 / 50;
                        case 7: return 1001.0 / 60;
                        case 8: return 1000.0 / 60;
                        default: return 1001.0 / 30;
                    }
                }
            }

            public void Feed(ReadOnlySpan<byte> data)
            {
                var i = 0;
                while (i < data.Length)
                {
                    if (_awaitCode || _code >= 0)
                    {
                        Step(data[i++]);
                        continue;
                    }

                    // fast path: skip to the next 0x01 that ends a start code
                    var index = data.Slice(i).IndexOf((byte)1);
                    if (index < 0)
                    {
                        _zeros = CountZeros(data, i, data.Length);
                        _position += data.Length - i;
                        return;
                    }

                    var j = i + index;
                    _zeros = CountZeros(data, i, j);
                    _position += j - i;
                    i = j;
                    Step(data[i++]);
                }
            }

            /// <summary>
            /// Zero bytes (at most 2 matter) before <paramref name="end"/>, counting the ones before
            /// <paramref name="start"/> when all bytes in between are zero.
            /// </summary>
            private int CountZeros(ReadOnlySpan<byte> data, int start, int end)
            {
                var zeros = 0;
                for (var k = end - 1; k >= start && zeros < 2; k--)
                {
                    if (data[k] != 0)
                    {
                        return zeros;
                    }

                    zeros++;
                }

                return Math.Min(2, zeros + (end - start == zeros ? _zeros : 0));
            }

            private void Step(byte b)
            {
                if (_awaitCode)
                {
                    _awaitCode = false;
                    StartCode(b, _startCodeOffset);
                }
                else if (b == 1 && _zeros >= 2)
                {
                    FinishHead();
                    _awaitCode = true;
                    _startCodeOffset = _position - 2;
                }
                else if (_code >= 0)
                {
                    _head[_headLength++] = b;
                    if (_headLength == HeadLength)
                    {
                        FinishHead();
                    }
                }

                _zeros = b == 0 ? Math.Min(2, _zeros + 1) : 0;
                _position++;
            }

            public void Finish()
            {
                FinishHead();
                CloseDeletion(_position);
            }

            private void CloseDeletion(long end)
            {
                if (_deletionStart.HasValue)
                {
                    Deletions.Add((_deletionStart.Value, end));
                    _deletionStart = null;
                }
            }

            private void StartCode(int code, long offset)
            {
                CloseDeletion(offset);
                if (code >= 0x01 && code <= 0xAF)
                {
                    if (_awaitSlice)
                    {
                        _picture.InsertOffset = offset;
                        _awaitSlice = false;
                    }
                }
                else if (code == 0xB8) // GOP: temporal_reference starts over
                {
                    _awaitGopPicture = true;
                    _gopBase += _gopFrames;
                    _gopFrames = 0;
                    _awaitSlice = false;
                }
                else if (code == 0xB3 || code == 0xB7)
                {
                    _awaitSlice = false;
                }

                if (code == 0x00 || code == 0xB2 || code == 0xB3 || code == 0xB5)
                {
                    _code = code;
                    _codeOffset = offset;
                    _headLength = 0;
                }
            }

            private void FinishHead()
            {
                if (_code < 0)
                {
                    return;
                }

                var code = _code;
                _code = -1;
                var head = _head.AsSpan(0, _headLength);
                switch (code)
                {
                    case 0x00 when head.Length >= 2: // picture header
                        if (_awaitGopPicture)
                        {
                            Gops.Add((Pictures.Count, _codeOffset));
                            _awaitGopPicture = false;
                        }

                        _picture = new Picture
                        {
                            CodedIndex = Pictures.Count,
                            TemporalReference = (head[0] << 2) | (head[1] >> 6),
                        };
                        _picture.DisplayIndex = _gopBase + _picture.TemporalReference;
                        Pictures.Add(_picture);
                        _awaitSlice = true;
                        _gopFrames = Math.Max(_gopFrames, _picture.TemporalReference + 1);
                        break;
                    case 0xB3 when head.Length >= 4: // sequence header
                        var width = (head[0] << 4) | (head[1] >> 4);
                        var height = ((head[1] & 15) << 8) | head[2];
                        SequenceChanged |= HasSequenceHeader && (Width != width || Height != height ||
                            AspectCode != head[3] >> 4 || FrameRateCode != (head[3] & 15));
                        Width = width;
                        Height = height;
                        AspectCode = head[3] >> 4;
                        FrameRateCode = head[3] & 0x0F;
                        HasSequenceHeader = true;
                        IsNtsc &= FrameRateCode == 4;
                        break;
                    case 0xB5 when head.Length >= 2 && head[0] >> 4 == 1: // sequence extension
                        IsMpeg2 = true;
                        _progressiveSequence = (head[1] & 0x08) != 0;
                        break;
                    case 0xB5 when head.Length >= 4 && head[0] >> 4 == 8 && _awaitSlice: // picture coding extension
                        PictureCodingExtension(head);
                        break;
                    case 0xB2 when head.Length >= 4 && head[0] == 'C' && head[1] == 'C' && head[2] == 1 && head[3] == 0xF8:
                    case 0xB2 when _awaitSlice && head.Length >= 5 && head[0] == 'G' && head[1] == 'A' && head[2] == '9' && head[3] == '4' && head[4] == 0x03:
                        _deletionStart = _codeOffset; // caption data already there - ours replaces it
                        break;
                }
            }

            private void PictureCodingExtension(ReadOnlySpan<byte> head)
            {
                var pictureStructure = head[2] & 0x03;
                var topFieldFirst = (head[3] & 0x80) != 0;
                var repeatFirstField = (head[3] & 0x02) != 0;
                if (pictureStructure != 3)
                {
                    // field pictures: two picture headers with the same temporal_reference make one frame
                    if (_firstField != null && _firstField.TemporalReference == _picture.TemporalReference)
                    {
                        _picture.IsSecondField = true;
                        _firstField = null;
                    }
                    else
                    {
                        _firstField = _picture;
                    }

                    return;
                }

                _firstField = null;
                if (!repeatFirstField)
                {
                    return;
                }

                // progressive_sequence: the frame is shown two or three times, else one field more
                _picture.Periods = _progressiveSequence ? (topFieldFirst ? 3 : 2) : 1.5;
            }
        }
    }
}
