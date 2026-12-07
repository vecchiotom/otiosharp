using System.Text;
using Xunit;

namespace OtioSharp.Tests;

public unsafe class ShimTests
{
    private const int InvalidArgument = 1;

    [Fact]
    public void Malformed_json_raises_a_core_error()
    {
        var error = Assert.Throws<OtioException>(() => OtioObject.ReadString("{ not json"));

        Assert.True(error.Code >= 1000);
        Assert.False(string.IsNullOrEmpty(error.Message));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"no_schema\": 1}")]
    public void Non_otio_documents_are_not_returned_as_objects(string json)
    {
        try
        {
            using var parsed = OtioObject.ReadString(json);
            Assert.IsNotType<Timeline>(parsed);
        }
        catch (OtioException)
        {
        }
    }

    [Fact]
    public void Missing_file_message_names_the_file()
    {
        var error = Assert.Throws<OtioException>(() => OtioObject.ReadFile("/definitely/missing/file.otio"));

        Assert.Contains("/definitely/missing/file.otio", error.Message);
    }

    [Fact]
    public void Null_arguments_return_the_invalid_argument_code()
    {
        NativeError error = default;

        Assert.Equal(IntPtr.Zero, NativeMethods.ReadFile(null!, &error));
        Assert.Equal(InvalidArgument, error.Code);
        error = default;
        Assert.Equal(IntPtr.Zero, NativeMethods.ReadString(null!, &error));
        Assert.Equal(InvalidArgument, error.Code);
        error = default;
        Assert.Equal(IntPtr.Zero, NativeMethods.WriteString(IntPtr.Zero, 4, &error));
        Assert.Equal(InvalidArgument, error.Code);
        error = default;
        Assert.Equal(IntPtr.Zero, NativeMethods.GetString(IntPtr.Zero, "name", &error));
        Assert.Equal(InvalidArgument, error.Code);
        error = default;
        Assert.Equal(IntPtr.Zero, NativeMethods.Create(null!, &error));
        Assert.Equal(InvalidArgument, error.Code);
        Assert.Equal(IntPtr.Zero, NativeMethods.Retain(IntPtr.Zero));
        NativeMethods.Release(IntPtr.Zero);
        NativeMethods.StringFree(IntPtr.Zero);
    }

    [Fact]
    public void Unsupported_keys_return_their_own_code()
    {
        using var clip = new Clip();

        var error = Assert.Throws<OtioException>(() => clip.GetString("kind"));

        Assert.Equal(4, error.Code);
    }

    [Fact]
    public void Long_non_ascii_error_messages_are_truncated_on_a_character_boundary()
    {
        var path = "/missing/" + new string('é', 400);

        var error = Assert.Throws<OtioException>(() => OtioObject.ReadFile(path));

        Assert.DoesNotContain('�', error.Message);
        Assert.True(Encoding.UTF8.GetByteCount(error.Message) <= NativeError.MessageCapacity - 1);
        Assert.True(Encoding.UTF8.GetByteCount(error.Message) >= NativeError.MessageCapacity - 4);
    }

    [Fact]
    public void Non_ascii_paths_can_be_read()
    {
        var directory = Directory.CreateTempSubdirectory("otio-日本-");
        try
        {
            var target = Path.Combine(directory.FullName, "tëst-テスト.otio");
            File.Copy(TestPaths.Sample("simple_cut.otio"), target);

            using var root = OtioObject.ReadFile(target);

            Assert.Equal("Figure 1 - Simple Cut List", Assert.IsType<Timeline>(root).Name);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void Indent_is_clamped_to_the_supported_range()
    {
        using var clip = new Clip { Name = "c" };

        var wide = clip.ToJson(1000);
        var capped = clip.ToJson(OtioObject.MaxIndent);
        var negative = clip.ToJson(-5);
        var compact = clip.ToJson(0);

        Assert.Equal(capped, wide);
        Assert.Equal(compact, negative);
        Assert.True(wide.Length > compact.Length);
    }

    [Fact]
    public void Use_after_dispose_throws_object_disposed()
    {
        var clip = new Clip { Name = "c" };
        clip.Dispose();

        Assert.True(clip.IsClosed);
        Assert.Throws<ObjectDisposedException>(() => clip.ToJson());
        Assert.Throws<ObjectDisposedException>(() => clip.Name);
        clip.Dispose();
    }

    [Fact]
    public void Children_outlive_a_disposed_parent()
    {
        var timeline = (Timeline)OtioObject.ReadFile(TestPaths.Sample("simple_cut.otio"));
        var track = (Track)timeline.Tracks.Children[0];
        var clip = (Clip)track.Children[0];
        timeline.Dispose();

        Assert.Equal("Clip-001", clip.Name);
        Assert.Equal("Track-001", track.Name);
        clip.Dispose();
        track.Dispose();
    }

    [Fact]
    public void Retain_and_release_balance_the_native_reference_count()
    {
        NativeError error = default;
        var handle = NativeMethods.ReadFile(TestPaths.Sample("simple_cut.otio"), &error);
        Assert.NotEqual(IntPtr.Zero, handle);

        var retained = NativeMethods.Retain(handle);
        Assert.Equal(handle, retained);
        NativeMethods.Release(handle);
        var stillAlive = NativeMethods.WriteString(retained, 4, &error);
        Assert.NotEqual(IntPtr.Zero, stillAlive);
        NativeMethods.StringFree(stillAlive);
        NativeMethods.Release(retained);
    }

    [Fact]
    public void A_wrapper_keeps_the_object_alive_after_its_sibling_wrapper_is_disposed()
    {
        using var clip = new Clip { Name = "shared" };
        using var track = new Track();
        track.Children.Add(clip);
        var fromTrack = (Clip)track.Children[0];

        fromTrack.Dispose();

        Assert.Equal("shared", clip.Name);
        Assert.Equal("shared", ((Clip)track.Children[0]).Name);
    }
}
