using Xunit;

namespace OtioSharp.Tests;

public unsafe class FixTests
{
    private static RationalTime Frames(double frames) => new(frames, 24);

    public static IEnumerable<object[]> EdgeOffsets() =>
        new[] { 0.0, 0.25, 0.5, 0.999, 1.0, 1.001, 1.5, 3.0 }.Select(factor => new object[] { factor });

    [Fact]
    public void Rational_time_equality_is_value_based_across_rates()
    {
        Assert.Equal(new RationalTime(1, 24), new RationalTime(2, 48));
        Assert.True(new RationalTime(1, 24) == new RationalTime(2, 48));
        Assert.False(new RationalTime(1, 24) != new RationalTime(2, 48));
        Assert.NotEqual(new RationalTime(1, 24), new RationalTime(1, 25));
        Assert.Equal(new RationalTime(1, 24).GetHashCode(), new RationalTime(2, 48).GetHashCode());
        Assert.Equal(0, new RationalTime(1, 24).CompareTo(new RationalTime(2, 48)));
    }

    [Theory]
    [InlineData(1, 24, 2, 48)]
    [InlineData(1, 24, 1, 25)]
    [InlineData(1001, 30000, 1, 29.97)]
    [InlineData(0, 24, 0, 30)]
    [InlineData(-5, 24, -10, 48)]
    public void Rational_time_equality_matches_opentime(double leftValue, double leftRate, double rightValue, double rightRate)
    {
        var left = new RationalTime(leftValue, leftRate);
        var right = new RationalTime(rightValue, rightRate);

        Assert.Equal(NativeMethods.RtEqual(left, right) != 0, left == right);
        Assert.Equal(NativeMethods.RtEqual(right, left) != 0, right == left);
    }

    [Theory]
    [MemberData(nameof(EdgeOffsets))]
    public void Time_range_equality_uses_the_opentime_tolerance(double factor)
    {
        var baseRange = new TimeRange(new RationalTime(5, 1), new RationalTime(10, 1));
        var shifted = new TimeRange(new RationalTime(5 + (factor * TimeRange.DefaultEpsilonSeconds), 1), new RationalTime(10, 1));
        var widened = new TimeRange(new RationalTime(5, 1), new RationalTime(10 + (factor * TimeRange.DefaultEpsilonSeconds), 1));

        Assert.Equal(NativeMethods.TrEqual(baseRange, shifted) != 0, baseRange == shifted);
        Assert.Equal(NativeMethods.TrEqual(baseRange, widened) != 0, baseRange == widened);
    }

    [Fact]
    public void Time_range_equality_accepts_sub_epsilon_noise_and_rejects_larger_gaps()
    {
        var baseRange = new TimeRange(new RationalTime(5, 1), new RationalTime(10, 1));

        Assert.Equal(baseRange, new TimeRange(new RationalTime(5 + (0.25 * TimeRange.DefaultEpsilonSeconds), 1), new RationalTime(10, 1)));
        Assert.NotEqual(baseRange, new TimeRange(new RationalTime(5 + (3 * TimeRange.DefaultEpsilonSeconds), 1), new RationalTime(10, 1)));
    }

    [Fact]
    public void Time_range_equality_is_tolerant_across_rates()
    {
        Assert.Equal(new TimeRange(Frames(10), Frames(24)), new TimeRange(new RationalTime(20, 48), new RationalTime(48, 48)));
    }

    [Theory]
    [MemberData(nameof(EdgeOffsets))]
    public void Range_relations_match_opentime_near_the_epsilon(double factor)
    {
        var epsilon = TimeRange.DefaultEpsilonSeconds;
        var one = new TimeRange(new RationalTime(0, 1), new RationalTime(1, 1));
        var starts = new[] { 1 - (factor * epsilon), 0 + (factor * epsilon), 0 - (factor * epsilon), 0.999999 };
        foreach (var start in starts)
        {
            foreach (var length in new[] { 1.0, 0.5, 1 + (factor * epsilon) })
            {
                var other = new TimeRange(new RationalTime(start, 1), new RationalTime(length, 1));

                Assert.Equal(NativeMethods.TrIntersects(one, other) != 0, one.Intersects(other));
                Assert.Equal(NativeMethods.TrIntersects(other, one) != 0, other.Intersects(one));
                Assert.Equal(NativeMethods.TrContainsRange(one, other) != 0, one.Contains(other));
                Assert.Equal(NativeMethods.TrContainsRange(other, one) != 0, other.Contains(one));
                Assert.Equal(NativeMethods.TrOverlaps(one, other) != 0, one.Overlaps(other));
                Assert.Equal(NativeMethods.TrOverlaps(other, one) != 0, other.Overlaps(one));
            }
        }
    }

    [Fact]
    public void Ranges_that_touch_within_the_epsilon_do_not_intersect()
    {
        var first = new TimeRange(new RationalTime(0, 1), new RationalTime(1, 1));
        var nearlyTouching = new TimeRange(new RationalTime(0.999999, 1), new RationalTime(1, 1));

        Assert.False(first.Intersects(nearlyTouching));
        Assert.Equal(NativeMethods.TrIntersects(first, nearlyTouching) != 0, first.Intersects(nearlyTouching));
    }

    [Fact]
    public void Drop_frame_timecode_has_the_exact_text()
    {
        Assert.Equal("00:01:00;02", new RationalTime(1800, 29.97).ToTimecode(29.97, DropFrameMode.ForceYes));
        Assert.Equal("00:01:00:00", new RationalTime(1800, 30).ToTimecode(30, DropFrameMode.ForceNo));
    }

    [Fact]
    public void Media_references_can_be_listed_added_switched_and_removed()
    {
        using var clip = new Clip { Name = "multi" };
        using var main = new ExternalReference { TargetUrl = "file:///main.mov" };
        using var proxy = new ExternalReference { TargetUrl = "file:///proxy.mov" };
        clip.MediaReference = main;

        clip.MediaReferences["proxy"] = proxy;

        Assert.Equal(2, clip.MediaReferences.Count);
        Assert.Contains("proxy", clip.MediaReferences.Keys);
        Assert.Equal("file:///proxy.mov", ((ExternalReference)clip.MediaReferences["proxy"]).TargetUrl);
        clip.ActiveMediaReferenceKey = "proxy";
        using var active = clip.MediaReference;
        Assert.Equal("file:///proxy.mov", ((ExternalReference)active!).TargetUrl);
        Assert.Contains("\"proxy\"", clip.ToJson());
        using var reread = (Clip)OtioObject.ReadString(clip.ToJson());
        Assert.Equal("proxy", reread.ActiveMediaReferenceKey);
        Assert.Equal(2, reread.MediaReferences.Count);
        Assert.Throws<OtioException>(() => clip.MediaReferences.Remove("proxy"));
        clip.ActiveMediaReferenceKey = "DEFAULT_MEDIA";
        Assert.True(clip.MediaReferences.Remove("proxy"));
        Assert.False(clip.MediaReferences.Remove("proxy"));
        Assert.Single(clip.MediaReferences);
        Assert.Throws<KeyNotFoundException>(() => clip.MediaReferences["proxy"]);
        Assert.Throws<ArgumentException>(() => clip.MediaReferences.Add("DEFAULT_MEDIA", proxy));
    }

    [Fact]
    public void Setting_an_unknown_active_media_reference_key_throws()
    {
        using var clip = new Clip();

        var error = Assert.Throws<OtioException>(() => clip.ActiveMediaReferenceKey = "missing");

        Assert.True(error.Code >= 1000);
        Assert.Equal("DEFAULT_MEDIA", clip.ActiveMediaReferenceKey);
    }

    [Fact]
    public void Effects_have_an_enabled_flag()
    {
        using var effect = new Effect { EffectName = "blur" };

        Assert.True(effect.Enabled);
        effect.Enabled = false;
        Assert.False(effect.Enabled);
    }

    [Fact]
    public void Inserting_a_container_into_itself_or_a_descendant_is_refused()
    {
        using var stack = new Stack();
        using var track = new Track();
        stack.Children.Add(track);

        Assert.Equal(5, Assert.Throws<OtioException>(() => track.Children.Add(track)).Code);
        Assert.Equal(5, Assert.Throws<OtioException>(() => track.Children.Add(stack)).Code);
        Assert.Equal(5, Assert.Throws<OtioException>(() => stack.Children.Add(stack)).Code);
        Assert.Single(stack.Children);
        Assert.Empty(track.Children);
    }

    [Fact]
    public void Collections_refuse_cycles()
    {
        using var outer = new SerializableCollection();
        using var inner = new SerializableCollection();
        outer.Children.Add(inner);

        Assert.Equal(5, Assert.Throws<OtioException>(() => outer.Children.Add(outer)).Code);
        Assert.Equal(5, Assert.Throws<OtioException>(() => inner.Children.Add(outer)).Code);
        Assert.Empty(inner.Children);
    }

    [Fact]
    public void Integer_setters_are_range_checked()
    {
        using var sequence = new ImageSequenceReference();

        Assert.Equal(6, Assert.Throws<OtioException>(() => sequence.SetInt("start_frame", 1L << 40)).Code);
        Assert.Equal(6, Assert.Throws<OtioException>(() => sequence.SetInt("frame_step", long.MinValue)).Code);
        Assert.Equal(6, Assert.Throws<OtioException>(() => sequence.SetInt("frame_zero_padding", -1)).Code);
        Assert.Equal(6, Assert.Throws<OtioException>(() => sequence.MissingFramePolicy = (MissingFramePolicy)7).Code);
        sequence.StartFrame = int.MaxValue;
        Assert.Equal(int.MaxValue, sequence.StartFrame);
        sequence.MissingFramePolicy = MissingFramePolicy.Black;
        Assert.Equal(MissingFramePolicy.Black, sequence.MissingFramePolicy);
    }

    [Fact]
    public void Deeply_nested_text_is_refused_before_parsing()
    {
        var deep = new string('[', 300) + new string(']', 300);

        var error = Assert.Throws<OtioException>(() => OtioObject.ReadString(deep));

        Assert.Equal(OtioReadOptions.NestingTooDeepCode, error.Code);
    }

    [Fact]
    public void Brackets_inside_strings_do_not_count_as_nesting()
    {
        using var source = new Clip { Name = new string('[', 500) + "\"[[[" };

        using var clip = (Clip)OtioObject.ReadString(source.ToJson());

        Assert.Equal(source.Name, clip.Name);
    }

    [Fact]
    public void Read_limits_are_configurable_per_call()
    {
        var tight = new OtioReadOptions { MaxDepth = 3 };
        var small = new OtioReadOptions { MaxBytes = 10 };

        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => OtioObject.ReadFile(TestPaths.Sample("simple_cut.otio"), tight)).Code);
        Assert.Equal(OtioReadOptions.DocumentTooLargeCode, Assert.Throws<OtioException>(() => OtioObject.ReadFile(TestPaths.Sample("simple_cut.otio"), small)).Code);
        Assert.Equal(OtioReadOptions.DocumentTooLargeCode, Assert.Throws<OtioException>(() => OtioObject.ReadString(new string(' ', 11), small)).Code);
        using var allowed = OtioObject.ReadFile(TestPaths.Sample("simple_cut.otio"), new OtioReadOptions { MaxDepth = 64 });
        Assert.IsType<Timeline>(allowed);
    }

    [Fact]
    public void The_default_limits_are_immutable_and_per_call_options_never_leak()
    {
        Assert.Same(OtioReadOptions.Default, OtioReadOptions.Default);
        Assert.Null(typeof(OtioReadOptions).GetProperty(nameof(OtioReadOptions.Default))!.SetMethod);
        var derived = OtioReadOptions.Default with { MaxDepth = 2 };
        Assert.Equal(256, OtioReadOptions.Default.MaxDepth);
        Assert.Equal(2, derived.MaxDepth);

        var tight = new OtioReadOptions { MaxDepth = 2 };
        var loose = new OtioReadOptions { MaxDepth = 64 };
        Parallel.For(0, 200, index =>
        {
            Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => OtioObject.ReadString("[[[1]]]", tight)).Code);
            Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => OtioObject.ReadString("[[[1]]]", derived)).Code);
            Assert.Throws<OtioException>(() => OtioObject.ReadString("[[[1]]]", loose));
            using var clip = new Clip();
            clip.Metadata["a"] = new Dictionary<string, object?> { ["b"] = new List<object?> { new Dictionary<string, object?> { ["c"] = 1L } } };
        });
    }

    [Fact]
    public void The_library_exposes_no_settable_static_state()
    {
        var offenders = typeof(OtioObject).Assembly.GetExportedTypes()
            .SelectMany(type => type.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            .Where(property => property.SetMethod is { IsPublic: true } setter && !setter.ReturnParameter.GetRequiredCustomModifiers().Any(modifier => modifier.Name == "IsExternalInit"))
            .Select(property => property.DeclaringType!.Name + "." + property.Name);
        Assert.Empty(offenders);
        var fields = typeof(OtioObject).Assembly.GetExportedTypes()
            .SelectMany(type => type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            .Where(field => !field.IsInitOnly && !field.IsLiteral);
        Assert.Empty(fields);
    }

    [Fact]
    public void The_native_parser_refuses_very_deep_text_even_without_the_managed_guard()
    {
        var deep = new string('[', 2000) + new string(']', 2000);
        NativeError error = default;

        var handle = NativeMethods.ReadString(deep, &error);

        Assert.Equal(IntPtr.Zero, handle);
        Assert.Equal(7, error.Code);
    }

    [Fact]
    public void Self_containing_metadata_is_refused()
    {
        using var clip = new Clip();
        var loop = new List<object?>();
        loop.Add(loop);

        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => clip.Metadata["loop"] = loop).Code);
    }

    [Fact]
    public void Concurrent_use_of_independent_objects_is_serialized_safely()
    {
        var json = File.ReadAllText(TestPaths.Sample("simple_cut.otio"));

        Parallel.For(0, 64, _ =>
        {
            using var timeline = (Timeline)OtioObject.ReadString(json);
            using var tracks = timeline.Tracks;
            using var track = (Track)tracks.Children[0];
            using var clip = (Clip)track.Children[0];
            Assert.Equal("Clip-001", clip.Name);
            Assert.NotEmpty(timeline.ToJson());
        });
    }

    [Fact]
    public void Non_finite_and_large_numbers_survive_reading_and_writing()
    {
        using var root = (Timeline)OtioObject.ReadFile(TestPaths.Sample("big_int.otio"));
        using var clip = root.EachClip().Single();

        var ints = (Dictionary<string, object?>)clip.Metadata["int_test"]!;
        var floats = (Dictionary<string, object?>)clip.Metadata["float"]!;

        Assert.Equal(2147483647L, ints["maxint32"]);
        Assert.Equal(-2147483647L, ints["minint32"]);
        Assert.Equal(3450100000L, ints["verybig"]);
        Assert.Equal(-3450100000L, ints["negverybig"]);
        Assert.Equal(-2147483648L, ints["neg_smallest_int64"]);
        Assert.IsType<double>(ints["int128"]);
        Assert.True((double)ints["int128"]! > 1e38);
        Assert.Equal(double.PositiveInfinity, floats["floatinf"]);
        Assert.Equal(double.NegativeInfinity, floats["floatneginf"]);
        Assert.True(double.IsNaN((double)floats["floatnan"]!));
        var written = root.ToJson();
        Assert.Contains("NaN", written);
        Assert.Contains("Infinity", written);
        using var again = (Timeline)OtioObject.ReadString(written);
        using var againClip = again.EachClip().Single();
        Assert.True(double.IsNaN((double)((Dictionary<string, object?>)againClip.Metadata["float"]!)["floatnan"]!));
        Assert.Equal(double.PositiveInfinity, ((Dictionary<string, object?>)againClip.Metadata["float"]!)["floatinf"]);
    }

    [Fact]
    public void Downgrade_refuses_unregistered_schemas_and_rejects_bad_manifests()
    {
        using var clip = new Clip { Name = "c" };

        var unregistered = Assert.Throws<OtioException>(() => clip.ToJson(new Dictionary<string, int> { ["NoSuchSchema"] = 1 }));
        Assert.Equal(OtioReadOptions.UnknownSchemaCode, unregistered.Code);
        Assert.Equal(clip.ToJson(), clip.ToJson(new Dictionary<string, int> { ["Clip"] = 99 }));
        Assert.Contains("Clip.1", clip.ToJson(new Dictionary<string, int> { ["Clip"] = 1 }));
        Assert.Throws<ArgumentNullException>(() => clip.ToJson(null!));
        using var pin = clip.Pin();
        NativeError error = default;
        Assert.Equal(IntPtr.Zero, NativeMethods.WriteStringDowngraded(pin.Handle, 4, "Clip", &error));
        Assert.Equal(1, error.Code);
        error = default;
        Assert.Equal(IntPtr.Zero, NativeMethods.WriteStringDowngraded(pin.Handle, 4, "Clip=abc", &error));
        Assert.Equal(1, error.Code);
    }

    [Fact]
    public void Item_enabled_and_list_edits_work()
    {
        using var track = new Track();
        using var first = new Clip { Name = "a" };
        using var second = new Clip { Name = "b" };
        track.Children.Add(first);
        track.Children.Add(second);

        Assert.Equal(1, track.Children.IndexOf(second));
        Assert.Equal(0, track.Children.IndexOf(first));
        first.Enabled = false;
        Assert.False(((Clip)track.Children[0]).Enabled);
        Assert.True(track.Children.Remove(first));
        Assert.Single(track.Children);
        Assert.Equal(-1, track.Children.IndexOf(first));
        track.Children.Clear();
        Assert.Empty(track.Children);
        var parented = Assert.Throws<OtioException>(() =>
        {
            using var other = new Track();
            other.Children.Add(second);
            using var again = new Track();
            again.Children.Add(second);
        });
        Assert.True(parented.Code >= 1000);
    }

    private sealed class CountingStream : Stream
    {
        internal long BytesServed { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Fill(buffer, (byte)' ', offset, count);
            BytesServed += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static string TempFile(byte[] content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"otio-{Guid.NewGuid():N}.otio");
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public void A_deeply_nested_file_returns_the_named_depth_error_from_managed_and_native_readers()
    {
        var path = TempFile(System.Text.Encoding.UTF8.GetBytes(new string('[', 2000) + new string(']', 2000)));
        try
        {
            Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => OtioObject.ReadFile(path)).Code);
            NativeError error = default;
            Assert.Equal(IntPtr.Zero, NativeMethods.ReadFile(path, &error));
            Assert.Equal(7, error.Code);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_file_over_the_size_limit_returns_the_size_error_from_managed_and_native_readers()
    {
        var path = TempFile(new byte[(64 * 1024 * 1024) + 1]);
        try
        {
            Assert.Equal(OtioReadOptions.DocumentTooLargeCode, Assert.Throws<OtioException>(() => OtioObject.ReadFile(path)).Code);
            NativeError error = default;
            Assert.Equal(IntPtr.Zero, NativeMethods.ReadFile(path, &error));
            Assert.Equal(8, error.Code);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Reading_a_stream_stops_at_the_size_limit()
    {
        using var endless = new CountingStream();

        var error = Assert.Throws<OtioException>(() => OtioObject.ReadStream(endless, new OtioReadOptions { MaxBytes = 100_000 }));

        Assert.Equal(OtioReadOptions.DocumentTooLargeCode, error.Code);
        Assert.InRange(endless.BytesServed, 100_001, 100_001 + 65536);
    }

    [Fact]
    public void A_stream_is_read_once_and_the_checked_content_is_what_gets_parsed()
    {
        var source = File.ReadAllBytes(TestPaths.Sample("simple_cut.otio"));
        using var stream = new MemoryStream(source);

        using var root = OtioObject.ReadStream(stream);

        Assert.Equal(source.Length, stream.Position);
        Assert.Equal("Figure 1 - Simple Cut List", Assert.IsType<Timeline>(root).Name);
    }

    [Fact]
    public void Files_with_invalid_utf8_or_nul_bytes_are_rejected()
    {
        var invalid = TempFile(new byte[] { (byte)'{', 0xFF, (byte)'}' });
        var nul = TempFile(new byte[] { (byte)'{', 0, (byte)'}' });
        try
        {
            Assert.Equal(1005, Assert.Throws<OtioException>(() => OtioObject.ReadFile(invalid)).Code);
            Assert.Equal(1005, Assert.Throws<OtioException>(() => OtioObject.ReadFile(nul)).Code);
        }
        finally
        {
            File.Delete(invalid);
            File.Delete(nul);
        }
    }

    [Fact]
    public void A_directory_or_missing_path_reports_a_native_file_error()
    {
        var directory = Assert.Throws<OtioException>(() => OtioObject.ReadFile(Path.GetTempPath()));
        var missing = Assert.Throws<OtioException>(() => OtioObject.ReadFile(Path.Combine(Path.GetTempPath(), "no-such-file.otio")));

        Assert.Equal(OtioReadOptions.FileOpenFailedCode, directory.Code);
        Assert.Equal(OtioReadOptions.FileOpenFailedCode, missing.Code);
    }

    [Fact]
    public void An_unreadable_file_is_refused_with_the_named_open_error_and_never_read_natively()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = TempFile(File.ReadAllBytes(TestPaths.Sample("simple_cut.otio")));
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.None);
            try
            {
                using var probe = File.OpenRead(path);
                return;
            }
            catch (UnauthorizedAccessException)
            {
            }

            var error = Assert.Throws<OtioException>(() => OtioObject.ReadFile(path));

            Assert.Equal(OtioReadOptions.FileOpenFailedCode, error.Code);
            Assert.StartsWith("FILE_OPEN_FAILED: ", error.Message);
        }
        finally
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(OtioReadOptions.MaxSupportedDepth + 1)]
    public void Invalid_depth_limits_are_refused(int depth)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new OtioReadOptions { MaxDepth = depth });

        Assert.Equal("MaxDepth", error.ParamName);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-5L)]
    [InlineData((long)int.MaxValue + 1)]
    public void Invalid_size_limits_are_refused(long bytes)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new OtioReadOptions { MaxBytes = bytes });

        Assert.Equal("MaxBytes", error.ParamName);
    }

    [Fact]
    public void Boundary_limits_are_accepted()
    {
        Assert.Equal(1, new OtioReadOptions { MaxDepth = 1 }.MaxDepth);
        Assert.Equal(OtioReadOptions.MaxSupportedDepth, new OtioReadOptions { MaxDepth = OtioReadOptions.MaxSupportedDepth }.MaxDepth);
        Assert.Equal(int.MaxValue, new OtioReadOptions { MaxBytes = int.MaxValue }.MaxBytes);
    }
}
