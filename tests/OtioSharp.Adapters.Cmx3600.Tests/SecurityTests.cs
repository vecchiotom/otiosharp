using System.Diagnostics;
using Xunit;
using static OtioSharp.Adapters.Cmx3600.Tests.TestSupport;

namespace OtioSharp.Adapters.Cmx3600.Tests;

public class SecurityTests
{
    private const string Header = "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n";

    public static IEnumerable<object[]> Fields() =>
        new[] { "title", "clip name", "url", "comment", "marker name", "marker color", "stored reel", "reference name", "asc sat", "asc sop" }
            .SelectMany(field => new[] { "\n", "\r", "\u0085", "\u2028", "\u2029", "\u0007" }.Select(value => new object[] { field, value }));

    [Theory]
    [MemberData(nameof(Fields))]
    public void Line_breaks_and_control_characters_are_refused_when_writing(string field, string hostile)
    {
        var clip = MakeClip("clip", "/var/tmp/clip.mov", 0, 24);
        var timeline = MakeTimeline("title", clip);
        var bad = "x" + hostile + "002  FORGED  V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00";
        var metadata = new Dictionary<string, object?>();
        switch (field)
        {
            case "title":
                timeline.Name = bad;
                break;
            case "clip name":
                clip.Name = bad;
                break;
            case "url":
                ((ExternalReference)clip.MediaReference!).TargetUrl = bad;
                break;
            case "comment":
                metadata["cmx_3600"] = new Dictionary<string, object?> { ["comments"] = new List<object?> { bad } };
                break;
            case "marker name":
                clip.Markers.Add(new Marker { Name = bad, MarkedRange = Range(0, 0) });
                break;
            case "marker color":
                clip.Markers.Add(new Marker { Color = bad, Name = "m", MarkedRange = Range(0, 0) });
                break;
            case "stored reel":
                metadata["cmx_3600"] = new Dictionary<string, object?> { ["reel"] = bad };
                break;
            case "reference name":
                clip.MediaReference!.Name = bad;
                break;
            case "asc sat":
                metadata["cdl"] = new Dictionary<string, object?> { ["asc_sat"] = bad };
                break;
            default:
                metadata["cdl"] = new Dictionary<string, object?>
                {
                    ["asc_sop"] = new Dictionary<string, object?>
                    {
                        ["slope"] = new List<object?> { bad, 1.0, 1.0 },
                        ["offset"] = new List<object?> { 0.0, 0.0, 0.0 },
                        ["power"] = new List<object?> { 1.0, 1.0, 1.0 },
                    },
                };
                break;
        }

        foreach (var (key, value) in metadata)
        {
            clip.Metadata[key] = value;
        }

        var options = new Cmx3600WriteOptions { ReelNameLength = field == "stored reel" ? 8 : null };
        Assert.Throws<EdlNotSupportedException>(() => Cmx3600.Write(timeline, options));
    }

    [Fact]
    public void Tabs_in_names_survive_a_read_then_write_but_not_in_reels()
    {
        var timeline = Read(Header + "* FROM CLIP NAME:  a\tb\n* SOME\tNOTE\n");
        var text = Write(timeline);
        Assert.Contains("a\tb", text);
        Assert.Contains("* SOME\tNOTE", text);

        var clip = MakeClip("c", "/x.mov", 0, 24, "bad\treel");
        Assert.Throws<EdlNotSupportedException>(() => Write(MakeTimeline("t", clip)));
    }

    [Fact]
    public void Nested_compositions_and_misplaced_transitions_are_named_errors()
    {
        Clip Fresh() => MakeClip("c", "/x.mov", 0, 24);
        var nested = MakeTimeline("t", Fresh(), new Stack { SourceRange = Range(0, 24) });
        Assert.Throws<EdlNotSupportedException>(() => Write(nested));

        var transitionThenStack = MakeTimeline("t", Fresh(), MakeTransition(0, 6), new Stack { SourceRange = Range(0, 24) });
        Assert.Throws<EdlNotSupportedException>(() => Write(transitionThenStack));

        var stackThenTransition = MakeTimeline("t", new Stack { SourceRange = Range(0, 24) }, MakeTransition(6, 0), Fresh());
        Assert.Throws<EdlNotSupportedException>(() => Write(stackThenTransition));
    }

    [Fact]
    public void A_disposed_or_unreadable_caller_stream_or_reader_is_a_named_error()
    {
        var disposed = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Header));
        disposed.Dispose();
        Assert.Throws<EdlParseException>(() => Cmx3600.ReadStream(disposed));
        using var writeOnly = new WriteOnlyStream();
        Assert.Throws<EdlParseException>(() => Cmx3600.ReadStream(writeOnly));
        using var failing = new FailingStream();
        Assert.Throws<EdlParseException>(() => Cmx3600.ReadStream(failing));
        var reader = new StringReader(Header);
        reader.Dispose();
        Assert.Throws<EdlParseException>(() => Cmx3600.Read(reader));
    }

    private sealed class FailingStream : Stream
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

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("device failure");

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class WriteOnlyStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
        }
    }

    [Fact]
    public void Input_size_and_event_count_are_capped()
    {
        var text = Header + Header.Replace("001", "002").Replace("00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00", "00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00");
        Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(text, new Cmx3600ReadOptions { MaxBytes = 50 }));
        Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(text, new Cmx3600ReadOptions { MaxEvents = 1 }));
        Assert.Throws<EdlParseException>(() => Cmx3600.Read(new StringReader(text), new Cmx3600ReadOptions { MaxBytes = 50 }));
        using (var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)))
        {
            Assert.Throws<EdlParseException>(() => Cmx3600.ReadStream(stream, new Cmx3600ReadOptions { MaxBytes = 50 }));
        }

        var path = Path.Combine(Path.GetTempPath(), "otiosharp-" + Guid.NewGuid().ToString("N") + ".edl");
        try
        {
            File.WriteAllText(path, text);
            Assert.Throws<EdlParseException>(() => Cmx3600.ReadFile(path, new Cmx3600ReadOptions { MaxBytes = 50 }));
            Assert.Equal(2, Cmx3600.ReadFile(path, new Cmx3600ReadOptions { MaxEvents = 2 }).FindClips().Count);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => Cmx3600.ReadString(text, new Cmx3600ReadOptions { MaxBytes = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Cmx3600.ReadString(text, new Cmx3600ReadOptions { MaxEvents = 0 }));
    }

    [Fact]
    public void Many_lines_are_read_in_linear_time()
    {
        var text = Header + string.Concat(Enumerable.Repeat("* c\n", 150_000));
        var watch = Stopwatch.StartNew();
        var timeline = Cmx3600.ReadString(text);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
        Assert.Single(timeline.Tracks.Children);
    }

    [Fact]
    public void Event_numbers_are_capped()
    {
        var huge = new string('9', 5000);
        var watch = Stopwatch.StartNew();
        Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(huge + "  AX V C 00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"));
        Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(Header + new string('1', 19) + " AX V C 00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"));
        Assert.Throws<EdlTimecodeException>(() => Cmx3600.ReadString("001 AX V C " + new string('1', 5000) + " 100 0 100\n"));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), watch.Elapsed.ToString());
        _ = Cmx3600.ReadString("999999999999999999 AX V C 00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n");
    }

    [Fact]
    public void Hostile_lines_do_not_cause_catastrophic_matching()
    {
        var watch = Stopwatch.StartNew();
        var hostile = new[]
        {
            Header + "M2 " + new string('1', 4000) + " " + new string('.', 4000) + "\n",
            Header + "M2 " + string.Concat(Enumerable.Repeat("1.", 2000)) + "1 00:00:00:0x\n",
            Header + "* FROM CLIP: " + string.Concat(Enumerable.Repeat(".[1-1]", 1300)) + "\n",
            Header + "* FROM CLIP: " + new string('a', 4000) + ".[" + new string('1', 3000) + "-\n",
            Header + "* LOC: 00:00:00:00" + new string(' ', 7000) + "\n",
            Header + "*" + new string(' ', 7000) + "FROM CLIP NAME\n",
            Header + "*ASC_SOP (" + string.Concat(Enumerable.Repeat("1.", 3000)) + "\n",
        };
        foreach (var text in hostile)
        {
            var error = Record.Exception(() => Cmx3600.ReadString(text));
            Assert.True(error is null or EdlException, error?.ToString());
        }

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), watch.Elapsed.ToString());
    }

    [Fact]
    public void Overlong_lines_are_refused()
    {
        Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(Header + "* " + new string('x', 9000) + "\n"));
    }

    [Fact]
    public void Image_sequence_syntax_matches_the_upstream_pattern()
    {
        Assert.True(ImageSequenceSyntax.TryParse("/m/p/seq.[1025-1060].ext", out var syntax));
        Assert.Equal(("[1025-1060]", "1025", "1060"), (syntax.Range, syntax.Start, syntax.End));
        Assert.True(ImageSequenceSyntax.TryParse(".[1-2].e", out _));
        Assert.False(ImageSequenceSyntax.TryParse("/m/seq.[1025].ext", out _));
        Assert.False(ImageSequenceSyntax.TryParse("/m/seq.[1-2].ext/", out _));
        Assert.False(ImageSequenceSyntax.TryParse("/m/seq[1-2].ext", out _));
        Assert.False(ImageSequenceSyntax.TryParse("/m/seq.[a-2].ext", out _));
        Assert.False(ImageSequenceSyntax.TryParse("/m/seq.[1-2].", out _));
    }
}
