using Xunit;
using static OtioSharp.Adapters.Fcpx.Tests.TestSupport;

namespace OtioSharp.Adapters.Fcpx.Tests;

public class ParityTests
{
    private static readonly Dictionary<string, string> ReadDeviations = new()
    {
        ["read.empty_fcpxml"] = "no-timeline-content",
    };

    private static readonly Dictionary<string, string> ReadErrorCodes = new()
    {
        ["read.error_bad_time"] = "invalid-number",
        ["read.error_frame_duration"] = "invalid-frame-duration",
        ["read.error_marker_completed"] = "invalid-marker-completed",
        ["read.error_missing_asset"] = "missing-resource",
        ["read.error_missing_format"] = "missing-resource",
        ["read.error_no_clip_name"] = "missing-attribute",
        ["read.error_no_sequence"] = "missing-element",
        ["read.error_orphan_video"] = "orphan-element",
        ["read.error_unknown_compound"] = "missing-resource",
        ["read.error_zero_denominator"] = "division-by-zero",
    };

    private static readonly Dictionary<string, string> WriteDeviations = new()
    {
        ["write.rate_23976"] = "unsupported-frame-rate",
        ["write.rate_mix"] = "unsupported-frame-rate",
        ["write.empty_timeline"] = "unsupported-frame-rate",
        ["write.roundtrip_spine_cuts_2997"] = "unsupported-frame-rate",
        ["write.transition"] = "unsupported-transition",
        ["write.time_effect"] = "unsupported-effect",
        ["write.disabled_clip"] = "unsupported-disabled",
        ["write.subtitle_track"] = "unsupported-track-kind",
        ["write.audio_only_timeline"] = "connected-clip-without-parent",
        ["write.connected_beyond_spine"] = "connected-clip-without-parent",
        ["write.generator_reference"] = "unsupported-media-reference",
        ["write.no_source_range"] = "missing-source-range",
    };

    private static readonly Dictionary<string, string> WritePythonErrors = new()
    {
        ["write.audio_only_timeline"] = "AttributeError",
        ["write.connected_beyond_spine"] = "AttributeError",
        ["write.generator_reference"] = "AttributeError",
        ["write.name_with_apostrophe"] = "SyntaxError",
        ["write.no_source_range"] = "AttributeError",
        ["write.rate_mix"] = "ValueError",
    };

    private static readonly HashSet<string> WriteSucceedsWhereUpstreamFails = ["write.name_with_apostrophe"];

    public static IEnumerable<object[]> ReadIds() => ParityManifest.ReadIds();

    public static IEnumerable<object[]> WriteIds() => ParityManifest.WriteIds();

    [Fact]
    public void The_manifest_covers_every_upstream_sample_document()
    {
        var fixtures = Directory.EnumerateFiles(Path.Combine(ParityManifest.Root, "fixtures"), "*.fcpxml").Select(Path.GetFileName).ToHashSet();
        var read = ParityManifest.Cases.Where(c => c.Kind == "read").Select(c => Path.GetFileName(c.Input)).ToHashSet();
        Assert.Empty(fixtures.Except(read));
        Assert.Equal(5, fixtures.Count);
        Assert.True(ParityManifest.Cases.Count(c => c.Kind == "read") >= 30);
        Assert.True(ParityManifest.Cases.Count(c => c.Kind == "write") >= 60);
    }

    [Theory]
    [MemberData(nameof(ReadIds))]
    public void Read_matches_the_python_adapter(string id)
    {
        var parity = ParityManifest.Get(id);
        var options = new FcpxReadOptions
        {
            UnsupportedElements = parity.Unsupported == "drop" ? FcpxUnsupportedElements.Drop : FcpxUnsupportedElements.Refuse,
        };
        var path = ParityManifest.PathOf(parity.Input);

        if (parity.ExpectType == "error")
        {
            var error = Assert.ThrowsAny<FcpxException>(() => Fcpx.ReadFile(path, options));
            Assert.Equal(ReadErrorCodes[id], error.Code);
            Assert.IsType<FcpxParseException>(error);
            return;
        }

        if (parity.ExpectType == "none")
        {
            var failure = Assert.Throws<FcpxParseException>(() => Fcpx.ReadFile(path, options));
            Assert.Equal(ReadDeviations[id], failure.Code);
            return;
        }

        var actual = OtioObject.ReadString(Fcpx.ReadFile(path, options).ToJson());
        var expected = OtioObject.ReadFile(ParityManifest.PathOf(parity.ExpectFile!));
        Assert.Equal(parity.ExpectSchema, actual.SchemaName.Split('.')[0]);
        Assert.True(actual.IsEquivalentTo(expected), "Not equivalent to the oracle output.\n" + FirstDifference(actual.ToJson(1), expected.ToJson(1)));
    }

    [Theory]
    [MemberData(nameof(WriteIds))]
    public void Write_matches_the_python_adapter(string id)
    {
        var parity = ParityManifest.Get(id);
        var input = OtioObject.ReadFile(ParityManifest.PathOf(parity.Input));

        if (parity.ExpectType == "error")
        {
            Assert.Equal(WritePythonErrors[id], parity.ExpectPython);
        }

        if (WriteDeviations.TryGetValue(id, out var code))
        {
            var failure = Assert.Throws<FcpxUnsupportedException>(() => Fcpx.Write(input));
            Assert.Equal(code, failure.Code);
            return;
        }

        if (parity.ExpectType == "error" && !WriteSucceedsWhereUpstreamFails.Contains(id))
        {
            Assert.Fail($"The upstream error of {id} has no recorded expected code.");
        }

        var actual = Fcpx.Write(input, new FcpxWriteOptions { DefaultEventName = "unused" });
        if (WriteSucceedsWhereUpstreamFails.Contains(id))
        {
            Assert.Contains("name=\"it's\"", actual);
            return;
        }

        var expected = File.ReadAllText(ParityManifest.PathOf(parity.ExpectFile!));
        Assert.Equal(Canonical(expected), Canonical(actual));
    }

    [Theory]
    [MemberData(nameof(WriteIds))]
    public void Write_output_reads_back_like_the_python_adapter_reads_its_own(string id)
    {
        var parity = ParityManifest.Get(id);
        if (parity.ExpectType != "xml" || WriteDeviations.ContainsKey(id))
        {
            return;
        }

        var input = OtioObject.ReadFile(ParityManifest.PathOf(parity.Input));
        var written = Fcpx.Write(input, new FcpxWriteOptions { DefaultEventName = "unused" });
        var pythonRead = Fcpx.ReadString(File.ReadAllText(ParityManifest.PathOf(parity.ExpectFile!)), new FcpxReadOptions { UnsupportedElements = FcpxUnsupportedElements.Drop });
        var ownRead = Fcpx.ReadString(written, new FcpxReadOptions { UnsupportedElements = FcpxUnsupportedElements.Drop });
        Assert.True(ownRead.IsEquivalentTo(pythonRead));
    }

    [Fact]
    public void Write_does_not_modify_the_timeline()
    {
        var input = OtioObject.ReadFile(ParityManifest.PathOf("expected/write/video_cuts.input.otio"));
        var before = input.ToJson();
        _ = Fcpx.Write(input);
        Assert.Equal(before, input.ToJson());
    }

    private static string FirstDifference(string actual, string expected)
    {
        var left = actual.Split('\n');
        var right = expected.Split('\n');
        for (var index = 0; index < Math.Min(left.Length, right.Length); index++)
        {
            if (left[index] != right[index])
            {
                return $"line {index + 1}:\n  actual:   {left[index].Trim()}\n  expected: {right[index].Trim()}";
            }
        }

        return $"lengths differ: {left.Length} vs {right.Length}";
    }
}
