using System.Diagnostics;
using System.Text;
using Xunit;

namespace OtioSharp.Tests;

public sealed class UnixFactAttribute : FactAttribute
{
    public UnixFactAttribute()
    {
        if (!(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()))
        {
            Skip = "Named pipes are created with mkfifo, which exists only on Unix.";
        }
    }
}

public unsafe class ReadLimitTests
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);

    private static string Wrap(string metadataValue, string children = "") =>
        "{\"OTIO_SCHEMA\":\"SerializableCollection.1\",\"metadata\":{\"a\":" + metadataValue + "},\"children\":[" + children + "]}";

    private static string NestedStacks(int levels)
    {
        var text = "{\"OTIO_SCHEMA\":\"Stack.1\",\"children\":[]}";
        for (var level = 1; level < levels; level++)
        {
            text = "{\"OTIO_SCHEMA\":\"Stack.1\",\"children\":[" + text + "]}";
        }

        return text;
    }

    private static string Repeat(string unit, long count)
    {
        var builder = new StringBuilder((int)(unit.Length * count + count));
        for (long index = 0; index < count; index++)
        {
            builder.Append(index == 0 ? "" : ",").Append(unit);
        }

        return builder.ToString();
    }

    private static OtioException Refused(Func<OtioObject> read, int code)
    {
        var clock = Stopwatch.StartNew();
        var error = Assert.Throws<OtioException>(read);
        Assert.Equal(code, error.Code);
        Assert.True(clock.Elapsed < Budget, $"The refusal took {clock.Elapsed}.");
        return error;
    }

    [Fact]
    public void Defaults_are_the_documented_limits_and_cannot_be_changed_in_place()
    {
        var options = OtioReadOptions.Default;

        Assert.Equal(200_000, options.MaxObjects);
        Assert.Equal(3_000_000, options.MaxValues);
        Assert.Equal(33_554_432, options.MaxWork);
        Assert.Equal(64, options.MaxObjectDepth);
        var stricter = options with { MaxObjects = 5 };
        Assert.Equal(5, stricter.MaxObjects);
        Assert.Equal(200_000, OtioReadOptions.Default.MaxObjects);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Counting_limits_below_one_are_rejected(long value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OtioReadOptions { MaxObjects = value });
        Assert.Throws<ArgumentOutOfRangeException>(() => new OtioReadOptions { MaxValues = value });
        Assert.Throws<ArgumentOutOfRangeException>(() => new OtioReadOptions { MaxWork = value });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65)]
    public void Object_depth_outside_its_range_is_rejected(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OtioReadOptions { MaxObjectDepth = value });
    }

    [Fact]
    public void One_more_object_than_the_default_limit_is_refused_quickly()
    {
        var json = Wrap("null", Repeat("{\"OTIO_SCHEMA\":\"A.1\"}", OtioReadOptions.DefaultMaxObjects + 1));

        Refused(() => OtioObject.ReadString(json), OtioReadOptions.TooManyObjectsCode);
    }

    [Fact]
    public void The_default_object_limit_still_reads_a_document_at_the_limit()
    {
        var json = Wrap("null", Repeat("{\"OTIO_SCHEMA\":\"A.1\"}", OtioReadOptions.DefaultMaxObjects - 1));

        using var read = OtioObject.ReadString(json);

        Assert.NotNull(read);
    }

    [Fact]
    public void Objects_nested_past_the_default_depth_are_refused_even_when_json_depth_is_fine()
    {
        var json = NestedStacks(OtioReadOptions.DefaultMaxObjectDepth + 1);

        Refused(() => OtioObject.ReadString(json), OtioReadOptions.ObjectsTooDeepCode);
        using var accepted = OtioObject.ReadString(NestedStacks(OtioReadOptions.DefaultMaxObjectDepth));
        Assert.NotNull(accepted);
    }

    [Fact]
    public void Object_depth_counts_only_otio_objects_not_plain_json_nesting()
    {
        var json = Wrap(new string('[', 200) + new string(']', 200));

        using var read = OtioObject.ReadString(json);

        Assert.NotNull(read);
    }

    [Fact]
    public void A_lowered_object_depth_refuses_shallower_documents()
    {
        var options = new OtioReadOptions { MaxObjectDepth = 10 };

        Refused(() => OtioObject.ReadString(NestedStacks(11), options), OtioReadOptions.ObjectsTooDeepCode);
        using var read = OtioObject.ReadString(NestedStacks(10), options);

        Assert.NotNull(read);
    }

    [Fact]
    public void Millions_of_empty_containers_are_refused_by_the_value_limit()
    {
        var json = Wrap("[" + Repeat("{}", OtioReadOptions.DefaultMaxValues) + "]");

        Refused(() => OtioObject.ReadString(json), OtioReadOptions.TooManyValuesCode);
    }

    [Fact]
    public void Deeply_nested_values_are_refused_by_the_work_limit_before_the_native_parse()
    {
        var unit = string.Concat(Enumerable.Repeat("{\"a\":", 240)) + "0" + new string('}', 240);
        var json = Wrap("[" + Repeat(unit, 1300) + "]");

        Refused(() => OtioObject.ReadString(json), OtioReadOptions.TooMuchWorkCode);
    }

    [Fact]
    public void An_escaped_schema_key_still_counts_as_an_object()
    {
        var json = Wrap("null", "{\"OTIO\\u005fSCHEMA\":\"A.1\"},{\"OTIO_SCH\\u0045MA\":\"A.1\"}");
        var options = new OtioReadOptions { MaxObjects = 2 };

        Refused(() => OtioObject.ReadString(json, options), OtioReadOptions.TooManyObjectsCode);
    }

    [Fact]
    public void Schema_text_in_strings_and_values_is_not_counted()
    {
        var json = Wrap("{\"OTIO_SCHEMA_NOT\":\"OTIO_SCHEMA\",\"list\":[\"OTIO_SCHEMA\"]}");
        var options = new OtioReadOptions { MaxObjects = 1 };

        using var read = OtioObject.ReadString(json, options);

        Assert.NotNull(read);
    }

    [Fact]
    public void The_limits_apply_to_streams_and_files()
    {
        var json = NestedStacks(OtioReadOptions.DefaultMaxObjectDepth + 1);
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".otio");
        File.WriteAllText(path, json);
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

            Refused(() => OtioObject.ReadStream(stream), OtioReadOptions.ObjectsTooDeepCode);
            Refused(() => OtioObject.ReadFile(path), OtioReadOptions.ObjectsTooDeepCode);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Metadata_json_set_natively_is_bounded_by_the_default_limits()
    {
        using var clip = new Clip();
        using var pin = clip.Pin();
        var json = "{\"a\":[" + Repeat("[]", OtioReadOptions.DefaultMaxValues) + "]}";
        NativeError error = default;

        var status = NativeMethods.SetDictJson(pin.Handle, "metadata", json, &error);

        Assert.Equal(OtioReadOptions.TooManyValuesCode, status);
        Assert.Equal(OtioReadOptions.TooManyValuesCode, error.Code);
    }

    [Fact]
    public void Native_limits_that_are_out_of_range_are_an_invalid_argument()
    {
        NativeReadLimits limits = default;
        NativeError error = default;

        IntPtr handle;
        fixed (byte* document = "{}\0"u8)
        {
            handle = NativeMethods.ReadStringLimited(document, &limits, &error);
        }

        Assert.Equal(IntPtr.Zero, handle);
        Assert.Equal(1, error.Code);
    }

    [Fact]
    public void A_directory_is_not_a_regular_file_for_the_native_reader()
    {
        NativeError error = default;

        var handle = NativeMethods.ReadFile(Path.GetTempPath(), &error);

        Assert.Equal(IntPtr.Zero, handle);
        Assert.Equal(OtioReadOptions.NotRegularFileCode, error.Code);
    }

    [UnixFact]
    public void A_fifo_is_refused_instead_of_blocking_the_native_reader()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".fifo");
        using (var make = Process.Start("mkfifo", path))
        {
            make!.WaitForExit();
            Assert.Equal(0, make.ExitCode);
        }

        try
        {
            NativeError error = default;
            var clock = Stopwatch.StartNew();

            var handle = NativeMethods.ReadFile(path, &error);

            Assert.Equal(IntPtr.Zero, handle);
            Assert.Equal(OtioReadOptions.NotRegularFileCode, error.Code);
            Assert.True(clock.Elapsed < Budget);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Downgrading_with_a_schema_that_is_not_registered_is_ignored_and_does_not_crash()
    {
        using var clip = OtioObject.ReadString("{\"OTIO_SCHEMA\":\"Clip.1\",\"metadata\":{\"x\":{\"OTIO_SCHEMA\":\"Foo.5\"}}}");

        var json = clip.ToJson(new Dictionary<string, int> { ["Foo"] = 1 });

        Assert.Contains("Foo.5", json);
    }

    [Fact]
    public void An_upstream_style_version_manifest_is_accepted()
    {
        using var clip = new Clip { Name = "c" };
        var manifest = new Dictionary<string, int>
        {
            ["Adapter"] = 1,
            ["HookScript"] = 1,
            ["MediaLinker"] = 1,
            ["PluginManifest"] = 1,
            ["SchemaDef"] = 1,
            ["Test"] = 1,
            ["Clip"] = 1,
        };

        Assert.Contains("Clip.1", clip.ToJson(manifest));
    }

    [Theory]
    [InlineData("{\"OTIO_SCHEMA\":\"Stack.1\",\"OTIO_REF_ID\":\"a\",\"children\":[{\"OTIO_SCHEMA\":\"SerializableObjectRef.1\",\"id\":\"a\"}]}")]
    [InlineData("{\"OTIO_SCHEMA\":\"Stack.1\",\"OTIO\\u005fREF\\u005fID\":\"a\",\"children\":[]}")]
    [InlineData("{\"OTIO_SCHEMA\":\"SerializableCollection.1\",\"metadata\":{\"OTIO_REF_ID\":\"a\"},\"children\":[]}")]
    public void Object_references_are_refused_at_every_depth(string json)
    {
        Refused(() => OtioObject.ReadString(json), OtioReadOptions.ObjectReferencesCode);
    }

    [Fact]
    public void A_shared_child_nested_many_times_through_the_api_is_refused_not_expanded()
    {
        var current = new SerializableCollection();
        var levels = new List<SerializableCollection> { current };
        for (var level = 0; level < 30; level++)
        {
            var parent = new SerializableCollection();
            parent.Children.Add(current);
            parent.Children.Add(current);
            levels.Add(parent);
            current = parent;
        }

        var clock = Stopwatch.StartNew();
        Assert.Equal(OtioReadOptions.TooManyObjectsCode, Assert.Throws<OtioException>(() => current.ToJson()).Code);
        Assert.Equal(OtioReadOptions.TooManyObjectsCode, Assert.Throws<OtioException>(() => current.Clone()).Code);
        Assert.False(current.IsEquivalentTo(levels[^2]));
        Assert.True(clock.Elapsed < Budget);
        foreach (var level in levels)
        {
            level.Dispose();
        }
    }

    [Fact]
    public void Bytes_in_deep_strings_are_charged_to_the_work_limit()
    {
        var json = Wrap(new string('[', 100) + "\"" + new string('x', 40_000_000) + "\"" + new string(']', 100));

        Refused(() => OtioObject.ReadString(json), OtioReadOptions.TooMuchWorkCode);
    }

    [Fact]
    public void A_realistic_fifty_thousand_clip_track_reads_at_default_options()
    {
        var time = "{\"OTIO_SCHEMA\":\"TimeRange.1\",\"duration\":{\"OTIO_SCHEMA\":\"RationalTime.1\",\"rate\":24.0,\"value\":10.0},\"start_time\":{\"OTIO_SCHEMA\":\"RationalTime.1\",\"rate\":24.0,\"value\":0.0}}";
        var clip = "{\"OTIO_SCHEMA\":\"Clip.2\",\"name\":\"clip\",\"source_range\":" + time + ",\"metadata\":{},\"effects\":[],\"markers\":[],\"enabled\":true,"
            + "\"media_references\":{\"DEFAULT_MEDIA\":{\"OTIO_SCHEMA\":\"ExternalReference.1\",\"name\":\"\",\"available_range\":" + time
            + ",\"available_image_bounds\":null,\"target_url\":\"file:///media/c.mov\",\"metadata\":{}}},\"active_media_reference_key\":\"DEFAULT_MEDIA\"}";
        var json = "{\"OTIO_SCHEMA\":\"Track.1\",\"kind\":\"Video\",\"name\":\"v\",\"metadata\":{},\"enabled\":true,\"source_range\":null,\"effects\":[],\"markers\":[],\"children\":[" + Repeat(clip, 50_000) + "]}";
        var clock = Stopwatch.StartNew();

        using var read = OtioObject.ReadString(json);

        Assert.NotNull(read);
        Assert.True(clock.Elapsed < Budget);
    }

    [Theory]
    [InlineData("RationalTime.99")]
    [InlineData("RationalTime.1x")]
    [InlineData("RationalTime")]
    [InlineData("Color.anything")]
    [InlineData("TimeRange.2")]
    [InlineData("RationalTime\\u002e99")]
    [InlineData("RationalTime.1\\u0000")]
    public void Near_miss_value_schemas_count_as_objects(string schema)
    {
        var json = Wrap("null", "{\"OTIO_SCHEMA\":\"" + schema + "\"}");

        Refused(() => OtioObject.ReadString(json, new OtioReadOptions { MaxObjects = 1 }), OtioReadOptions.TooManyObjectsCode);
    }

    [Fact]
    public void A_long_schema_that_starts_with_a_value_schema_counts_as_an_object()
    {
        var json = Wrap("null", "{\"OTIO_SCHEMA\":\"RationalTime.1" + new string('x', 10_000) + "\"}");

        Refused(() => OtioObject.ReadString(json, new OtioReadOptions { MaxObjects = 1 }), OtioReadOptions.TooManyObjectsCode);
    }

    [Theory]
    [InlineData("RationalTime.1")]
    [InlineData("TimeRange.1")]
    [InlineData("TimeTransform.1")]
    [InlineData("Color.1")]
    [InlineData("V2d.1")]
    [InlineData("Box2d.1")]
    [InlineData("RationalTime\\u002e1")]
    public void Exact_value_schemas_are_not_counted(string schema)
    {
        var scan = "{\"OTIO_SCHEMA\":\"" + schema + "\",\"a\":0}";
        var json = Wrap("[" + scan + "," + scan + "]");

        var error = Assert.Throws<OtioException>(() => OtioObject.ReadString(json, new OtioReadOptions { MaxObjects = 1 }));

        Assert.NotEqual(OtioReadOptions.TooManyObjectsCode, error.Code);
    }

    [Fact]
    public void A_key_longer_than_the_schema_key_is_not_mistaken_for_it()
    {
        var json = Wrap("{\"OTIO_SCHEMA_LONGER_THAN_SIXTEEN\":1,\"OTIO_REF_ID_LONGER_THAN_SIXTEEN\":1}");

        using var read = OtioObject.ReadString(json, new OtioReadOptions { MaxObjects = 1 });

        Assert.NotNull(read);
    }

    [Fact]
    public void A_nonzero_reserved_field_is_an_invalid_argument()
    {
        NativeReadLimits limits = new OtioReadOptions().ToNativeLimits();
        limits.Reserved = 1;
        NativeError error = default;

        IntPtr handle;
        fixed (byte* document = "{}\0"u8)
        {
            handle = NativeMethods.ReadStringLimited(document, &limits, &error);
        }

        Assert.Equal(IntPtr.Zero, handle);
        Assert.Equal(1, error.Code);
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

    [Fact]
    public void Writing_and_cloning_a_tree_nested_past_the_cap_is_refused()
    {
        using var deep = Chain(OtioReadOptions.MaxSupportedObjectDepth + 1);

        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => deep.ToJson()).Code);
        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => deep.Clone()).Code);
        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => deep.ToJson(new Dictionary<string, int> { ["Stack"] = 1 })).Code);
        Assert.False(deep.IsEquivalentTo(deep));
    }

    [Fact]
    public void Every_operation_works_at_the_cap_on_a_default_stack()
    {
        using var deep = Chain(OtioReadOptions.MaxSupportedObjectDepth);

        var json = deep.ToJson(0);
        using var copy = deep.Clone();
        using var parsed = OtioObject.ReadString(json);
        Assert.True(deep.IsEquivalentTo(copy));
        Assert.True(parsed.IsEquivalentTo(deep));
        Assert.NotEmpty(deep.ToJson(new Dictionary<string, int> { ["Stack"] = 1 }));
        Assert.Empty(((Stack)deep).FindClips());
    }

    [Fact]
    public void A_shared_child_tree_is_refused_by_the_cost_budget_before_it_expands()
    {
        var levels = new List<SerializableCollection> { new() };
        for (var level = 0; level < 21; level++)
        {
            var parent = new SerializableCollection();
            parent.Children.Add(levels[^1]);
            parent.Children.Add(levels[^1]);
            levels.Add(parent);
        }

        var clock = Stopwatch.StartNew();
        Assert.Equal(OtioReadOptions.TooManyObjectsCode, Assert.Throws<OtioException>(() => levels[^1].ToJson()).Code);
        Assert.Equal(OtioReadOptions.TooManyObjectsCode, Assert.Throws<OtioException>(() => levels[^1].Clone()).Code);
        Assert.False(levels[^1].IsEquivalentTo(levels[^2]));
        Assert.True(clock.Elapsed < Budget);
        foreach (var level in levels)
        {
            level.Dispose();
        }
    }

    [Fact]
    public void Value_schemas_with_another_version_count_as_objects_at_default_options()
    {
        var json = Wrap("null", Repeat("{\"OTIO_SCHEMA\":\"V2d.2\"}", OtioReadOptions.DefaultMaxObjects + 1));

        Refused(() => OtioObject.ReadString(json), OtioReadOptions.TooManyObjectsCode);
    }

    [Fact]
    public void A_tree_deeper_than_the_cap_needs_a_larger_stack_to_be_built_but_is_still_refused()
    {
        var code = 0;
        var worker = new Thread(
            () =>
            {
                using var deep = Chain(OtioReadOptions.MaxSupportedObjectDepth * 8);
                code = Assert.Throws<OtioException>(() => deep.ToJson()).Code;
            },
            64 * 1024 * 1024);
        worker.Start();
        worker.Join();

        Assert.Equal(OtioReadOptions.NestingTooDeepCode, code);
    }
}

public class NativeLibraryResolverTests
{
    [Fact]
    public void A_miss_throws_and_lists_every_searched_location_instead_of_using_the_os_search()
    {
        var searched = new[] { Path.Combine(Path.GetTempPath(), "nowhere-a", "libotiosharp_native.so"), Path.Combine(Path.GetTempPath(), "nowhere-b", "libotiosharp_native.so") };

        var error = Assert.Throws<DllNotFoundException>(() => NativeLibraryResolver.LoadFrom(searched, "linux-x64"));

        Assert.Contains(searched[0], error.Message);
        Assert.Contains(searched[1], error.Message);
        Assert.Contains("never used", error.Message);
        Assert.Contains("OTIOSHARP_NATIVE_DIR", error.Message);
    }

    [Theory]
    [InlineData("win-arm64")]
    [InlineData("win-x86")]
    [InlineData("osx-x64")]
    public void Platforms_without_a_native_package_are_called_unsupported(string runtimeIdentifier)
    {
        var message = NativeLibraryResolver.MissingMessage(["/somewhere/lib"], runtimeIdentifier);

        Assert.Contains("not supported", message);
        Assert.Contains(runtimeIdentifier, message);
        Assert.Contains("build native/otio_c", message);
    }

    [Fact]
    public void A_supported_platform_is_told_to_restore_the_package()
    {
        var message = NativeLibraryResolver.MissingMessage(["/somewhere/lib"], "linux-x64");

        Assert.DoesNotContain("not supported", message);
        Assert.Contains("OtioSharp.Native package", message);
    }
}
