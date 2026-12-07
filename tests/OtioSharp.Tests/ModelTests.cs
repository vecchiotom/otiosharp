using Xunit;

namespace OtioSharp.Tests;

public class ModelTests
{
    private static RationalTime Frames(double frames) => new(frames, 24);

    private static Timeline BuildTimeline()
    {
        var timeline = new Timeline { Name = "cut" };
        var track = new Track { Name = "V1", Kind = "Video" };
        timeline.Tracks.Children.Add(track);
        for (var i = 0; i < 3; i++)
        {
            var clip = new Clip
            {
                Name = $"clip{i}",
                SourceRange = new TimeRange(Frames(10), Frames(24)),
                MediaReference = new ExternalReference
                {
                    TargetUrl = $"file:///media/{i}.mov",
                    AvailableRange = new TimeRange(Frames(0), Frames(100)),
                },
            };
            track.Children.Add(clip);
        }

        return timeline;
    }

    [Fact]
    public void Builds_a_timeline_and_computes_ranges()
    {
        using var timeline = BuildTimeline();
        using var track = (Track)timeline.Tracks.Children[0];
        using var second = (Clip)track.Children[1];

        Assert.Equal(Frames(72), timeline.Duration);
        Assert.Equal(new TimeRange(Frames(24), Frames(24)), second.RangeInParent);
        Assert.Equal(new TimeRange(Frames(24), Frames(24)), track.RangeOfChildAtIndex(1));
        Assert.Equal(new TimeRange(Frames(10), Frames(24)), second.TrimmedRange);
        Assert.Equal(new TimeRange(Frames(0), Frames(100)), second.AvailableRange);
        using var parent = second.Parent;
        Assert.True(parent!.IsSameObject(track));
    }

    [Fact]
    public void Find_clips_and_each_clip_walk_the_tree()
    {
        using var timeline = BuildTimeline();

        var clips = timeline.FindClips();

        Assert.Equal(3, clips.Count);
        Assert.Equal(new[] { "clip0", "clip1", "clip2" }, timeline.EachClip().Select(clip => clip.Name));
        Assert.Single(timeline.Tracks.FindClips(new TimeRange(Frames(0), Frames(10))));
    }

    [Fact]
    public void Metadata_round_trips_with_otio_types()
    {
        using var clip = new Clip();

        clip.Metadata["note"] = "hello";
        clip.Metadata["count"] = 3L;
        clip.Metadata["ratio"] = 1.5;
        clip.Metadata["flag"] = true;
        clip.Metadata["at"] = Frames(5);
        clip.Metadata["nested"] = new Dictionary<string, object?> { ["list"] = new List<object?> { 1L, "two", null } };

        Assert.Equal("hello", clip.Metadata["note"]);
        Assert.Equal(3L, clip.Metadata["count"]);
        Assert.Equal(1.5, clip.Metadata["ratio"]);
        Assert.Equal(true, clip.Metadata["flag"]);
        Assert.Equal(Frames(5), clip.Metadata["at"]);
        var nested = Assert.IsType<Dictionary<string, object?>>(clip.Metadata["nested"]);
        Assert.Equal(new object?[] { 1L, "two", null }, Assert.IsType<List<object?>>(nested["list"]));
        Assert.True(clip.Metadata.Remove("note"));
        Assert.False(clip.Metadata.ContainsKey("note"));
    }

    [Fact]
    public void Effects_markers_and_transitions_serialize()
    {
        using var clip = new Clip { Name = "c" };
        clip.Effects.Add(new LinearTimeWarp { EffectName = "LinearTimeWarp", TimeScalar = 2 });
        clip.Effects.Add(new FreezeFrame { EffectName = "FreezeFrame" });
        clip.Markers.Add(new Marker { Name = "m", Color = "RED", MarkedRange = new TimeRange(Frames(1), Frames(2)), Comment = "x" });
        using var transition = new Transition { TransitionType = "SMPTE_Dissolve", InOffset = Frames(6), OutOffset = Frames(6) };

        var json = clip.ToJson();

        Assert.Equal(2, clip.Effects.Count);
        Assert.Equal(2.0, ((LinearTimeWarp)clip.Effects[0]).TimeScalar);
        Assert.IsType<FreezeFrame>(clip.Effects[1]);
        Assert.Equal("RED", clip.Markers[0].Color);
        Assert.Contains("LinearTimeWarp.1", json);
        Assert.Contains("Marker.2", json);
        Assert.Equal(Frames(6), transition.InOffset);
    }

    [Fact]
    public void Media_references_cover_each_kind()
    {
        using var generator = new GeneratorReference { GeneratorKind = "SolidColor" };
        generator.Parameters["color"] = "red";
        using var sequence = new ImageSequenceReference
        {
            TargetUrlBase = "file:///frames/",
            NamePrefix = "f.",
            NameSuffix = ".exr",
            StartFrame = 1,
            FrameStep = 1,
            Rate = 24,
            FrameZeroPadding = 4,
            MissingFramePolicy = MissingFramePolicy.Hold,
        };
        using var missing = new MissingReference();

        Assert.Equal("red", generator.Parameters["color"]);
        Assert.Equal(MissingFramePolicy.Hold, sequence.MissingFramePolicy);
        Assert.Equal(4, sequence.FrameZeroPadding);
        Assert.Contains("MissingReference.1", missing.ToJson());
    }

    [Fact]
    public void Collections_hold_arbitrary_objects()
    {
        using var collection = new SerializableCollection { Name = "all" };
        collection.Children.Add(new Clip { Name = "inside" });

        Assert.Single(collection.Children);
        Assert.Single(collection.FindClips());
    }

    [Fact]
    public void Global_start_time_is_optional()
    {
        using var timeline = new Timeline();

        Assert.Null(timeline.GlobalStartTime);
        timeline.GlobalStartTime = Frames(86400);
        Assert.Equal(Frames(86400), timeline.GlobalStartTime);
        timeline.GlobalStartTime = null;
        Assert.Null(timeline.GlobalStartTime);
    }

    [Fact]
    public void Unregistered_schema_is_preserved()
    {
        var json = "{\"OTIO_SCHEMA\":\"Mystery.3\",\"name\":\"m\",\"extra\":1}";

        using var unknown = OtioObject.ReadString(json);

        var typed = Assert.IsType<UnknownSchema>(unknown);
        Assert.Equal("Mystery", typed.OriginalSchemaName);
        Assert.Equal(3, typed.OriginalSchemaVersion);
        Assert.Contains("Mystery.3", unknown.ToJson());
    }

    [Fact]
    public void Schema_downgrade_targets_an_older_version()
    {
        using var clip = new Clip { Name = "c" };
        Assert.Equal(2, OtioObject.SchemaVersions["Clip"]);

        var downgraded = clip.ToJson(new Dictionary<string, int> { ["Clip"] = 1 });

        Assert.Contains("Clip.1", downgraded);
        Assert.Contains("media_reference", downgraded);
    }

    [Fact]
    public void Clone_is_deep_and_equivalent()
    {
        using var timeline = BuildTimeline();

        using var copy = timeline.Clone();

        Assert.True(timeline.IsEquivalentTo(copy));
        Assert.False(timeline.IsSameObject(copy));
    }

    [Fact]
    public void Errors_surface_as_exceptions()
    {
        using var clip = new Clip();

        Assert.Throws<OtioException>(() => clip.RangeInParent);
    }
}
