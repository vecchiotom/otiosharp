using System.Text;

namespace OtioSharp.Bundles.Tests;

public class BoundedStreamTests
{
    private static readonly byte[] Payload = Encoding.ASCII.GetBytes("123456789");
    private const uint PayloadCrc = 0xCBF43926;

    private static BoundedStream Open(byte[] data, long declared, uint? crc = null) =>
        new(new MemoryStream(data), declared, "media/a.bin", crc);

    private static byte[] Drain(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    [Fact]
    public void The_crc_of_the_check_string_matches_the_published_value()
    {
        Assert.Equal(PayloadCrc, Crc32.Update(0, Payload));
    }

    [Fact]
    public void A_matching_size_and_checksum_complete()
    {
        using var stream = Open(Payload, Payload.Length, PayloadCrc);
        Assert.Equal(Payload, Drain(stream));
        stream.EnsureComplete();
        Assert.Equal(Payload.Length, stream.Count);
    }

    [Fact]
    public void A_wrong_checksum_is_refused_as_corrupt()
    {
        using var stream = Open(Payload, Payload.Length, PayloadCrc ^ 1);
        Drain(stream);
        var error = Assert.Throws<BundleFormatException>(stream.EnsureComplete);
        Assert.Contains("checksum", error.Message);
    }

    [Fact]
    public void A_missing_checksum_is_not_checked()
    {
        using var stream = Open(Payload, Payload.Length);
        Drain(stream);
        stream.EnsureComplete();
    }

    [Fact]
    public void An_entry_shorter_than_its_header_says_is_refused()
    {
        using var stream = Open(Payload, Payload.Length + 5, PayloadCrc);
        Drain(stream);
        var error = Assert.Throws<BundleFormatException>(stream.EnsureComplete);
        Assert.Contains("header says", error.Message);
    }

    [Fact]
    public void An_entry_longer_than_its_header_says_is_refused_while_reading()
    {
        using var stream = Open(Payload, Payload.Length - 3);
        var error = Assert.Throws<BundleFormatException>(() => Drain(stream));
        Assert.Contains("larger than its header says", error.Message);
    }

    [Fact]
    public void An_entry_larger_than_declared_by_one_byte_is_refused_at_the_boundary()
    {
        using var stream = Open(Payload, Payload.Length - 1);
        var buffer = new byte[Payload.Length - 1];
        Assert.Equal(buffer.Length, stream.Read(buffer, 0, buffer.Length));
        Assert.Throws<BundleFormatException>(() => stream.Read(buffer, 0, 1));
    }

    [Fact]
    public void A_zero_length_entry_with_data_is_refused()
    {
        using var stream = Open(Payload, 0);
        Assert.Throws<BundleFormatException>(() => stream.Read(new byte[4], 0, 4));
    }

    [Fact]
    public void A_corrupt_compressed_stream_is_reported_as_a_format_error()
    {
        using var stream = new BoundedStream(new FailingStream(new InvalidDataException("bad block")), 10, "media/a.bin");
        var error = Assert.Throws<BundleFormatException>(() => stream.Read(new byte[4], 0, 4));
        Assert.IsType<InvalidDataException>(error.InnerException);
    }

    [Fact]
    public void The_stream_is_forward_only()
    {
        using var stream = Open(Payload, Payload.Length);
        Assert.False(stream.CanSeek);
        Assert.False(stream.CanWrite);
        Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.Throws<NotSupportedException>(() => stream.Length);
    }

    private sealed class FailingStream(Exception error) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw error;

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
