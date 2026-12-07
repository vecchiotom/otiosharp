using System.IO.Compression;

namespace OtioSharp.Bundles;

internal sealed class BoundedStream : Stream
{
    private readonly Stream inner;
    private readonly long expected;
    private readonly string name;
    private readonly uint? expectedCrc;
    private long count;
    private uint crc;

    internal BoundedStream(Stream inner, long expected, string name, uint? expectedCrc = null)
    {
        this.expectedCrc = expectedCrc;
        this.inner = inner;
        this.expected = expected;
        this.name = name;
    }

    internal long Count => count;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    internal void EnsureComplete()
    {
        if (count != expected)
        {
            throw new BundleFormatException($"Entry '{EntryNames.Printable(name)}' is {count} bytes but its header says {expected}.");
        }

        if (expectedCrc is { } wanted && wanted != crc)
        {
            throw new BundleFormatException($"Entry '{EntryNames.Printable(name)}' is corrupt: its checksum does not match.");
        }
    }

    public override int Read(byte[] buffer, int offset, int length) => Read(buffer.AsSpan(offset, length));

    public override int Read(Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        var remaining = expected - count;
        if (remaining <= 0)
        {
            Span<byte> probe = stackalloc byte[1];
            if (ReadInner(probe) > 0)
            {
                throw new BundleFormatException($"Entry '{EntryNames.Printable(name)}' is larger than its header says ({expected} bytes).");
            }

            return 0;
        }

        var read = ReadInner(buffer[..(int)Math.Min(buffer.Length, remaining)]);
        count += read;
        crc = Crc32.Update(crc, buffer[..read]);
        return read;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int length) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private int ReadInner(Span<byte> buffer)
    {
        try
        {
            return inner.Read(buffer);
        }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException)
        {
            throw new BundleFormatException($"Entry '{EntryNames.Printable(name)}' is corrupt: {error.Message}", error);
        }
    }
}
