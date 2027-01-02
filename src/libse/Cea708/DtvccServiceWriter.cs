using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.Cea708.Commands;
using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Core.Cea708
{
    /// <summary>Upconvert the displayed SCC screens to pop-on captions on CEA-708 service 1.</summary>
    public static class DtvccServiceWriter
    {
        public static List<ClosedCaptionBytes.DtvccTriplet> FromField1(IEnumerable<SccBytePairs.TimedPair> pairs)
        {
            var decoder = new ClosedCaptionDecoder();
            long lastPairTime = 0;
            foreach (var pair in pairs)
            {
                var time = (long)Math.Round(pair.Slot * SccBytePairs.SlotMilliseconds);
                lastPairTime = Math.Max(lastPairTime, time);
                decoder.AddFrame(time, new[] { new Cea608.CcData(0, pair.Data1, pair.Data2) });
            }

            var result = new List<ClosedCaptionBytes.DtvccTriplet>();
            var tracks = decoder.Finish(0);
            if (!tracks.TryGetValue(1, out var captions) && !tracks.TryGetValue(2, out captions))
            {
                return result;
            }

            var sequence = 0;
            var block = new List<byte>(31);
            foreach (var caption in captions)
            {
                var start = caption.StartTime.TotalMilliseconds;
                var lines = caption.Text.SplitToLines();
                // Hidden window 0, bottom center, with the centered pop-on preset.
                Add(new DefineWindow(lines.Count)
                {
                    Id = DefineWindow.IdStart, AnchorId = 7, RelativePositioning = true,
                    AnchorHorizontal = 50, AnchorVertical = 90, ColumnCount = 31, WindowStyleId = 3,
                }.GetBytes());

                for (var row = 0; row < lines.Count; row++)
                {
                    Add(new SetPenLocation { Row = row }.GetBytes());
                    var line = lines[row];
                    for (var i = 0; i < line.Length; i++)
                    {
                        if (line[i] == '<' && (line.IndexOf("<i>", i, StringComparison.Ordinal) == i ||
                                               line.IndexOf("</i>", i, StringComparison.Ordinal) == i))
                        {
                            var italic = line[i + 1] != '/';
                            Add(new SetPenAttributes(italic).GetBytes());
                            i += italic ? 2 : 3;
                        }
                        else
                        {
                            Add(Cea708.EncodeText(line[i].ToString()));
                        }
                    }
                }

                Add(new byte[] { (byte)DisplayWindows.Id, 1 });
                Flush(start);
                // Finish synthesizes an erase one frame beyond the last pair. With no
                // actual erase in the SCC, leave the last window up until the video ends.
                if (caption.EndTime.TotalMilliseconds <= lastPairTime)
                {
                    block.Add((byte)DeleteWindows.Id);
                    block.Add(1);
                    Flush(caption.EndTime.TotalMilliseconds);
                }

                // Never split a command or a two-byte extended character across service blocks.
                void Add(byte[] command)
                {
                    if (block.Count + command.Length > 31)
                    {
                        Flush(start);
                    }

                    block.AddRange(command);
                }
            }

            return result;

            // One service block per packet. The packet size includes both headers and is in
            // byte pairs. A trailing null service header pads an odd-sized block.
            void Flush(double time)
            {
                // The decoder works in whole milliseconds. Restore the SCC slot so rounding
                // down cannot move a command into the preceding video frame.
                time = Math.Round(time / SccBytePairs.SlotMilliseconds) * SccBytePairs.SlotMilliseconds;
                var size = 1 + (block.Count + 1) / 2;
                var header = (byte)((sequence << 6) | size);
                sequence = (sequence + 1) % 4;
                result.Add(new ClosedCaptionBytes.DtvccTriplet(time, 3, header, (byte)(0x20 | block.Count)));
                for (var i = 0; i < block.Count; i += 2)
                {
                    var second = i + 1 < block.Count ? block[i + 1] : (byte)0;
                    result.Add(new ClosedCaptionBytes.DtvccTriplet(time, 2, block[i], second));
                }

                block.Clear();
            }
        }
    }
}
