using System.Text;
using Xunit;

namespace OtioSharp.Tests;

public class WriteStreamTests : IDisposable
{
    private readonly string work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "otiosharp_write_" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(work, true);

    private const int ChunkBytes = 64 * 1024;

    private static RationalTime Frames(double frames) => new(frames, 24);

    private static Timeline Empty() => new() { Name = "empty" };

    private static Timeline Unicode()
    {
        var timeline = new Timeline { Name = "日本語 😀 café \"quoted\" \\ / \t\n" };
        var track = new Track { Name = "V1", Kind = "Video" };
        timeline.Tracks.Children.Add(track);
        var clip = new Clip { Name = "üñíçødé 🎬", SourceRange = new TimeRange(Frames(0), Frames(10)) };
        clip.Metadata["emoji"] = "😀🎬";
        clip.Metadata["control"] = "\u0001\u001f";
        track.Children.Add(clip);
        return timeline;
    }

    private static Timeline Numbers()
    {
        var timeline = new Timeline { Name = "numbers" };
        timeline.Metadata["max"] = long.MaxValue;
        timeline.Metadata["min"] = long.MinValue;
        timeline.Metadata["big"] = 1.7976931348623157e308;
        timeline.Metadata["tiny"] = 5e-324;
        timeline.Metadata["third"] = 1.0 / 3.0;
        timeline.Metadata["nan"] = double.NaN;
        timeline.Metadata["inf"] = double.PositiveInfinity;
        timeline.Metadata["negative_zero"] = -0.0;
        var track = new Track { Name = "A1", Kind = "Audio" };
        timeline.Tracks.Children.Add(track);
        track.Children.Add(new Clip { Name = "c", SourceRange = new TimeRange(new RationalTime(1e15, 29.97), new RationalTime(0.1, 23.976)) });
        return timeline;
    }

    private static Timeline DeepMetadata()
    {
        var timeline = new Timeline { Name = "deep" };
        object? nested = "leaf";
        for (var level = 0; level < 40; level++)
        {
            nested = new Dictionary<string, object?> { ["level"] = (long)level, ["list"] = new List<object?> { nested, null, true, 1.5 }, ["empty"] = new Dictionary<string, object?>() };
        }

        timeline.Metadata["deep"] = nested;
        timeline.Metadata["empty_list"] = new List<object?>();
        return timeline;
    }

    private static Timeline Large()
    {
        var timeline = new Timeline { Name = "large" };
        var track = new Track { Name = "V1", Kind = "Video" };
        timeline.Tracks.Children.Add(track);
        for (var index = 0; index < 3000; index++)
        {
            track.Children.Add(new Clip { Name = "clip " + index, SourceRange = new TimeRange(Frames(index), Frames(24)) });
        }

        return timeline;
    }

    public static IEnumerable<object[]> Documents()
    {
        foreach (var indent in new[] { 0, 1, 2, 4, 32 })
        {
            yield return new object[] { "empty", indent };
            yield return new object[] { "unicode", indent };
            yield return new object[] { "numbers", indent };
            yield return new object[] { "deep", indent };
            yield return new object[] { "large", indent };
        }
    }

    private static Timeline Build(string name) => name switch
    {
        "empty" => Empty(),
        "unicode" => Unicode(),
        "numbers" => Numbers(),
        "deep" => DeepMetadata(),
        _ => Large(),
    };

    [Theory]
    [MemberData(nameof(Documents))]
    public void WriteTo_and_WriteFile_match_the_UTF8_bytes_of_ToJson(string name, int indent)
    {
        using var document = Build(name);
        var expected = new UTF8Encoding(false).GetBytes(document.ToJson(indent));

        using var stream = new MemoryStream();
        document.WriteTo(stream, indent);
        var path = Path.Combine(work, name + indent + ".otio");
        document.WriteFile(path, indent);

        Assert.Equal(expected, stream.ToArray());
        Assert.Equal(expected, File.ReadAllBytes(path));
    }

    [Fact]
    public void WriteTo_writes_in_bounded_chunks()
    {
        using var document = Large();
        var sink = new ChunkRecordingStream();

        document.WriteTo(sink);

        Assert.True(sink.Total > ChunkBytes * 4);
        Assert.True(sink.LargestWrite <= ChunkBytes);
    }

    [Fact]
    public void WriteTo_rejects_a_null_or_read_only_stream()
    {
        using var document = Empty();
        using var readOnly = new MemoryStream(new byte[1], false);

        Assert.Throws<ArgumentNullException>(() => document.WriteTo(null!));
        Assert.Throws<ArgumentException>(() => document.WriteTo(readOnly));
    }

    [Fact]
    public void A_failing_stream_surfaces_its_exception()
    {
        using var document = Large();

        Assert.Throws<IOException>(() => document.WriteTo(new FailingStream()));
    }

    [Fact]
    public void A_stream_failing_after_the_first_chunk_stops_the_write_and_rethrows_the_same_exception()
    {
        using var document = Large();
        var failure = new IOException("disk full");
        var stream = new FailAfterStream(1, failure);

        var thrown = Assert.Throws<IOException>(() => document.WriteTo(stream));

        Assert.Same(failure, thrown);
        Assert.Equal(2, stream.Attempts);
    }

    [Fact]
    public void A_write_failing_after_the_first_chunk_leaves_the_destination_and_no_temporary_file()
    {
        using var document = Large();
        var path = Path.Combine(work, "kept.otio");
        File.WriteAllText(path, "original");

        Assert.Throws<IOException>(() => document.WriteFile(path, 4, stream => new FailAfterStream(1, new IOException("disk full"))));

        Assert.Equal("original", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFileSystemEntries(work));
    }

    [Fact]
    public void A_stream_that_uses_the_object_being_written_is_refused()
    {
        using var document = Large();
        var stream = new CallbackStream(() => document.ToJson());

        Assert.Throws<InvalidOperationException>(() => document.WriteTo(stream));

        Assert.StartsWith("{", document.ToJson(0));
    }

    [Fact]
    public async Task WriteTo_holds_the_native_lock_until_the_stream_returns()
    {
        using var document = Large();
        using var other = Empty();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var stream = new CallbackStream(() =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(60));
        });
        var writer = Task.Run(() => document.WriteTo(stream));
        try
        {
            Assert.True(await Task.Run(() => entered.Wait(TimeSpan.FromSeconds(30))));

            var reader = Task.Run(() => other.ToJson());

            var first = await Task.WhenAny(reader, Task.Delay(500));
            Assert.NotSame(reader, first);
            release.Set();
            await reader.WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            release.Set();
            await writer.WaitAsync(TimeSpan.FromSeconds(90));
        }
    }

    [Fact]
    public void A_document_nested_past_the_cap_is_refused_before_the_destination_is_touched()
    {
        using var deep = Chain(OtioReadOptions.MaxSupportedObjectDepth + 1);
        var path = Path.Combine(work, "kept.otio");
        File.WriteAllText(path, "original");
        using var stream = new MemoryStream();

        var fromStream = Assert.Throws<OtioException>(() => deep.WriteTo(stream));
        var fromFile = Assert.Throws<OtioException>(() => deep.WriteFile(path));

        Assert.Equal(OtioReadOptions.NestingTooDeepCode, fromStream.Code);
        Assert.Equal(OtioReadOptions.NestingTooDeepCode, fromFile.Code);
        Assert.Equal(Assert.Throws<OtioException>(() => deep.ToJson()).Message, fromFile.Message);
        Assert.Equal(0, stream.Length);
        Assert.Equal("original", File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFileSystemEntries(work));
    }

    [Fact]
    public void A_failure_while_writing_the_temporary_file_leaves_the_destination_and_no_temporary_file()
    {
        using var document = Large();
        var path = Path.Combine(work, "kept.otio");
        File.WriteAllText(path, "original");

        Assert.Throws<IOException>(() => document.WriteFile(path, 4, _ => new FailingStream()));

        Assert.Equal("original", File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFileSystemEntries(work));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void The_temporary_file_is_owner_only_from_creation()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var document = Empty();
        var path = Path.Combine(work, "out.otio");
        UnixFileMode? seen = null;

        document.WriteFile(path, 4, stream => new InspectingStream(stream, () => seen = File.GetUnixFileMode(((FileStream)stream).Name)));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, seen);
    }

    [Fact]
    public void A_file_with_the_temporary_name_that_this_call_did_not_create_is_not_deleted()
    {
        using var document = Empty();
        var path = Path.Combine(work, "out.otio");
        var collision = Path.Combine(work, ".collision.tmp");
        File.WriteAllText(collision, "someone else");

        Assert.ThrowsAny<IOException>(() => document.WriteFile(path, 4, null, ".collision.tmp"));

        Assert.Equal("someone else", File.ReadAllText(collision));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void A_failed_move_leaves_the_destination_and_no_temporary_file()
    {
        using var document = Empty();
        var destination = Path.Combine(work, "folder");
        Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(destination, "inside.txt"), "x");

        Assert.True(Record.Exception(() => document.WriteFile(destination)) is IOException or UnauthorizedAccessException);

        Assert.Equal(new[] { destination }, Directory.GetFileSystemEntries(work));
        Assert.True(File.Exists(Path.Combine(destination, "inside.txt")));
    }

    [Fact]
    public void WriteFile_replaces_an_existing_file_and_leaves_no_temporary_file()
    {
        using var document = Unicode();
        var path = Path.Combine(work, "out.otio");
        File.WriteAllText(path, "old content that is much longer than nothing at all, again and again and again");

        document.WriteFile(path);

        Assert.Equal(document.ToJson(), File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFileSystemEntries(work));
    }

    [Fact]
    public void WriteFile_into_a_missing_folder_fails_without_creating_it()
    {
        using var document = Empty();
        var path = Path.Combine(work, "missing", "out.otio");

        Assert.ThrowsAny<IOException>(() => document.WriteFile(path));

        Assert.False(Directory.Exists(Path.Combine(work, "missing")));
    }

    [Theory]
    [InlineData(0x1A4, 0x1A4)]
    [InlineData(0x1FF, 0x1ED)]
    [InlineData(0x9ED, 0x1ED)]
    [InlineData(0x5ED, 0x1ED)]
    [InlineData(0x3FF, 0x1ED)]
    [InlineData(0x180, 0x180)]
    public void WriteFile_masks_the_mode_of_the_file_it_replaces(int before, int after)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var document = Empty();
        var path = Path.Combine(work, "mode.otio");
        File.WriteAllText(path, "old");
        File.SetUnixFileMode(path, (UnixFileMode)before);

        document.WriteFile(path);

        Assert.Equal((UnixFileMode)after, File.GetUnixFileMode(path));
    }

    [Fact]
    public void WriteFile_creates_a_new_file_owner_only()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var document = Empty();
        var path = Path.Combine(work, "new.otio");

        document.WriteFile(path);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }

    [Fact]
    public void A_symbolic_link_destination_is_replaced_owner_only_and_the_target_is_untouched()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var document = Empty();
        var target = Path.Combine(work, "target.txt");
        var link = Path.Combine(work, "link.otio");
        File.WriteAllText(target, "target");
        File.SetUnixFileMode(target, (UnixFileMode)0x9B6);
        File.CreateSymbolicLink(link, target);

        document.WriteFile(link);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(link));
        Assert.Equal((UnixFileMode)0x9B6, File.GetUnixFileMode(target));
        Assert.Equal("target", File.ReadAllText(target));
    }

    [Fact]
    public void A_dangling_symbolic_link_destination_is_replaced()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var document = Empty();
        var link = Path.Combine(work, "dangling.otio");
        File.CreateSymbolicLink(link, Path.Combine(work, "nowhere"));

        document.WriteFile(link);

        Assert.Null(new FileInfo(link).LinkTarget);
        Assert.False(File.Exists(Path.Combine(work, "nowhere")));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(link));
    }

    [Fact]
    public void A_failure_before_the_move_leaves_the_destination_and_no_temporary_file()
    {
        using var document = Large();
        var path = Path.Combine(work, "kept.otio");
        File.WriteAllText(path, "original");

        Assert.ThrowsAny<IOException>(() => document.WriteFile(Path.Combine(work, "kept.otio", "child.otio")));

        Assert.Equal("original", File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFileSystemEntries(work));
    }

    [Fact]
    public void WriteFile_replaces_a_symbolic_link_and_does_not_write_through_it()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var document = Empty();
        var target = Path.Combine(work, "target.txt");
        var link = Path.Combine(work, "link.otio");
        File.WriteAllText(target, "target stays");
        File.CreateSymbolicLink(link, target);

        document.WriteFile(link);

        Assert.Equal("target stays", File.ReadAllText(target));
        Assert.Null(new FileInfo(link).LinkTarget);
        Assert.Equal(document.ToJson(), File.ReadAllText(link));
    }

    [Fact]
    public void WriteFile_rejects_a_null_or_empty_path()
    {
        using var document = Empty();

        Assert.Throws<ArgumentNullException>(() => document.WriteFile(null!));
        Assert.Throws<ArgumentException>(() => document.WriteFile(string.Empty));
    }

    private static Stack Chain(int levels)
    {
        var current = new Stack();
        for (var level = 1; level < levels; level++)
        {
            var parent = new Stack();
            parent.Children.Add(current);
            current = parent;
        }

        return current;
    }

    private sealed class ChunkRecordingStream : Stream
    {
        internal long Total { get; private set; }

        internal int LargestWrite { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Record(count);

        public override void Write(ReadOnlySpan<byte> buffer) => Record(buffer.Length);

        private void Record(int count)
        {
            Total += count;
            LargestWrite = Math.Max(LargestWrite, count);
        }
    }

    private sealed class InspectingStream(Stream inner, Action onFirstWrite) : Stream
    {
        private bool inspected;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (!inspected)
            {
                inspected = true;
                onFirstWrite();
            }

            inner.Write(buffer);
        }
    }

    private sealed class FailingStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("disk full");

        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("disk full");
    }

    private sealed class FailAfterStream(int succeedingWrites, Exception failure) : Stream
    {
        public int Attempts { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Attempts++;
            if (Attempts > succeedingWrites)
            {
                throw failure;
            }
        }
    }

    private sealed class CallbackStream(Action onWrite) : Stream
    {
        private int writes;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (writes++ == 0)
            {
                onWrite();
            }
        }
    }
}
