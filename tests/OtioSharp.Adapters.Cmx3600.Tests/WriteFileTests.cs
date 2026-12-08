using System.Runtime.Versioning;
using Xunit;
using static OtioSharp.Adapters.Cmx3600.Tests.TestSupport;

namespace OtioSharp.Adapters.Cmx3600.Tests;

public sealed class UnixFactAttribute : FactAttribute
{
    public UnixFactAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Unix file modes are not available on Windows.";
        }
    }
}

public sealed class UnixTheoryAttribute : TheoryAttribute
{
    public UnixTheoryAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Unix file modes are not available on Windows.";
        }
    }
}

public sealed class WriteFileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("edl-write-").FullName;

    public void Dispose() => Directory.Delete(directory, true);

    private static Timeline Good() => MakeTimeline("title", MakeClip("clip", "/var/tmp/clip.mov", 0, 24));

    private string PathOf(string name) => Path.Combine(directory, name);

    [Fact]
    public void The_direct_write_equals_the_forced_copy_write_for_every_fixture_and_style()
    {
        var tests = Path.GetFullPath(Path.Combine(ParityManifest.Root, ".."));
        var files = Directory.EnumerateFiles(tests, "*.*", SearchOption.AllDirectories)
            .Where(file => (file.EndsWith(".otio", StringComparison.Ordinal) || file.EndsWith(".edl", StringComparison.Ordinal))
                && !file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
        var compared = 0;
        foreach (var file in files)
        {
            Timeline timeline;
            try
            {
                timeline = file.EndsWith(".edl", StringComparison.Ordinal)
                    ? Cmx3600.ReadFile(file, new Cmx3600ReadOptions { Rate = 24, IgnoreTimecodeMismatch = true })
                    : (Timeline)OtioObject.ReadFile(file);
            }
            catch (Exception)
            {
                continue;
            }

            using (timeline)
            {
                var before = timeline.ToJson();
                foreach (var style in Enum.GetValues<Cmx3600Style>())
                {
                    var options = new Cmx3600WriteOptions { Style = style };
                    Assert.Equal(Outcome(timeline, options, true), Outcome(timeline, options, false));
                    Assert.Equal(before, timeline.ToJson());
                    compared++;
                }
            }
        }

        Assert.True(compared > 100);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stack_nested_too_deeply_is_refused_with_the_native_error_as_before(bool inSecondDisabledTrack)
    {
        var timeline = MakeTimeline("deep", MakeClip("clip", "/var/tmp/clip.mov", 0, 24));
        Composable nested = new Stack();
        for (var level = 0; level < 70; level++)
        {
            var outer = new Stack();
            outer.Children.Add(nested);
            nested = outer;
        }

        if (inSecondDisabledTrack)
        {
            var second = new Track { Name = "V2", Kind = "Video", Enabled = false };
            second.Children.Add(nested);
            timeline.Tracks.Children.Add(second);
        }
        else
        {
            ((Track)timeline.Tracks.Children[0]).Children.Add(nested);
        }

        var direct = Assert.Throws<OtioException>(() => Cmx3600.Write(timeline));
        var copied = Assert.Throws<OtioException>(() => Cmx3600.WriteText(timeline, null, true));
        Assert.Equal(copied.Code, direct.Code);
        Assert.Equal(copied.Message, direct.Message);
        Assert.Equal(OtioReadOptions.NestingTooDeepCode, direct.Code);
    }

    private static string Outcome(Timeline timeline, Cmx3600WriteOptions options, bool forceCopy)
    {
        try
        {
            return "ok:" + Cmx3600.WriteText(timeline, options, forceCopy);
        }
        catch (Exception error)
        {
            return error.GetType().Name + ":" + error.Message;
        }
    }

    [Fact]
    public void A_refused_write_leaves_the_destination_untouched_and_no_temporary_file()
    {
        var target = PathOf("out.edl");
        File.WriteAllText(target, "original");
        var bad = Good();
        bad.Name = "a\nb";
        Assert.Throws<EdlNotSupportedException>(() => Cmx3600.WriteFile(bad, target));
        Assert.Equal("original", File.ReadAllText(target));
        Assert.Equal(new[] { target }, Directory.GetFileSystemEntries(directory));
    }

    [Theory]
    [InlineData(Cmx3600Style.Avid)]
    [InlineData(Cmx3600Style.Nucoda)]
    [InlineData(Cmx3600Style.Premiere)]
    public void The_file_holds_the_UTF8_bytes_of_the_returned_text(Cmx3600Style style)
    {
        var target = PathOf("bytes.edl");
        var options = new Cmx3600WriteOptions { Style = style };
        var timeline = MakeTimeline("t\u00edtulo \ud83c\udfac", MakeClip("cl\u00edp", "/var/tmp/cl\u00edp.mov", 0, 24), MakeClip("two", "/var/tmp/two.mov", 24, 48));

        Cmx3600.WriteFile(timeline, target, options);

        Assert.Equal(new System.Text.UTF8Encoding(false).GetBytes(Cmx3600.Write(timeline, options)), File.ReadAllBytes(target));
    }

    [Fact]
    public void A_successful_write_replaces_the_file_and_leaves_no_temporary_file()
    {
        var target = PathOf("out.edl");
        File.WriteAllText(target, "original");
        Cmx3600.WriteFile(Good(), target);
        Assert.StartsWith("TITLE: title", File.ReadAllText(target), StringComparison.Ordinal);
        Assert.Equal(new[] { target }, Directory.GetFileSystemEntries(directory));
    }

    [Fact]
    public void A_failed_move_leaves_no_temporary_file()
    {
        var target = PathOf("out.edl");
        Directory.CreateDirectory(target);
        var error = Record.Exception(() => Cmx3600.WriteFile(Good(), target));
        Assert.True(error is IOException or UnauthorizedAccessException, error?.GetType().Name ?? "no exception");
        Assert.True(Directory.Exists(target));
        Assert.Equal(new[] { target }, Directory.GetFileSystemEntries(directory));
    }

    [UnixFact]
    public void A_symbolic_link_at_the_destination_is_replaced_and_its_target_is_untouched()
    {
        var real = PathOf("real.edl");
        var link = PathOf("link.edl");
        File.WriteAllText(real, "original");
        File.CreateSymbolicLink(link, real);
        Cmx3600.WriteFile(Good(), link);
        Assert.Equal("original", File.ReadAllText(real));
        Assert.Null(new FileInfo(link).LinkTarget);
        Assert.StartsWith("TITLE: title", File.ReadAllText(link), StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(0x9ED, 0x1ED, false)]
    [InlineData(0x1FF, 0x1ED, false)]
    [InlineData(0x9ED, 0x180, true)]
    [InlineData(0x1B6, 0x180, true)]
    [InlineData(0x5ED, 0x1ED, false)]
    [InlineData(0x1B4, 0x1A4, false)]
    [InlineData(0x180, 0x180, false)]
    [UnsupportedOSPlatform("windows")]
    public void The_new_file_takes_a_safe_mode(int sourceMode, int expected, bool throughLink)
    {
        var real = PathOf("real.edl");
        File.WriteAllText(real, "original");
        File.SetUnixFileMode(real, (UnixFileMode)sourceMode);
        var target = real;
        if (throughLink)
        {
            target = PathOf("link.edl");
            File.CreateSymbolicLink(target, real);
        }

        Cmx3600.WriteFile(Good(), target);
        Assert.Equal((UnixFileMode)expected, File.GetUnixFileMode(target));
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void A_missing_destination_gets_owner_only_mode()
    {
        var target = PathOf("new.edl");
        Cmx3600.WriteFile(Good(), target);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(target));
    }

    [Fact]
    public void A_stream_that_lies_about_its_length_is_still_read_correctly()
    {
        var text = Cmx3600.Write(Good());
        using var liar = new LyingLengthStream(System.Text.Encoding.UTF8.GetBytes(text), long.MaxValue / 2);

        var timeline = Cmx3600.ReadStream(liar, new Cmx3600ReadOptions { MaxBytes = 4L * 1024 * 1024 * 1024 });

        Assert.Equal("title", timeline.Name);
    }

    private sealed class LyingLengthStream(byte[] content, long claimed) : MemoryStream(content)
    {
        public override long Length => claimed;
    }
}
