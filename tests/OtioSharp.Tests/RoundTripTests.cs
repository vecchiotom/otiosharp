using Xunit;

namespace OtioSharp.Tests;

public class RoundTripTests
{
    public static IEnumerable<object[]> Samples() => TestPaths.AllSamples();

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_round_trips_through_write_and_read(string file)
    {
        // Given a sample file
        using var original = OtioObject.ReadFile(TestPaths.Sample(file));

        // When written and read back
        var json = original.ToJson();
        using var reread = OtioObject.ReadString(json);

        // Then both are equivalent and stable
        Assert.Equal(json, reread.ToJson());
        if (file == "big_int.otio")
        {
            RemoveNaN(original);
            RemoveNaN(reread);
        }

        Assert.True(original.IsEquivalentTo(reread));
    }

    private static void RemoveNaN(OtioObject root)
    {
        foreach (var clip in ((Timeline)root).FindClips())
        {
            if (clip.Metadata.TryGetValue("float", out var floats) && floats is Dictionary<string, object?> numbers)
            {
                numbers.Remove("floatnan");
                clip.Metadata["float"] = numbers;
            }
        }
    }

    [Fact]
    public void Samples_were_found()
    {
        Assert.True(TestPaths.AllSamples().Count() >= 10);
    }
}
