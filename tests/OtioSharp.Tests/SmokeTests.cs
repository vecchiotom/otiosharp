using Xunit;

namespace OtioSharp.Tests;

public class SmokeTests
{
    private static string SamplePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "native", "OpenTimelineIO", "tests", "sample_data", "simple_cut.otio");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("simple_cut.otio not found; initialize submodules");
    }

    [Fact]
    public void Reports_the_pinned_core_version()
    {
        Assert.Equal("0.18.1", OtioObject.NativeVersion);
    }

    [Fact]
    public void Reads_simple_cut_and_reserializes()
    {
        using var timeline = OtioObject.ReadFile(SamplePath());

        var json = timeline.ToJson();

        Assert.False(string.IsNullOrWhiteSpace(json));
        Assert.Contains("Timeline.1", json);
        using var again = OtioObject.ReadString(json);
        Assert.Equal(json, again.ToJson());
    }

    [Fact]
    public void Missing_file_raises_otio_exception()
    {
        var error = Assert.Throws<OtioException>(() => OtioObject.ReadFile("/does/not/exist.otio"));

        Assert.True(error.Code >= 1000);
    }
}
