using System.Diagnostics;
using Xunit;
using static OtioSharp.Adapters.Fcpx.Tests.TestSupport;

namespace OtioSharp.Adapters.Fcpx.Tests;

public class WriterBudgetTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(120);

    private static Timeline UnsortedParentsTimeline(int primaryCount, int connectedCount)
    {
        var lower = new Track { Name = "A", Kind = "Video" };
        for (var index = 0; index < primaryCount; index++)
        {
            lower.Children.Add(new Gap { SourceRange = Range(0, 24) });
        }

        var inner = new Stack { Name = "inner", SourceRange = Range(0, 48.0 * primaryCount) };
        var innerTrack = new Track { Name = "I", Kind = "Video" };
        for (var index = 0; index < primaryCount; index++)
        {
            innerTrack.Children.Add(new Gap { SourceRange = Range(0, 48) });
        }

        inner.Children.Add(innerTrack);
        lower.Children.Add(inner);

        var upper = new Track { Name = "B", Kind = "Video" };
        upper.Children.Add(new Gap { SourceRange = Range(0, 24.0 * primaryCount) });
        for (var index = 0; index < connectedCount; index++)
        {
            upper.Children.Add(MakeClip("u" + index, "file:///u.mov", 0, 1));
        }

        var compound = new Stack { Name = "compound", SourceRange = Range(0, 48.0 * primaryCount) };
        compound.Children.Add(lower);
        compound.Children.Add(upper);

        return MakeTimeline("t", compound);
    }

    [Fact]
    public void Connected_clips_over_unsorted_parent_candidates_are_written_in_bounded_time()
    {
        var timeline = UnsortedParentsTimeline(40_000, 50_000);
        var watch = Stopwatch.StartNew();
        var xml = Fcpx.Write(timeline);
        Assert.True(watch.Elapsed < Generous, $"Took {watch.Elapsed}.");
        Assert.Contains("lane=\"1\"", xml);
    }

    [Fact]
    public void A_tiny_frame_rate_is_refused_instead_of_writing_a_huge_number()
    {
        var clip = MakeClip("c", "file:///a.mov", 0, 24);
        clip.Markers.Add(new Marker { Name = "m", MarkedRange = Range(0, 24, 1e-300), Color = "RED" });
        var timeline = MakeTimeline("t", clip);
        Assert.Equal("number-out-of-range", Assert.Throws<FcpxLimitException>(() => Fcpx.Write(timeline)).Code);
    }

    [Fact]
    public void Namespace_declarations_count_toward_the_attribute_limit()
    {
        var declarations = string.Concat(Enumerable.Range(0, 200).Select(index => $"<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" offset=\"{index}s\" duration=\"1s\" xmlns:p{index}=\"urn:{index}\"/>"));
        var document = Project(declarations, Resources());
        var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(document, new FcpxReadOptions { MaxAttributes = 100, UnsupportedElements = FcpxUnsupportedElements.Drop }));
        Assert.Equal("too-many-attributes", failure.Code);
    }

    [Fact]
    public void A_long_namespace_declaration_value_is_refused()
    {
        var document = Minimal().Replace("<fcpxml version=\"1.8\">", $"<fcpxml version=\"1.8\" xmlns:p=\"{new string('u', 500)}\">");
        var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(document, new FcpxReadOptions { MaxAttributeLength = 100 }));
        Assert.Equal("attribute-too-long", failure.Code);
    }

    [Fact]
    public void An_exact_mode_gap_beyond_the_frame_limit_is_refused()
    {
        var resources = "<resources><format id=\"r1\" frameDuration=\"1/100000s\"/><format id=\"r3\" frameDuration=\"1/1s\"/><asset id=\"r2\" name=\"A\" src=\"file:///media/A.mov\" start=\"0s\" duration=\"10s\" format=\"r3\" hasVideo=\"1\"/></resources>";
        var document = Project("<asset-clip name=\"A\" ref=\"r2\" format=\"r3\" offset=\"900000000000s\" duration=\"2s\"/>", resources);
        var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(document, new FcpxReadOptions { ExactRates = true }));
        Assert.Equal("number-out-of-range", failure.Code);
    }
}
