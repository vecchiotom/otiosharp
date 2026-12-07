using Xunit;
using static OtioSharp.Adapters.Fcpx.Tests.TestSupport;

namespace OtioSharp.Adapters.Fcpx.Tests;

public class OptionsTests
{
    [Fact]
    public void Default_options_are_a_shared_read_only_instance_with_documented_limits()
    {
        Assert.Same(FcpxReadOptions.Default, FcpxReadOptions.Default);
        Assert.Same(FcpxWriteOptions.Default, FcpxWriteOptions.Default);
        Assert.Equal(64L * 1024 * 1024, FcpxReadOptions.Default.MaxBytes);
        Assert.Equal(256, FcpxReadOptions.Default.MaxDepth);
        Assert.Equal(FcpxUnsupportedElements.Refuse, FcpxReadOptions.Default.UnsupportedElements);
    }

    [Fact]
    public void Changing_an_option_makes_a_copy_and_leaves_the_default_alone()
    {
        var changed = FcpxReadOptions.Default with { MaxElements = 5, UnsupportedElements = FcpxUnsupportedElements.Drop };
        Assert.NotSame(FcpxReadOptions.Default, changed);
        Assert.Equal(1_000_000, FcpxReadOptions.Default.MaxElements);
        Assert.Equal(FcpxUnsupportedElements.Refuse, FcpxReadOptions.Default.UnsupportedElements);
    }

    public static IEnumerable<object[]> InvalidReadOptions() =>
    [
        [new FcpxReadOptions { MaxBytes = 0 }],
        [new FcpxReadOptions { MaxDepth = -1 }],
        [new FcpxReadOptions { MaxElements = 0 }],
        [new FcpxReadOptions { MaxAttributes = 0 }],
        [new FcpxReadOptions { MaxAttributesPerElement = 0 }],
        [new FcpxReadOptions { MaxDistinctNames = 0 }],
        [new FcpxReadOptions { MaxAttributeLength = 0 }],
        [new FcpxReadOptions { MaxTextLength = 0 }],
        [new FcpxReadOptions { MaxNameLength = 0 }],
        [new FcpxReadOptions { MaxObjects = 0 }],
        [new FcpxReadOptions { MaxCompoundDepth = 0 }],
        [new FcpxReadOptions { MaxFrames = 0 }],
        [new FcpxReadOptions { MaxWork = 0 }],
        [new FcpxReadOptions { MaxCopiedChars = 0 }],
        [new FcpxReadOptions { MaxFrameRate = 0 }],
        [new FcpxReadOptions { UnsupportedElements = (FcpxUnsupportedElements)7 }],
    ];

    [Theory]
    [MemberData(nameof(InvalidReadOptions))]
    public void Invalid_read_options_are_refused(FcpxReadOptions options)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Fcpx.ReadString(Minimal(), options));
    }

    [Fact]
    public void Invalid_write_options_are_refused()
    {
        var timeline = MakeTimeline("t", MakeClip("c", "file:///a.mov", 0, 24));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxItems = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxNesting = 0 }));
    }

    [Fact]
    public void Concurrent_reads_with_different_options_do_not_influence_each_other()
    {
        var text = Minimal();
        var results = new string[32];
        Parallel.For(0, results.Length, index =>
        {
            var options = new FcpxReadOptions { MaxElements = index % 2 == 0 ? 3 : 100 };
            try
            {
                Fcpx.ReadString(text, options);
                results[index] = "ok";
            }
            catch (FcpxLimitException failure)
            {
                results[index] = failure.Code;
            }
        });
        for (var index = 0; index < results.Length; index++)
        {
            Assert.Equal(index % 2 == 0 ? "too-many-elements" : "ok", results[index]);
        }
    }

    [Fact]
    public void Reading_a_missing_file_is_a_named_error()
    {
        var failure = Assert.Throws<FcpxParseException>(() => Fcpx.ReadFile(Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N") + ".fcpxml")));
        Assert.Equal("io-error", failure.Code);
    }

    [Fact]
    public void The_root_must_be_an_fcpxml_element()
    {
        var failure = Assert.Throws<FcpxParseException>(() => Fcpx.ReadString("<x/>"));
        Assert.Equal("not-fcpxml", failure.Code);
        failure = Assert.Throws<FcpxParseException>(() => Fcpx.ReadString("<fcpxml xmlns=\"urn:x\"/>"));
        Assert.Equal("not-fcpxml", failure.Code);
    }

    [Fact]
    public void Unsupported_elements_are_refused_by_default_and_reported_when_dropped()
    {
        var text = Minimal().Replace("<spine>", "<spine><transition name=\"Cross Dissolve\" offset=\"1s\" duration=\"1s\"/>");
        var failure = Assert.Throws<FcpxUnsupportedException>(() => Fcpx.ReadString(text));
        Assert.Equal("unsupported-element", failure.Code);
        Assert.Contains("transition", failure.Message);
        var result = Fcpx.ReadString(text, Drop, out var dropped);
        Assert.IsType<Timeline>(result);
        var entry = Assert.Single(dropped);
        Assert.Equal("transition", entry.Name);
        Assert.Equal(1, entry.Count);
        Assert.EndsWith("/spine/transition", entry.FirstPath);
    }

    [Fact]
    public void As_timeline_returns_the_only_timeline_or_refuses()
    {
        var single = Fcpx.ReadString(Minimal());
        Assert.Same(single, Fcpx.AsTimeline(single));
        var collection = new SerializableCollection { Name = "c" };
        Assert.Equal("not-one-timeline", Assert.Throws<FcpxParseException>(() => Fcpx.AsTimeline(collection)).Code);
    }

    [Fact]
    public void Write_refuses_roots_it_cannot_write_and_null()
    {
        Assert.Throws<ArgumentNullException>(() => Fcpx.Write(null!));
        Assert.Equal("unsupported-input", Assert.Throws<FcpxUnsupportedException>(() => Fcpx.Write(MakeClip("c", "file:///a.mov", 0, 24))).Code);
    }

    [Fact]
    public void Write_file_writes_utf8_without_a_byte_order_mark()
    {
        var path = Path.Combine(Path.GetTempPath(), "fcpx-out-" + Guid.NewGuid().ToString("N") + ".fcpxml");
        try
        {
            Fcpx.WriteFile(MakeTimeline("t", MakeClip("c", "file:///a.mov", 0, 24)), path);
            var bytes = File.ReadAllBytes(path);
            Assert.Equal((byte)'<', bytes[0]);
            Assert.IsType<Timeline>(Fcpx.ReadFile(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void An_unnamed_container_with_several_timelines_gets_the_configured_event_name()
    {
        var collection = new SerializableCollection();
        collection.Children.Add(MakeTimeline("one", MakeClip("a", "file:///a.mov", 0, 24)));
        collection.Children.Add(MakeTimeline("two", MakeClip("b", "file:///b.mov", 0, 24)));
        Assert.Contains("<event name=\"Day\">", Fcpx.Write(collection, new FcpxWriteOptions { DefaultEventName = "Day" }));
    }
}
