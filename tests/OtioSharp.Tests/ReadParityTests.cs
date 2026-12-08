using System.Text;
using Xunit;

namespace OtioSharp.Tests;

internal static class LegacyReadOracle
{
    internal static string ReadChecked(Stream stream, OtioReadOptions options)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int read;
        while ((read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, options.MaxBytes + 1 - buffer.Length))) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > options.MaxBytes)
            {
                throw new OtioException(OtioReadOptions.DocumentTooLargeCode, $"The document exceeds {options.MaxBytes} bytes.");
            }
        }

        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (ArgumentException)
        {
            throw new OtioException(1005, "The document is not valid UTF-8.");
        }

        if (text.Contains('\0'))
        {
            throw new OtioException(1005, "The document contains a NUL character.");
        }

        CheckDepth(new StringReader(text), options.MaxDepth);
        return text;
    }

    internal static void CheckText(string json, OtioReadOptions options)
    {
        if (Encoding.UTF8.GetByteCount(json) > options.MaxBytes)
        {
            throw new OtioException(OtioReadOptions.DocumentTooLargeCode, $"The document exceeds {options.MaxBytes} bytes.");
        }

        CheckDepth(new StringReader(json), options.MaxDepth);
    }

    private static void CheckDepth(TextReader reader, int maxDepth)
    {
        var depth = 0;
        var inString = false;
        var escaped = false;
        int next;
        while ((next = reader.Read()) >= 0)
        {
            var current = (char)next;
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (current == '\\')
                {
                    escaped = true;
                }
                else if (current == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (current == '"')
            {
                inString = true;
            }
            else if (current is '[' or '{')
            {
                if (++depth > maxDepth)
                {
                    throw new OtioException(OtioReadOptions.NestingTooDeepCode, $"The document nests deeper than {maxDepth} levels.");
                }
            }
            else if (current is ']' or '}' && depth > 0)
            {
                depth--;
            }
        }
    }
}

public class ReadParityTests
{
    private sealed class ChoppedStream(byte[] data, int chunk, bool seekable, long reportedLength) : Stream
    {
        private int position;

        public override bool CanRead => true;

        public override bool CanSeek => seekable;

        public override bool CanWrite => false;

        public override long Length => seekable ? reportedLength : throw new NotSupportedException();

        public override long Position
        {
            get => seekable ? position : throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var take = Math.Min(Math.Min(count, chunk), data.Length - position);
            Array.Copy(data, position, buffer, offset, take);
            position += take;
            return take;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static string Outcome(Func<string> action)
    {
        try
        {
            return action();
        }
        catch (OtioException error)
        {
            return $"{error.GetType().FullName}|{error.Code}|{error.Message}";
        }
    }

    private static string Combined(byte[] bytes, OtioObject? parsed)
    {
        parsed?.Dispose();
        return "ok:" + Convert.ToHexString(bytes) + "|parse:ok";
    }

    private static unsafe string OldParse(byte[] bytes, OtioReadOptions options)
    {
        var terminated = new byte[bytes.Length + 1];
        bytes.CopyTo(terminated, 0);
        var limits = options.ToNativeLimits();
        NativeError error = default;
        IntPtr handle;
        fixed (byte* json = terminated)
        {
            handle = NativeMethods.ReadStringLimited(json, &limits, &error);
        }

        if (handle == IntPtr.Zero)
        {
            throw new OtioException(error.Code, error.GetMessage());
        }

        NativeMethods.Release(handle);
        return "ok:" + Convert.ToHexString(bytes) + "|parse:ok";
    }

    private static string OldStream(byte[] data, OtioReadOptions options) =>
        Outcome(() => OldParse(Encoding.UTF8.GetBytes(LegacyReadOracle.ReadChecked(new MemoryStream(data), options)), options));

    private static byte[] CopyOut(NativeDocument document, int length)
    {
        Assert.Equal(length, document.Capacity);
        return document.AsSpan(length).ToArray();
    }

    private static string NewStream(Stream stream, OtioReadOptions options) =>
        Outcome(() =>
        {
            using var document = options.FillStream(stream, out var length);
            var bytes = CopyOut(document, length);
            return Combined(bytes, document.Parse(length, options));
        });

    private static string OldText(string text, OtioReadOptions options) =>
        Outcome(() =>
        {
            LegacyReadOracle.CheckText(text, options);
            return OldParse(Encoding.UTF8.GetBytes(text), options);
        });

    private static string NewText(string text, OtioReadOptions options) =>
        Outcome(() =>
        {
            using var document = options.FillText(text, out var length);
            var bytes = CopyOut(document, length);
            return Combined(bytes, document.Parse(length, options));
        });

    private static string Nested(int depth, string leaf = "1")
    {
        var open = new StringBuilder();
        var close = new StringBuilder();
        for (var level = 0; level < depth; level++)
        {
            open.Append(level % 2 == 0 ? "[" : "{\"k\":");
            close.Insert(0, level % 2 == 0 ? "]" : "}");
        }

        return open + leaf + close;
    }

    private static string RandomJson(Random random, int budget)
    {
        var builder = new StringBuilder();
        Value(random, builder, 0, ref budget);
        return builder.ToString();
    }

    private static void Value(Random random, StringBuilder builder, int level, ref int budget)
    {
        budget--;
        var kind = budget <= 0 || level > 40 ? random.Next(4, 8) : random.Next(8);
        switch (kind)
        {
            case 0:
            case 1:
                builder.Append('[');
                for (var item = random.Next(0, 5); item > 0; item--)
                {
                    Value(random, builder, level + 1, ref budget);
                    builder.Append(item > 1 ? "," : string.Empty);
                }

                builder.Append(']');
                break;
            case 2:
            case 3:
                builder.Append('{');
                for (var item = random.Next(0, 5); item > 0; item--)
                {
                    builder.Append(RandomString(random)).Append(':');
                    Value(random, builder, level + 1, ref budget);
                    builder.Append(item > 1 ? "," : string.Empty);
                }

                builder.Append('}');
                break;
            case 4:
            case 5:
                builder.Append(RandomString(random));
                break;
            case 6:
                builder.Append(random.Next(-1000, 1000));
                break;
            default:
                builder.Append(random.Next(2) == 0 ? "true" : "null");
                break;
        }
    }

    private static string RandomString(Random random)
    {
        string[] pieces =
        [
            "a", "[", "]", "{", "}", "\\\"", "\\\\", "\\u0000", "\\u005b", "\\ud83d\\ude00", "é", "\U0001F600", "\\n", "x y", "\\\\\\\"", ",", ":"
        ];
        var builder = new StringBuilder("\"");
        for (var count = random.Next(0, 8); count > 0; count--)
        {
            builder.Append(pieces[random.Next(pieces.Length)]);
        }

        return builder.Append('"').ToString();
    }

    private static IEnumerable<byte[]> Corpus()
    {
        foreach (var path in Directory.EnumerateFiles(TestPaths.SampleData(), "*.otio").OrderBy(file => file))
        {
            yield return File.ReadAllBytes(path);
        }

        var random = new Random(20260612);
        for (var index = 0; index < 400; index++)
        {
            yield return Encoding.UTF8.GetBytes(RandomJson(random, random.Next(1, 200)));
        }

        foreach (var depth in new[] { 1, 2, 3, 63, 64, 65, 255, 256, 257, 258, 300 })
        {
            yield return Encoding.UTF8.GetBytes(Nested(depth));
            yield return Encoding.UTF8.GetBytes(Nested(depth, "\"]]]}}}\\\"[[[\""));
        }

        yield return [];
        yield return "\uFEFF{}"u8.ToArray();
        yield return [0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}'];
        yield return [(byte)'{', 0, (byte)'}'];
        yield return [0];
        yield return [(byte)'"', 0xC3, (byte)'"'];
        yield return [0xFF, 0xFE];
        yield return [0xED, 0xA0, 0x80];
        yield return [0xC0, 0xAF];
        yield return [0xF4, 0x90, 0x80, 0x80];
        yield return "[\"\\"u8.ToArray();
        yield return "[\"\\\""u8.ToArray();
        yield return "\"\\"u8.ToArray();
        yield return "]]]}}}[[["u8.ToArray();
        yield return "{\"a\":\"\\\\\"}"u8.ToArray();
        yield return Encoding.UTF8.GetBytes("[\"\\😀\",[\"\\é\"]]");
        yield return Encoding.UTF8.GetBytes("[\"\ud83d\"]");
    }

    [Fact]
    public void Streams_match_the_legacy_reader_over_the_whole_corpus()
    {
        var cases = 0;
        foreach (var data in Corpus())
        {
            var depths = new[] { OtioReadOptions.DefaultMaxDepth, 1, 2, 3, 64 };
            var sizes = new List<long> { OtioReadOptions.Default.MaxBytes, Math.Max(1, data.Length), data.Length + 1 };
            if (data.Length > 1)
            {
                sizes.Add(data.Length - 1);
            }

            foreach (var depth in depths)
            {
                foreach (var size in sizes)
                {
                    var options = new OtioReadOptions { MaxDepth = depth, MaxBytes = size };
                    var expected = OldStream(data, options);
                    Assert.Equal(expected, NewStream(new MemoryStream(data), options));
                    Assert.Equal(expected, NewStream(new ChoppedStream(data, 7, false, 0), options));
                    Assert.Equal(expected, NewStream(new ChoppedStream(data, 1000, false, 0), options));
                    Assert.Equal(expected, NewStream(new ChoppedStream(data, 5, true, data.Length), options));
                    Assert.Equal(expected, NewStream(new ChoppedStream(data, 100000, true, data.Length / 2), options));
                    Assert.Equal(expected, NewStream(new ChoppedStream(data, 3, true, 0), options));
                    cases += 6;
                }
            }
        }

        Assert.True(cases > 20000, cases.ToString());
    }

    [Fact]
    public void Depth_boundaries_match_at_the_default_and_at_custom_limits()
    {
        var cases = 0;
        foreach (var limit in new[] { 1, 2, 5, 64, 255, 256, 257, 1024 })
        {
            var options = new OtioReadOptions { MaxDepth = limit };
            foreach (var depth in new[] { limit - 1, limit, limit + 1 }.Where(value => value > 0))
            {
                var data = Encoding.UTF8.GetBytes(Nested(depth));
                var expected = OldStream(data, options);
                Assert.Equal(expected, NewStream(new MemoryStream(data), options));
                var text = Encoding.UTF8.GetString(data);
                Assert.Equal(OldText(text, options), NewText(text, options));
                cases++;
            }
        }

        Assert.Equal(23, cases);
        Assert.DoesNotContain("|7|", OldStream(Encoding.UTF8.GetBytes(Nested(256)), OtioReadOptions.Default));
        Assert.Contains("|7|", OldStream(Encoding.UTF8.GetBytes(Nested(257)), OtioReadOptions.Default));
    }

    [Fact]
    public void Text_matches_the_legacy_check_over_the_corpus()
    {
        var cases = 0;
        foreach (var data in Corpus())
        {
            var text = Encoding.UTF8.GetString(data);
            foreach (var depth in new[] { OtioReadOptions.DefaultMaxDepth, 1, 3, 64 })
            {
                foreach (var size in new long[] { OtioReadOptions.Default.MaxBytes, Math.Max(1, Encoding.UTF8.GetByteCount(text)), Math.Max(1, Encoding.UTF8.GetByteCount(text) - 1) })
                {
                    var options = new OtioReadOptions { MaxDepth = depth, MaxBytes = size };
                    Assert.Equal(OldText(text, options), NewText(text, options));
                    cases++;
                }
            }
        }

        var lone = "[\"\ud83d\"]";
        Assert.Equal(OldText(lone, OtioReadOptions.Default), NewText(lone, OtioReadOptions.Default));
        Assert.True(cases > 5000, cases.ToString());
    }

    [Fact]
    public void A_stream_that_keeps_growing_past_the_limit_raises_the_same_named_error()
    {
        var data = Encoding.UTF8.GetBytes(Nested(3, "\"" + new string('a', 5000) + "\""));
        var options = new OtioReadOptions { MaxBytes = 1000 };
        var expected = OldStream(data, options);

        Assert.Contains($"|{OtioReadOptions.DocumentTooLargeCode}|The document exceeds 1000 bytes.", expected);
        Assert.Equal(expected, NewStream(new ChoppedStream(data, 64, true, 10), options));
        Assert.Equal(expected, NewStream(new ChoppedStream(data, 64, true, 1000), options));
    }

    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(134217728L)]
    [InlineData(67108864L)]
    public void A_stream_that_reports_a_huge_length_does_not_make_the_reader_allocate_it(long reportedLength)
    {
        var data = "{\"OTIO_SCHEMA\":\"Clip.1\"}"u8.ToArray();
        var options = new OtioReadOptions();
        var before = GC.GetAllocatedBytesForCurrentThread();

        var outcome = NewStream(new ChoppedStream(data, 64, true, reportedLength), options);

        Assert.StartsWith("ok", outcome);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 4 * 1024 * 1024);
    }

    [Fact]
    public void A_stream_whose_length_is_smaller_than_its_content_still_reads_all_of_it_and_hits_the_limit()
    {
        var data = Encoding.UTF8.GetBytes("[" + new string(' ', 3000) + "]");
        var roomy = new OtioReadOptions();
        var tight = new OtioReadOptions { MaxBytes = 2000 };

        Assert.Equal(OldStream(data, roomy), NewStream(new ChoppedStream(data, 100, true, 3), roomy));
        Assert.Equal(OldStream(data, tight), NewStream(new ChoppedStream(data, 100, true, 3), tight));
        Assert.Contains($"|{OtioReadOptions.DocumentTooLargeCode}|", OldStream(data, tight));
    }

    [Fact]
    public void Text_after_a_nul_is_not_rejected_by_the_check_as_before()
    {
        var text = "{}\0garbage";

        Assert.DoesNotContain("|1005|", OldText(text, OtioReadOptions.Default));
        Assert.Equal(OldText(text, OtioReadOptions.Default), NewText(text, OtioReadOptions.Default));
    }

    [Fact]
    public void A_valid_prefix_before_an_embedded_nul_ignores_the_tail_in_both_readers()
    {
        var options = new OtioReadOptions { MaxObjects = 1 };
        var prefix = "{\"OTIO_SCHEMA\":\"Clip.1\",\"metadata\":{}}";
        var text = prefix + "\0" + string.Concat(Enumerable.Repeat("{\"OTIO_SCHEMA\":\"A.1\"}", 1000));

        Assert.Equal(OldText(text, options), NewText(text, options));
        using var parsed = OtioObject.ReadString(text, options);
        Assert.Equal("Clip", parsed.SchemaName);
    }

    [Fact]
    public void A_document_of_exactly_the_limit_is_accepted_and_one_more_byte_is_refused()
    {
        var prefix = "{\"OTIO_SCHEMA\":\"Clip.1\"}";
        var data = Encoding.UTF8.GetBytes(prefix + new string(' ', 100 - prefix.Length));
        var exact = new OtioReadOptions { MaxBytes = 100 };
        var below = new OtioReadOptions { MaxBytes = 99 };

        Assert.StartsWith("ok", NewStream(new MemoryStream(data), exact));
        Assert.Contains($"|{OtioReadOptions.DocumentTooLargeCode}|", NewStream(new MemoryStream(data), below));
        Assert.Equal(OldStream(data, below), NewStream(new MemoryStream(data), below));
    }

    [Theory]
    [MemberData(nameof(SampleNames))]
    public void Reading_a_sample_from_bytes_text_and_file_gives_the_same_document(string name)
    {
        var path = TestPaths.Sample(name);
        var fromFile = OtioObject.ReadFile(path);
        var fromString = OtioObject.ReadString(File.ReadAllText(path));
        using var stream = new ChoppedStream(File.ReadAllBytes(path), 4096, false, 0);
        var fromStream = OtioObject.ReadStream(stream);

        Assert.Equal(fromFile.ToJson(), fromString.ToJson());
        Assert.Equal(fromFile.ToJson(), fromStream.ToJson());
    }

    public static IEnumerable<object[]> SampleNames() => TestPaths.AllSamples();
}
