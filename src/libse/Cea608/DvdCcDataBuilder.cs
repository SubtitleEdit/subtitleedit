using System.Collections.Generic;
using System.IO;

namespace Nikse.SubtitleEdit.Core.Cea608
{
    /// <summary>DVD Line 21 GOP user data. Each displayed NTSC frame carries one pair per field.</summary>
    internal sealed class DvdCcDataBuilder
    {
        private readonly Dictionary<long, SccBytePairs.TimedPair> _field1 = new Dictionary<long, SccBytePairs.TimedPair>();
        private readonly Dictionary<long, SccBytePairs.TimedPair> _field2 = new Dictionary<long, SccBytePairs.TimedPair>();
        private long _slot;
        public bool HasWrittenCaptions { get; private set; }

        public DvdCcDataBuilder(ClosedCaptionBytes captions)
        {
            foreach (var pair in captions.Field1)
            {
                _field1[pair.Slot] = pair;
            }

            foreach (var pair in captions.Field2)
            {
                _field2[pair.Slot] = pair;
            }

            if (_field1.Count == 0 && _field2.Count == 0)
            {
                throw new InvalidDataException("DVD Line 21 requires CEA-608 caption data. Check the subtitle file and caption offset.");
            }
        }

        public byte[] NextGop(int frames)
        {
            if (frames < 1 || frames > 63)
            {
                throw new InvalidDataException("The GOP length does not fit the DVD caption block count.");
            }

            var data = new byte[5 + frames * 6];
            data[0] = (byte)'C';
            data[1] = (byte)'C';
            data[2] = 1;
            data[3] = 0xF8;
            data[4] = (byte)(0x80 | (frames << 1)); // odd field first, six-bit block count
            for (var i = 5; i < data.Length; i += 6, _slot++)
            {
                var hasFirst = _field1.TryGetValue(_slot, out var first);
                var hasSecond = _field2.TryGetValue(_slot, out var second);
                HasWrittenCaptions |= hasFirst || hasSecond;
                data[i] = 0xFF;
                data[i + 1] = hasFirst ? first.Data1 : (byte)0x80;
                data[i + 2] = hasFirst ? first.Data2 : (byte)0x80;
                data[i + 3] = 0xFE;
                data[i + 4] = hasSecond ? second.Data1 : (byte)0x80;
                data[i + 5] = hasSecond ? second.Data2 : (byte)0x80;
            }

            return data;
        }
    }
}
