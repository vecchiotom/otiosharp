using Xunit;
using static OtioSharp.Adapters.Cmx3600.Tests.TestSupport;

namespace OtioSharp.Adapters.Cmx3600.Tests;

public class PyCompatTests
{
    [Theory]
    [InlineData(0.0, "0.0")]
    [InlineData(1.0, "1.0")]
    [InlineData(48.0, "48.0")]
    [InlineData(0.1, "0.1")]
    [InlineData(-0.0122, "-0.0122")]
    [InlineData(1.9833333333333334, "1.9833333333333334")]
    [InlineData(0.0001, "0.0001")]
    [InlineData(0.00001, "1e-05")]
    [InlineData(1e16, "1e+16")]
    [InlineData(123456789012345680.0, "1.2345678901234568e+17")]
    [InlineData(1e15, "1000000000000000.0")]
    [InlineData(1.5e-7, "1.5e-07")]
    public void Floats_print_like_python(double value, string expected)
    {
        Assert.Equal(expected, PyCompat.FloatRepr(value));
    }

    [Theory]
    [InlineData("/a/b.c", "/a", "b.c")]
    [InlineData("b.c", "", "b.c")]
    [InlineData("/b.c", "/", "b.c")]
    [InlineData("//b.c", "//", "b.c")]
    [InlineData("/a//b.c", "/a", "b.c")]
    public void Paths_split_like_posix(string path, string head, string tail)
    {
        Assert.Equal((head, tail), PyCompat.SplitPath(path));
    }

    [Theory]
    [InlineData("file.mov", "file")]
    [InlineData("file", "file")]
    [InlineData(".hidden", ".hidden")]
    [InlineData("a.b.c", "a.b")]
    [InlineData("/dir.d/file", "/dir.d/file")]
    [InlineData("..x", "..x")]
    public void Extensions_are_stripped_like_posix(string path, string expected)
    {
        Assert.Equal(expected, PyCompat.StripExtension(path));
    }

    [Fact]
    public void Lines_split_like_python()
    {
        Assert.Equal(new[] { "a", "b", "c", "", "d" }, PyCompat.SplitLines("a\r\nb\rc\n\nd\n"));
        Assert.Empty(PyCompat.SplitLines(string.Empty));
    }

    [Theory]
    [InlineData(5, 3, "005")]
    [InlineData(-5, 3, "-05")]
    [InlineData(1234, 3, "1234")]
    public void Zero_padding_is_sign_aware(int value, int width, string expected)
    {
        Assert.Equal(expected, PyCompat.ZeroPad(value, width));
    }

    [Fact]
    public void Invalid_options_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Cmx3600.ReadString(string.Empty, new Cmx3600ReadOptions { Rate = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Cmx3600.ReadString(string.Empty, new Cmx3600ReadOptions { Rate = double.NaN }));
        Assert.Throws<ArgumentNullException>(() => Cmx3600.ReadString(null!));
        var timeline = MakeTimeline("t", MakeClip("c", "/x.mov", 0, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => Cmx3600.Write(timeline, new Cmx3600WriteOptions { ReelNameLength = -1 }));
    }

    [Fact]
    public void An_empty_edl_reads_as_an_empty_timeline()
    {
        var timeline = Cmx3600.ReadString("TITLE: only a title\n");
        Assert.Equal("only a title", timeline.Name);
        Assert.Empty(timeline.Tracks.Children);
    }

    [Fact]
    public void Drop_frame_timecode_survives_a_round_trip()
    {
        const double Rate = 30000.0 / 1001.0;
        var edl = "001  AX       V     C        01:00:59;28 01:01:00;02 01:00:10;00 01:00:10;02\n";
        var timeline = Read(edl, Rate);
        var clip = ClipAt(timeline, 0, 0);
        Assert.Equal(2, clip.Duration.Value);
        Assert.Equal("01:00:59;28", clip.SourceRange!.Value.StartTime.ToTimecode(Rate));
        Assert.Contains("01:00:59;28 01:01:00;02 01:00:10;00 01:00:10;02", Write(timeline, rate: Rate));
    }
}
