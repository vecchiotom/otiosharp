using System.Text.RegularExpressions;
using Xunit;

namespace OtioSharp.Tests;

public partial class RoundTripTests
{
    public static IEnumerable<object[]> Samples() => TestPaths.AllSamples();

    [GeneratedRegex("\"media_reference\"\\s*:\\s*null")]
    private static partial Regex NullMediaReference();

    private static int ClipsWithoutMediaReference(System.Text.Json.JsonElement element)
    {
        var count = 0;
        if (element.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            var isClip = element.TryGetProperty("OTIO_SCHEMA", out var schema) && (schema.GetString() ?? string.Empty).StartsWith("Clip.", StringComparison.Ordinal);
            if (isClip && !element.TryGetProperty("media_reference", out _) && !element.TryGetProperty("media_references", out _))
            {
                count++;
            }

            foreach (var property in element.EnumerateObject())
            {
                count += ClipsWithoutMediaReference(property.Value);
            }
        }
        else if (element.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            count += element.EnumerateArray().Sum(ClipsWithoutMediaReference);
        }

        return count;
    }

    [GeneratedRegex("\"OTIO_SCHEMA\"\\s*:\\s*\"([A-Za-z]+)\\.\\d+\"")]
    private static partial Regex SchemaPattern();

    private static Dictionary<string, int> SchemaCounts(string json) =>
        SchemaPattern().Matches(json)
            .Select(match => match.Groups[1].Value)
            .GroupBy(family => family == "Sequence" ? "Track" : family)
            .ToDictionary(group => group.Key, group => group.Count());

    private static IEnumerable<string> ClipNamesInSource(System.Text.Json.JsonElement element)
    {
        if (element.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            var isClip = element.TryGetProperty("OTIO_SCHEMA", out var schema) && (schema.GetString() ?? string.Empty).StartsWith("Clip.", StringComparison.Ordinal);
            if (isClip)
            {
                yield return element.GetProperty("name").GetString() ?? string.Empty;
            }

            foreach (var property in element.EnumerateObject())
            {
                foreach (var name in ClipNamesInSource(property.Value))
                {
                    yield return name;
                }
            }
        }
        else if (element.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                foreach (var name in ClipNamesInSource(item))
                {
                    yield return name;
                }
            }
        }
    }

    private static IEnumerable<string> ClipNamesInModel(OtioObject root) => root switch
    {
        Timeline timeline => timeline.EachClip().Select(clip => clip.Name),
        Composition composition => composition.EachClip().Select(clip => clip.Name),
        SerializableCollection collection => collection.EachClip().Select(clip => clip.Name),
        Clip clip => new[] { clip.Name },
        _ => Array.Empty<string>(),
    };

    private static string SourceTextWithoutNonFiniteNumbers(string path) =>
        Regex.Replace(File.ReadAllText(path), @"(?<=[:\[,]\s*)(-?Infinity|-?Inf|NaN)(?=\s*[,}\]])", "0");

    private static void RemoveNaN(OtioObject root)
    {
        foreach (var clip in ((Timeline)root).EachClip())
        {
            if (clip.Metadata.TryGetValue("float", out var floats) && floats is Dictionary<string, object?> numbers)
            {
                numbers.Remove("floatnan");
                clip.Metadata["float"] = numbers;
            }
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_round_trips_through_write_and_read(string file)
    {
        // Given a sample file
        using var original = OtioObject.ReadFile(TestPaths.Sample(file));

        // When written and read back
        var json = original.ToJson();
        using var reread = OtioObject.ReadString(json);

        // Then the output is stable and equivalent
        Assert.Equal(json, reread.ToJson());
        if (file == "big_int.otio")
        {
            RemoveNaN(original);
            RemoveNaN(reread);
        }

        Assert.True(original.IsEquivalentTo(reread));
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Sample_content_survives_against_the_source_file(string file)
    {
        // Given the source text and the model read from it
        var path = TestPaths.Sample(file);
        using var source = System.Text.Json.JsonDocument.Parse(SourceTextWithoutNonFiniteNumbers(path));
        using var root = OtioObject.ReadFile(path);

        // When the model is written
        var json = root.ToJson();

        // Then every schema family appears as often as in the source, and the clips keep their names and order
        var sourceText = File.ReadAllText(path);
        var expected = SchemaCounts(sourceText);
        var nullReferences = NullMediaReference().Matches(sourceText).Count;
        if (nullReferences > 0)
        {
            expected["MissingReference"] = expected.GetValueOrDefault("MissingReference") + nullReferences;
        }

        var emptyClips = ClipsWithoutMediaReference(source.RootElement);
        if (emptyClips > 0)
        {
            expected["MissingReference"] = expected.GetValueOrDefault("MissingReference") + emptyClips;
        }

        Assert.Equal(expected.OrderBy(pair => pair.Key), SchemaCounts(json).OrderBy(pair => pair.Key));
        Assert.Equal(ClipNamesInSource(source.RootElement), ClipNamesInModel(root));
    }

    [Fact]
    public void Samples_were_found()
    {
        Assert.True(TestPaths.AllSamples().Count() >= 10);
    }
}
