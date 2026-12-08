using System.Diagnostics;
using System.Text;
using Xunit;

namespace OtioSharp.Tests;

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
    [InlineData(513)]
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
    public void A_raised_object_depth_accepts_deeper_documents()
    {
        var options = new OtioReadOptions { MaxObjectDepth = 100 };

        using var read = OtioObject.ReadString(NestedStacks(80), options);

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

        var handle = NativeMethods.ReadStringLimited("{}", &limits, &error);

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

    [Fact]
    public void A_fifo_is_refused_instead_of_blocking_the_native_reader()
    {
        if (!(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()))
        {
            return;
        }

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
    public void Downgrading_with_a_schema_that_is_not_registered_is_refused_not_a_crash()
    {
        using var clip = OtioObject.ReadString("{\"OTIO_SCHEMA\":\"Clip.1\",\"metadata\":{\"x\":{\"OTIO_SCHEMA\":\"Foo.5\"}}}");

        var error = Assert.Throws<OtioException>(() => clip.ToJson(new Dictionary<string, int> { ["Foo"] = 1 }));

        Assert.Equal(OtioReadOptions.UnknownSchemaCode, error.Code);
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
    public void Writing_and_cloning_a_tree_nested_past_the_limit_is_refused()
    {
        using var deep = Chain(600);

        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => deep.ToJson()).Code);
        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => deep.Clone()).Code);
        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => deep.ToJson(new Dictionary<string, int> { ["Stack"] = 1 })).Code);
    }

    [Fact]
    public void A_tree_at_the_write_limit_still_writes_and_clones()
    {
        using var deep = Chain(500);

        Assert.NotEmpty(deep.ToJson(0));
        using var copy = deep.Clone();
        Assert.NotNull(copy);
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
