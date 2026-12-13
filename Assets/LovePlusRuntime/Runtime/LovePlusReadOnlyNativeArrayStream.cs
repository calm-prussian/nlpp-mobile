using System;
using System.IO;
using Unity.Collections;

namespace LovePlus.Content
{
    /// <summary>
    /// Read-only borrowed storage. The caller keeps its native owner alive and
    /// unchanged until reading ends; disposing this stream never frees that owner.
    /// </summary>
    public sealed class LovePlusReadOnlyNativeArrayStream : Stream
    {
        private NativeArray<byte> data;
        private int position;
        private bool disposed;

        public LovePlusReadOnlyNativeArrayStream(NativeArray<byte> source)
        {
            if (!source.IsCreated) throw new ArgumentException("Native input is not created.", nameof(source));
            data = source;
        }

        public override bool CanRead => !disposed;
        public override bool CanSeek => !disposed;
        public override bool CanWrite => false;
        public override long Length { get { CheckDisposed(); return data.Length; } }
        public override long Position
        {
            get { CheckDisposed(); return position; }
            set
            {
                CheckDisposed();
                if (value < 0 || value > data.Length) throw new ArgumentOutOfRangeException(nameof(value));
                position = (int)value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            CheckDisposed();
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (offset > buffer.Length || count > buffer.Length - offset)
                throw new ArgumentException("Read exceeds destination buffer.");
            var length = Math.Min(count, data.Length - position);
            if (length > 0) NativeArray<byte>.Copy(data, position, buffer, offset, length);
            position += length;
            return length;
        }

        public override int ReadByte()
        {
            CheckDisposed();
            return position == data.Length ? -1 : data[position++];
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            CheckDisposed();
            var start = origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? position :
                origin == SeekOrigin.End ? data.Length : throw new ArgumentOutOfRangeException(nameof(origin));
            Position = checked(start + offset);
            return position;
        }

        public override void Flush() => CheckDisposed();
        public override void SetLength(long value) => throw new NotSupportedException("Borrowed input is read-only.");
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("Borrowed input is read-only.");

        protected override void Dispose(bool disposing)
        {
            disposed = true;
            data = default;
            base.Dispose(disposing);
        }

        private void CheckDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusReadOnlyNativeArrayStream));
        }
    }
}
