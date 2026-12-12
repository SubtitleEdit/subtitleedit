#if NET10_0_OR_GREATER
using Microsoft.Win32.SafeHandles;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Core.ContainerFormats.Matroska
{
    // Used only for a full cluster walk. The parser can skip packets in memory while
    // contiguous, offset-based reads are in flight on the original file handle.
    internal sealed class MatroskaReadAheadStream : Stream
    {
        private const int PageSize = 1024 * 1024;
        private const int Depth = 4;
        private readonly SafeFileHandle _handle;
        private readonly Queue<(long Offset, byte[] Buffer, Task<int> Read)> _pages = new(Depth);
        private long _start;
        private int _available;
        private byte[] _current;

        public MatroskaReadAheadStream(FileStream file)
        {
            Length = file.Length;
            _handle = file.SafeFileHandle;
        }

        public override long Length { get; }
        public override long Position { get; set; }
        public override bool CanSeek => true;
        public override bool CanRead => true;
        public override bool CanWrite => false;

        private async Task<int> ReadPageAsync(byte[] buffer, long offset)
        {
            var count = (int)Math.Min(PageSize, Length - offset);
            var total = 0;
            while (total < count)
            {
                var read = await RandomAccess.ReadAsync(_handle, buffer.AsMemory(total, count - total), offset + total).ConfigureAwait(false);
                if (read == 0) break;
                total += read;
            }

            return total;
        }

        private bool Fill()
        {
            if (Position >= Length) return false;
            if (Position >= _start && Position - _start < _available) return true;

            // Usually the next page. A large attachment or a backwards seek during
            // error recovery can put the requested position outside the queue.
            while (_pages.TryPeek(out var page) && (Position < page.Offset || Position - page.Offset >= PageSize))
            {
                ReleaseFirst();
            }

            var start = _pages.Count == 0 ? Position : _pages.Peek().Offset;
            while (_pages.Count < Depth)
            {
                var offset = start + _pages.Count * PageSize;
                if (offset >= Length) break;
                var buffer = ArrayPool<byte>.Shared.Rent(PageSize);
                _pages.Enqueue((offset, buffer, ReadPageAsync(buffer, offset)));
            }

            var first = _pages.Peek();
            _start = first.Offset;
            _current = first.Buffer;
            _available = first.Read.GetAwaiter().GetResult();
            return Position - _start < _available;
        }

        public override int ReadByte() => Fill() ? _current[Position++ - _start] : -1;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count == 0 || !Fill()) return 0;
            var index = (int)(Position - _start);
            var length = Math.Min(count, _available - index);
            Buffer.BlockCopy(_current, index, buffer, offset, length);
            Position += length;
            return length;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => Position + offset,
                SeekOrigin.End => Length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };
            if (position < 0) throw new IOException("Cannot seek before the beginning of the file.");
            return Position = position;
        }

        private void ReleaseFirst()
        {
            var page = _pages.Dequeue();
            // An unused speculative read may have failed. Observe its completion before
            // returning the array. Only a read the parser actually needs should throw.
            ((Task)page.Read).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
            ArrayPool<byte>.Shared.Return(page.Buffer);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                while (_pages.Count > 0) ReleaseFirst();
                _available = 0;
            }
            base.Dispose(disposing);
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
#endif
