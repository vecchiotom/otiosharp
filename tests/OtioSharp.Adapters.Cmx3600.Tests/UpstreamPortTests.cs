using Xunit;
using static OtioSharp.Adapters.Cmx3600.Tests.TestSupport;

namespace OtioSharp.Adapters.Cmx3600.Tests;

public class UpstreamPortTests
{
    [Fact]
    public void Edl_read()
    {
        var timeline = ReadFixture("screening_example.edl");
        Assert.Single(timeline.Tracks.Children);
        var track = TrackAt(timeline, 0);
        Assert.Equal(9, track.Children.Count);
        var expected = new[]
        {
            ("ZZ100_501 (LAY3)", "00:00:01:07"), ("ZZ100_502A (LAY3)", "00:00:02:02"), ("ZZ100_503A (LAY1)", "00:00:01:04"),
            ("ZZ100_504C (LAY1)", "00:00:04:19"), ("ZZ100_504B (LAY1)", "00:00:04:05"), ("ZZ100_507C (LAY2)", "00:00:06:17"),
            ("ZZ100_508 (LAY2)", "00:00:07:02"), ("ZZ100_510 (LAY1)", "00:00:05:16"), ("ZZ100_510B (LAY1)", "00:00:10:17"),
        };
        for (var index = 0; index < expected.Length; index++)
        {
            var clip = (Clip)track.Children[index];
            Assert.Equal(expected[index].Item1, clip.Name);
            Assert.Equal(Tc(expected[index].Item2), clip.SourceRange!.Value.Duration);
        }

        var fourth = (Clip)track.Children[3];
        Assert.Equal(2, fourth.Markers.Count);
        var marker = fourth.Markers[0];
        Assert.Equal("ANIM FIX NEEDED", marker.Name);
        var color = Assert.IsAssignableFrom<IDictionary<string, object?>>(marker.Metadata["cmx_3600"]);
        Assert.Equal("RED", color["color"]);
        Assert.Equal(Tc("01:00:01:14"), marker.MarkedRange.StartTime);
        Assert.Equal("RED", marker.Color);
        Assert.Equal(string.Empty, ((Clip)track.Children[6]).Markers[0].Name);
    }

    [Fact]
    public void Reel_name_length()
    {
        var clip = MakeClip("test clip1", "/var/tmp/test_a_really_really_long_filename.mov", 0, 5);
        var timeline = MakeTimeline("test_timeline", clip);

        Assert.Equal(
            "TITLE: test_timeline\n\n"
            + "001  testarea V     C        00:00:00:00 00:00:00:05 00:00:00:00 00:00:00:05\n"
            + "* FROM CLIP NAME:  test clip1\n"
            + "* FROM CLIP: /var/tmp/test_a_really_really_long_filename.mov\n"
            + "* OTIO TRUNCATED REEL NAME FROM: test_a_really_really_long_filename.mov\n",
            Write(timeline));

        Assert.Equal(
            "TITLE: test_timeline\n\n"
            + "001  test_a_really_really_long_filename V     C        00:00:00:00 00:00:00:05 00:00:00:00 00:00:00:05\n"
            + "* FROM CLIP NAME:  test clip1\n"
            + "* FROM CLIP: /var/tmp/test_a_really_really_long_filename.mov\n",
            Write(timeline, reelLength: null));

        Assert.Equal(
            "TITLE: test_timeline\n\n"
            + "001  testareallyr V     C        00:00:00:00 00:00:00:05 00:00:00:00 00:00:00:05\n"
            + "* FROM CLIP NAME:  test clip1\n"
            + "* FROM CLIP: /var/tmp/test_a_really_really_long_filename.mov\n"
            + "* OTIO TRUNCATED REEL NAME FROM: test_a_really_really_long_filename.mov\n",
            Write(timeline, reelLength: 12));
    }

    [Fact]
    public void Round_trip_memory_to_text_to_memory_keeps_timing_effects()
    {
        var metadata = () => new Dictionary<string, object?>
        {
            ["cmx_3600"] = new Dictionary<string, object?>
            {
                ["reel"] = "test",
                ["comments"] = new List<object?> { "OTIO TRUNCATED REEL NAME FROM: test.mov" },
            },
        };
        Clip Make(string name)
        {
            var clip = MakeClip(name, "/var/tmp/test.mov", 0, 5);
            clip.Metadata["cmx_3600"] = metadata()["cmx_3600"];
            return clip;
        }

        var frozen = Make("test clip3_ff");
        frozen.Effects.Add(new FreezeFrame());
        var fast = Make("test clip5 (speed)");
        fast.Effects.Add(new LinearTimeWarp { EffectName = "LinearTimeWarp", TimeScalar = 2.0 });
        var timeline = MakeTimeline("test_timeline", Make("test clip1"), Make("test clip2"), Make("test clip3"), frozen, fast);

        var text = Write(timeline);
        var again = Read(text);

        var fourth = ClipAt(again, 0, 3);
        Assert.Single(fourth.Effects);
        Assert.Equal("test clip3_ff", fourth.Name);
        var original = OtioObject.ReadString(timeline.ToJson());
        Assert.True(again.IsEquivalentTo(original), again.ToJson(1));

        fast.Effects.Add(new FreezeFrame());
        Assert.Throws<EdlNotSupportedException>(() => Write(timeline));

        fast.Effects.Clear();
        fast.Effects.Add(new Effect());
        _ = Write(timeline);

        var withTimeEffect = (Timeline)OtioObject.ReadString(timeline.ToJson().Replace("\"OTIO_SCHEMA\": \"Effect.1\"", "\"OTIO_SCHEMA\": \"TimeEffect.1\""));
        Assert.Throws<EdlNotSupportedException>(() => Write(withTimeEffect));
    }

    [Fact]
    public void Round_trip_disk_to_memory_to_disk_speed_effects()
    {
        var timeline = ReadFixture("speed_effects_small.edl");
        var path = Path.Combine(Path.GetTempPath(), "otiosharp-" + Guid.NewGuid().ToString("N") + ".edl");
        try
        {
            Cmx3600.WriteFile(timeline, path);
            var result = Cmx3600.ReadFile(path);
            Assert.True(timeline.IsEquivalentTo(result));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Round_trip_disk_to_memory_to_disk()
    {
        var timeline = ReadFixture("screening_example.edl");
        var text = Cmx3600.Write(timeline);
        var result = Cmx3600.ReadString(text);
        Assert.Equal(timeline.ToJson(), result.ToJson());
        Assert.True(timeline.IsEquivalentTo(result));
        Assert.NotEqual(File.ReadAllText(Fixture("screening_example.edl")), text);
    }

    [Fact]
    public void Regex_flexibility()
    {
        Assert.True(ReadFixture("screening_example.edl").IsEquivalentTo(ReadFixture("no_spaces_test.edl")));
    }

    [Fact]
    public void Clip_with_tab_and_space_delimiters()
    {
        var timeline = Read("001  Z10 V  C\t\t01:00:04:05 01:00:05:12 00:59:53:11 00:59:54:18");
        var track = TrackAt(timeline, 0);
        Assert.Equal("Video", track.Kind);
        Assert.Single(track.Children);
        var clip = (Clip)track.Children[0];
        Assert.Equal(86501, clip.SourceRange!.Value.StartTime.Value);
        Assert.Equal(31, clip.SourceRange!.Value.Duration.Value);
    }

    [Fact]
    public void Image_sequence_read()
    {
        const string Header = "TITLE: Image Sequence Write\n\n001  myimages V     C        01:00:01:00 01:00:02:12 00:00:00:00 00:00:01:12\n* FROM CLIP NAME:  my_image_sequence\n";
        var sequence = Read(Header + "* FROM CLIP: /media/path/my_image_sequence.[1025-1060].ext\n");
        var clip = ClipAt(sequence, 0, 0);
        var reference = Assert.IsType<ImageSequenceReference>(clip.MediaReference);
        Assert.Equal(1025, reference.StartFrame);
        Assert.Equal(TimeRange.FromStartEndTime(Tc("01:00:01:00"), Tc("01:00:02:12")), clip.AvailableRange);
        Assert.Equal(4, reference.FrameZeroPadding);
        Assert.Equal("/media/path", reference.TargetUrlBase);
        Assert.Equal("my_image_sequence.", reference.NamePrefix);
        Assert.Equal(".ext", reference.NameSuffix);

        Assert.IsType<ExternalReference>(ClipAt(Read(Header + "* FROM CLIP: /media/path/my_image_file.1025.ext\n"), 0, 0).MediaReference);
        Assert.IsType<ExternalReference>(ClipAt(Read(Header + "* FROM CLIP: /media/path/my_image_file.[1025].ext\n"), 0, 0).MediaReference);
    }

    [Fact]
    public void Image_sequence_write()
    {
        var clip = new Clip
        {
            Name = "my_image_sequence",
            SourceRange = TimeRange.FromStartEndTime(Tc("01:00:01:00"), Tc("01:00:02:12")),
            MediaReference = new ImageSequenceReference
            {
                TargetUrlBase = "/media/path/",
                NamePrefix = "my_image_sequence.",
                NameSuffix = ".ext",
                Rate = 24,
                StartFrame = 1001,
                FrameZeroPadding = 4,
                AvailableRange = TimeRange.FromStartEndTime(Tc("01:00:00:00"), Tc("01:00:03:00")),
            },
        };
        var timeline = MakeTimeline("Image Sequence Write", clip);

        Assert.Equal(
            "TITLE: Image Sequence Write\n\n"
            + "001  myimages V     C        01:00:01:00 01:00:02:12 00:00:00:00 00:00:01:12\n"
            + "* FROM CLIP NAME:  my_image_sequence\n"
            + "* FROM CLIP: /media/path/my_image_sequence.[1025-1060].ext\n"
            + "* OTIO TRUNCATED REEL NAME FROM: my_image_sequence.[1025-1060].ext\n",
            Write(timeline, rate: 24));

        Assert.Equal(
            "TITLE: Image Sequence Write\n\n"
            + "001  my_image_sequence.[1025-1060] V     C        01:00:01:00 01:00:02:12 00:00:00:00 00:00:01:12\n"
            + "* FROM CLIP NAME:  my_image_sequence\n"
            + "* FROM CLIP: /media/path/my_image_sequence.[1025-1060].ext\n",
            Write(timeline, rate: 24, reelLength: null));
    }

    [Fact]
    public void Dissolve_parse()
    {
        var timeline = ReadFixture("dissolve_test.edl");
        var track = TrackAt(timeline, 0);
        Assert.Equal(4, track.Children.Count);
        Assert.IsType<Transition>(track.Children[1]);
        Assert.Equal(9, track.Children[0].Duration.Value);
        Assert.Equal(19, ((Clip)track.Children[0]).VisibleRange.Duration.Value);
        Assert.Equal("clip_A", track.Children[0].Name);
        Assert.Equal(10, track.Children[1].Duration.Value);
        Assert.Equal("SMPTE_Dissolve from clip_A to clip_B", track.Children[1].Name);
        Assert.Equal(10, track.Children[2].Duration.Value);
        Assert.Equal(10, ((Clip)track.Children[2]).VisibleRange.Duration.Value);
        Assert.Equal("clip_B", track.Children[2].Name);
        Assert.Equal(1, track.Children[3].Duration.Value);
    }

    [Fact]
    public void Dissolve_parse_middle()
    {
        var track = TrackAt(ReadFixture("dissolve_test_2.edl"), 0);
        Assert.Equal(4, track.Children.Count);
        Assert.IsType<Transition>(track.Children[1]);
        Assert.Equal(5, track.Children[0].Duration.Value);
        Assert.Equal(15, ((Clip)track.Children[0]).VisibleRange.Duration.Value);
        Assert.Equal(10, track.Children[1].Duration.Value);
        Assert.Equal("SMPTE_Dissolve from clip_A to clip_B", track.Children[1].Name);
        var second = (Clip)track.Children[2];
        Assert.Equal(Tc("01:00:08:04").Value, second.SourceRange!.Value.StartTime.Value);
        Assert.Equal("clip_B", second.Name);
        Assert.Equal(10, second.Duration.Value);
        Assert.Equal(10, second.VisibleRange.Duration.Value);
    }

    [Fact]
    public void Dissolve_parse_full_clip_dissolve()
    {
        var track = TrackAt(ReadFixture("dissolve_test_3.edl"), 0);
        Assert.Equal(4, track.Children.Count);
        var clipA = (Clip)track.Children[0];
        Assert.Equal("Clip_A.mov", clipA.Name);
        Assert.Equal(61, clipA.Duration.Value);
        Assert.Equal(61 + 30, clipA.VisibleRange.Duration.Value);

        var transition = Assert.IsType<Transition>(track.Children[1]);
        Assert.Equal("SMPTE_Dissolve from Clip_B.mov to Clip_C.mov", transition.Name);
        Assert.Equal(0, transition.InOffset.Value);
        Assert.Equal(30, transition.OutOffset.Value);

        var clipC = (Clip)track.Children[2];
        Assert.Equal("Clip_C.mov", clipC.Name);
        Assert.Equal(86400 + (33 * 24) + 22, clipC.SourceRange!.Value.StartTime.Value);
        Assert.Equal(30, clipC.Duration.Value);
        Assert.Equal(30, clipC.VisibleRange.Duration.Value);

        var clipD = (Clip)track.Children[3];
        Assert.Equal("Clip_D.mov", clipD.Name);
        Assert.Equal(86400, clipD.SourceRange!.Value.StartTime.Value);
        Assert.Equal(46, clipD.Duration.Value);
    }

    [Fact]
    public void Dissolve_with_odd_frame_count_maintains_length()
    {
        var timeline = Read(
            "1 CLPA V C     00:00:04:17 00:00:07:02 00:00:00:00 00:00:02:09\n"
            + "2 CLPA V C     00:00:07:02 00:00:07:02 00:00:02:09 00:00:02:09\n"
            + "2 CLPB V D 027 00:00:06:18 00:00:07:21 00:00:02:09 00:00:03:12\n"
            + "3 CLPB V C     00:00:07:21 00:00:15:21 00:00:03:12 00:00:11:12\n");
        Assert.Equal((11 * 24) + 12, timeline.Duration.Value);
    }

    [Fact]
    public void Wipe_parse()
    {
        var track = TrackAt(ReadFixture("wipe_test.edl"), 0);
        Assert.Equal(4, track.Children.Count);
        var wipe = Assert.IsType<Transition>(track.Children[1]);
        Assert.Equal("SMPTE_Wipe", wipe.TransitionType);
        var metadata = Assert.IsAssignableFrom<IDictionary<string, object?>>(wipe.Metadata["cmx_3600"]);
        Assert.Equal("W001", metadata["transition"]);
        Assert.Equal(9, track.Children[0].Duration.Value);
        Assert.Equal(19, ((Clip)track.Children[0]).VisibleRange.Duration.Value);
        Assert.Equal(10, track.Children[2].Duration.Value);
        Assert.Equal(10, ((Clip)track.Children[2]).VisibleRange.Duration.Value);
        Assert.Equal(1, track.Children[3].Duration.Value);
    }

    [Fact]
    public void Fade_to_black()
    {
        var track = TrackAt(
            Read(
                "1 CLPA V C     00:00:03:18 00:00:12:15 00:00:00:00 00:00:08:21\n"
                + "2 CLPA V C     00:00:12:15 00:00:12:15 00:00:08:21 00:00:08:21\n"
                + "2 BL   V D 024 00:00:00:00 00:00:01:00 00:00:08:21 00:00:09:21\n"),
            0);
        Assert.Equal(3, track.Children.Count);
        Assert.IsType<Transition>(track.Children[1]);
        var black = Assert.IsType<Clip>(track.Children[2]);
        Assert.Equal("black", Assert.IsType<GeneratorReference>(black.MediaReference).GeneratorKind);
        Assert.Equal(24, black.Duration.Value);
        Assert.Equal(0, black.SourceRange!.Value.StartTime.Value);
    }

    [Theory]
    [InlineData("dissolve_test.edl")]
    [InlineData("dissolve_test_2.edl")]
    [InlineData("dissolve_test_3.edl")]
    [InlineData("dissolve_test_4.edl")]
    public void Round_trip_with_transitions(string fixture)
    {
        var timeline = ReadFixture(fixture);
        var result = Cmx3600.ReadString(Cmx3600.Write(timeline));
        var left = TrackAt(timeline, 0);
        var right = TrackAt(result, 0);
        Assert.Equal(left.Children.Count, right.Children.Count);
        for (var index = 0; index < left.Children.Count; index++)
        {
            Assert.Equal(left.Children[index].GetType(), right.Children[index].GetType());
            if (left.Children[index] is Transition transition)
            {
                var other = (Transition)right.Children[index];
                Assert.Equal(transition.InOffset, other.InOffset);
                Assert.Equal(transition.OutOffset, other.OutOffset);
                Assert.Equal(transition.TransitionType, other.TransitionType);
            }
            else
            {
                Assert.Equal(((Item)left.Children[index]).SourceRange, ((Item)right.Children[index]).SourceRange);
            }
        }
    }

    [Fact]
    public void Edl_25fps()
    {
        var track = TrackAt(ReadFixture("25fps.edl", rate: 25), 0);
        Assert.Equal(new double[] { 161, 200, 86, 49 }, Enumerable.Range(0, 4).Select(index => ((Item)track.Children[index]).SourceRange!.Value.Duration.Value));
    }

    [Fact]
    public void Record_gaps()
    {
        var track = TrackAt(ReadFixture("gap_test.edl"), 0);
        Assert.Equal(5, track.Children.Count);
        Assert.Equal((5 * 24) + 6, track.Duration.Value);
        var durations = track.Children.Select(child => child.Duration.Value).ToArray();
        Assert.Equal(new double[] { 24, 16, 24, 38, 24 }, durations);
        var expected = new[] { (0, 24), (24, 16), (40, 24), (64, 38), (102, 24) };
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(Range(expected[index].Item1, expected[index].Item2), track.Children[index].RangeInParent);
        }
    }

    [Fact]
    public void Read_generators()
    {
        var track = TrackAt(
            Read(
                "1 BL V C 00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
                + "2 BLACK V C 00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"
                + "3 BARS V C 00:00:00:00 00:00:01:00 00:00:02:00 00:00:03:00\n"),
            0);
        var kinds = track.Children.Select(child => ((GeneratorReference)((Clip)child).MediaReference!).GeneratorKind);
        Assert.Equal(new[] { "black", "black", "SMPTEBars" }, kinds);
    }

    [Theory]
    [InlineData("avid_example.edl")]
    [InlineData("nucoda_example.edl")]
    [InlineData("premiere_example.edl")]
    public void Style_edl_read(string fixture)
    {
        var timeline = ReadFixture(fixture);
        var track = TrackAt(timeline, 0);
        Assert.Equal(2, track.Children.Count);
        var first = (Clip)track.Children[0];
        Assert.Contains(first.Name, new[] { "take_1", "ZZ100_501.take_1.0001.exr" });
        Assert.Equal(Tc("00:00:01:07"), first.SourceRange!.Value.Duration);
        AssertReference(first, @"S:\path\to\ZZ100_501.take_1.0001.exr");
        var second = (Clip)track.Children[1];
        Assert.Contains(second.Name, new[] { "take_2", "ZZ100_502A.take_2.0101.exr" });
        Assert.Equal(Tc("00:00:02:02"), second.SourceRange!.Value.Duration);
        AssertReference(second, @"S:\path\to\ZZ100_502A.take_2.0101.exr");
    }

    private static void AssertReference(Clip clip, string url)
    {
        if (clip.MediaReference is ExternalReference external)
        {
            Assert.Equal(url, external.TargetUrl);
        }
        else
        {
            Assert.IsType<MissingReference>(clip.MediaReference);
        }
    }

    [Fact]
    public void Style_edl_write()
    {
        var timeline = MakeTimeline(
            "test_nucoda_timeline",
            MakeClip("test clip1", "S:/var/tmp/test.exr", 0, 5),
            new Gap { SourceRange = Range(0, 24) },
            MakeClip("test clip2", "S:/var/tmp/test.exr", 0, 5));

        Assert.Equal(
            "TITLE: test_nucoda_timeline\n\n"
            + "001  test     V     C        00:00:00:00 00:00:00:05 00:00:00:00 00:00:00:05\n"
            + "* FROM CLIP NAME:  test clip1\n* FROM FILE: S:/var/tmp/test.exr\n* OTIO TRUNCATED REEL NAME FROM: test.exr\n"
            + "002  test     V     C        00:00:00:00 00:00:00:05 00:00:01:05 00:00:01:10\n"
            + "* FROM CLIP NAME:  test clip2\n* FROM FILE: S:/var/tmp/test.exr\n* OTIO TRUNCATED REEL NAME FROM: test.exr\n",
            Write(timeline, Cmx3600Style.Nucoda));

        timeline.Name = "test_avid_timeline";
        Assert.Equal(
            "TITLE: test_avid_timeline\n\n"
            + "001  test     V     C        00:00:00:00 00:00:00:05 00:00:00:00 00:00:00:05\n"
            + "* FROM CLIP NAME:  test clip1\n* FROM CLIP: S:/var/tmp/test.exr\n* OTIO TRUNCATED REEL NAME FROM: test.exr\n"
            + "002  test     V     C        00:00:00:00 00:00:00:05 00:00:01:05 00:00:01:10\n"
            + "* FROM CLIP NAME:  test clip2\n* FROM CLIP: S:/var/tmp/test.exr\n* OTIO TRUNCATED REEL NAME FROM: test.exr\n",
            Write(timeline, Cmx3600Style.Avid));

        timeline.Name = "test_premiere_timeline";
        Assert.Equal(
            "TITLE: test_premiere_timeline\n\n"
            + "001  AX       V     C        00:00:00:00 00:00:00:05 00:00:00:00 00:00:00:05\n"
            + "* FROM CLIP NAME:  test.exr\n* OTIO REFERENCE FROM: S:/var/tmp/test.exr\n* OTIO TRUNCATED REEL NAME FROM: test.exr\n"
            + "002  AX       V     C        00:00:00:00 00:00:00:05 00:00:01:05 00:00:01:10\n"
            + "* FROM CLIP NAME:  test.exr\n* OTIO REFERENCE FROM: S:/var/tmp/test.exr\n* OTIO TRUNCATED REEL NAME FROM: test.exr\n",
            Write(timeline, Cmx3600Style.Premiere));
    }

    [Fact]
    public void Reels_edl_round_trip_string_to_memory_to_string()
    {
        const string Sample =
            "TITLE: Reels_Example.01\n\n"
            + "001  ZZ100_50 V     C        01:00:04:05 01:00:05:12 00:59:53:11 00:59:54:18\n"
            + "* FROM CLIP NAME:  take_1\n* FROM FILE: S:/path/to/ZZ100_501.take_1.0001.exr\n"
            + "002  ZZ100_50 V     C        01:00:06:13 01:00:08:15 00:59:54:18 00:59:56:20\n"
            + "* FROM CLIP NAME:  take_2\n* FROM FILE: S:/path/to/ZZ100_502A.take_2.0101.exr\n";
        Assert.Equal(Sample, Write(Read(Sample), Cmx3600Style.Nucoda));
    }

    private static Clip NamedClip(string name, string reel, string url, double start, double duration) =>
        MakeClip(name, url, start, duration, reel);

    [Fact]
    public void Nucoda_edl_write_with_transition()
    {
        var timeline = MakeTimeline(
            "Example CrossDissolve",
            NamedClip("Clip1", "Clip1", "/var/tmp/clip1.001.exr", 131, 102),
            MakeTransition(57, 43),
            NamedClip("Clip2", "Clip2", "/var/tmp/clip2.001.exr", 280, 143),
            NamedClip("Clip3", "Clip3", "/var/tmp/clip3.001.exr", 0, 24));

        Assert.Equal(
            "TITLE: Example CrossDissolve\n\n"
            + "001  Clip1    V     C        00:00:05:11 00:00:07:08 00:00:00:00 00:00:01:21\n"
            + "* FROM CLIP NAME:  Clip1\n* FROM FILE: /var/tmp/clip1.001.exr\n"
            + "002  Clip1    V     C        00:00:07:08 00:00:07:08 00:00:01:21 00:00:01:21\n"
            + "002  Clip2    V     D 100    00:00:09:07 00:00:17:15 00:00:01:21 00:00:10:05\n"
            + "* FROM CLIP NAME:  Clip1\n* FROM FILE: /var/tmp/clip1.001.exr\n"
            + "* TO CLIP NAME:  Clip2\n* TO FILE: /var/tmp/clip2.001.exr\n"
            + "003  Clip3    V     C        00:00:00:00 00:00:01:00 00:00:10:05 00:00:11:05\n"
            + "* FROM CLIP NAME:  Clip3\n* FROM FILE: /var/tmp/clip3.001.exr\n",
            Write(timeline, Cmx3600Style.Nucoda));
    }

    [Fact]
    public void Nucoda_edl_write_fade_in()
    {
        var timeline = MakeTimeline("Example Fade In", MakeTransition(0, 12), NamedClip("My Clip", "My_Clip", "/var/tmp/clip.001.exr", 50, 26));
        Assert.Equal(
            "TITLE: Example Fade In\n\n"
            + "001  BL       V     C        00:00:00:00 00:00:00:00 00:00:00:00 00:00:00:00\n"
            + "001  My_Clip  V     D 012    00:00:02:02 00:00:03:04 00:00:00:00 00:00:01:02\n"
            + "* TO CLIP NAME:  My Clip\n* TO FILE: /var/tmp/clip.001.exr\n",
            Write(timeline, Cmx3600Style.Nucoda));
    }

    [Fact]
    public void Nucoda_edl_write_fade_out()
    {
        var timeline = MakeTimeline("Example Fade Out", NamedClip("My Clip", "My_Clip", "/var/tmp/clip.001.exr", 24, 24), MakeTransition(12, 0));
        Assert.Equal(
            "TITLE: Example Fade Out\n\n"
            + "001  My_Clip  V     C        00:00:01:00 00:00:01:12 00:00:00:00 00:00:00:12\n"
            + "* FROM CLIP NAME:  My Clip\n* FROM FILE: /var/tmp/clip.001.exr\n"
            + "002  My_Clip  V     C        00:00:01:12 00:00:01:12 00:00:00:12 00:00:00:12\n"
            + "002  BL       V     D 012    00:00:00:00 00:00:00:12 00:00:00:12 00:00:01:00\n"
            + "* FROM CLIP NAME:  My Clip\n* FROM FILE: /var/tmp/clip.001.exr\n",
            Write(timeline, Cmx3600Style.Nucoda));
    }

    [Fact]
    public void Nucoda_edl_write_with_double_transition()
    {
        var timeline = MakeTimeline(
            "Double Transition",
            MakeClip(null, null, 24, 24, "Reel1"),
            MakeTransition(6, 6),
            MakeClip(null, null, 24, 24, "Reel2"),
            MakeTransition(6, 6),
            MakeClip(null, null, 24, 24, "Reel3"));
        Assert.Equal(
            "TITLE: Double Transition\n\n"
            + "001  Reel1    V     C        00:00:01:00 00:00:01:18 00:00:00:00 00:00:00:18\n"
            + "002  Reel1    V     C        00:00:01:18 00:00:01:18 00:00:00:18 00:00:00:18\n"
            + "002  Reel2    V     D 012    00:00:00:18 00:00:01:18 00:00:00:18 00:00:01:18\n"
            + "003  Reel2    V     C        00:00:01:18 00:00:01:18 00:00:01:18 00:00:01:18\n"
            + "003  Reel3    V     D 012    00:00:00:18 00:00:02:00 00:00:01:18 00:00:03:00\n",
            Write(timeline, Cmx3600Style.Nucoda));
    }

    [Fact]
    public void Read_edl_with_multiple_target_audio_tracks()
    {
        var timeline = ReadFixture("multi_audio.edl");
        var audio = timeline.Tracks.Children.Cast<Track>().Where(track => track.Kind == "Audio").ToList();
        Assert.Equal(2, audio.Count);
        Assert.Equal("A1", audio[0].Name);
        Assert.Equal("A2", audio[1].Name);
        Assert.Equal("AX", audio[0].Children[0].Name);
        Assert.Equal("AX", audio[1].Children[0].Name);
        var expected = new TimeRange(RationalTime.Zero.RescaledTo(24), Tc("00:56:55:22"));
        Assert.Equal(expected, ((Item)audio[0].Children[0]).SourceRange);
        Assert.Equal(expected, ((Item)audio[1].Children[0]).SourceRange);
    }

    [Fact]
    public void Custom_reel_names()
    {
        var clip = new Clip { SourceRange = Range(1, 24) };
        clip.Metadata["cmx_3600"] = new Dictionary<string, object?> { ["reel"] = "v330_21f" };
        var timeline = new Timeline();
        var track = new Track();
        track.Children.Add(clip);
        timeline.Tracks.Children.Add(track);

        Assert.Equal("001  v330_21f V     C        00:00:00:01 00:00:01:01 00:00:00:00 00:00:01:00\n", Write(timeline, Cmx3600Style.Nucoda));
    }

    [Fact]
    public void Invalid_edl_style_raises_an_exception()
    {
        var timeline = Read("001  AX       V     C        00:00:00:00 00:00:00:05 00:00:00:00 00:00:00:05\n");
        Assert.Throws<EdlNotSupportedException>(() => Cmx3600Styles.Parse("bogus"));
        Assert.Throws<EdlNotSupportedException>(() => Cmx3600.Write(timeline, new Cmx3600WriteOptions { Style = (Cmx3600Style)99 }));
    }

    [Fact]
    public void Invalid_record_timecode()
    {
        Assert.Throws<EdlTimecodeException>(() => ReadFixture("timecode_mismatch.edl"));
        Assert.Throws<EdlParseException>(() => ReadFixture("timecode_mismatch.edl", rate: 25));

        var timeline = ReadFixture("timecode_mismatch.edl", rate: 25, ignoreMismatch: true);
        Assert.Equal(
            new TimeRange(Tc("00:00:17:22", 25), Tc("00:00:01:24", 25)),
            TrackAt(timeline, 0).Children[3].RangeInParent);
    }

    [Fact]
    public void Can_read_frame_cut_points()
    {
        var timeline = Read(
            "1 CLPA V C     113 170 0 57\n"
            + "2 CLPA V C     170 170 57 57\n"
            + "2 CLPB V D 027 162 189 57 84\n"
            + "3 CLPB V C     189 381 84 276\n");
        var track = TrackAt(timeline, 0);
        Assert.Equal(276, timeline.Duration.Value);
        Assert.Equal(4, track.Children.Count);
        Assert.Equal(57, track.Children[0].Duration.Value);
        Assert.Equal(57 + 27, ((Clip)track.Children[0]).VisibleRange.Duration.Value);
        var transition = (Transition)track.Children[1];
        Assert.Equal(0, transition.InOffset.Value);
        Assert.Equal(27, transition.OutOffset.Value);
        Assert.Equal(27, track.Children[2].Duration.Value);
        Assert.Equal(276 - 84, track.Children[3].Duration.Value);
    }

    [Fact]
    public void Speed_effects()
    {
        var timeline = ReadFixture("speed_effects.edl");
        Assert.Equal(Tc("00:21:03:18"), timeline.Duration);

        var freeze = ClipAt(timeline, 0, 182);
        Assert.Equal("Z682_156 (LAY3)", freeze.Name);
        Assert.Equal("FreezeFrame", freeze.Effects[0].EffectName);
        Assert.Equal(Tc("00:00:00:17"), freeze.Duration);
        Assert.Equal(new TimeRange(Tc("00:08:30:00"), Tc("00:00:00:17")), freeze.RangeInParent);

        var motion = ClipAt(timeline, 0, 281);
        Assert.Equal("Z686_5A (LAY2) (47.56 FPS)", motion.Name);
        var warp = Assert.IsType<LinearTimeWarp>(motion.Effects[0]);
        Assert.Equal("LinearTimeWarp", warp.EffectName);
        Assert.Equal(1.98333333, warp.TimeScalar, 6);
        Assert.False(motion.Metadata.ContainsKey("cmx_3600") && ((IDictionary<string, object?>)motion.Metadata["cmx_3600"]!).ContainsKey("motion"));
        Assert.Equal(Tc("00:00:01:12"), motion.Duration);
        Assert.Equal(new TimeRange(Tc("00:11:31:16"), Tc("00:00:01:12")), motion.RangeInParent);
    }

    [Fact]
    public void Transition_duration()
    {
        var track = TrackAt(ReadFixture("transition_duration.edl"), 0);
        Assert.Equal(5, track.Children.Count);
        Assert.IsType<Transition>(track.Children[2]);
        Assert.Equal(26.0, track.Children[2].Duration.Value);
    }

    [Fact]
    public void Three_part_transition()
    {
        var track = TrackAt(ReadFixture("dissolve_test_4.edl"), 0);
        Assert.Equal(8, track.Children.Count);
        Assert.Equal(30.0, track.Children[0].Duration.Value);
        Assert.Equal(51.0, track.Children[1].Duration.Value);
        Assert.Equal(51 + 35, ((Clip)track.Children[1]).VisibleRange.Duration.Value);
        Assert.IsType<Transition>(track.Children[2]);
        Assert.Equal(35.0, track.Children[2].Duration.Value);
        Assert.Equal(81.0, track.Children[3].Duration.Value);
        Assert.Equal(81 + 64, ((Clip)track.Children[3]).VisibleRange.Duration.Value);
        Assert.IsType<Transition>(track.Children[4]);
        Assert.Equal(64.0, track.Children[4].Duration.Value);
        Assert.Equal(84.0, track.Children[5].Duration.Value);
        Assert.Equal(84.0, ((Clip)track.Children[5]).VisibleRange.Duration.Value);
        Assert.Equal(96.0, track.Children[6].Duration.Value);
        Assert.Equal(135.0, track.Children[7].Duration.Value);
    }

    [Fact]
    public void Enabled()
    {
        var timeline = (Timeline)OtioObject.ReadFile(Fixture("enabled.otio"));
        Assert.Throws<EdlNotSupportedException>(() => Write(timeline));

        TrackAt(timeline, 1).Enabled = false;
        Assert.Equal(
            "TITLE: enable_test\n\n"
            + "001  Clip001  V     C        00:00:00:00 00:00:00:03 00:00:00:00 00:00:00:03\n"
            + "* FROM CLIP NAME:  Clip-001\n* OTIO TRUNCATED REEL NAME FROM: Clip-001\n"
            + "002  Clip002  V     C        00:00:00:03 00:00:00:06 00:00:00:03 00:00:00:06\n"
            + "* FROM CLIP NAME:  Clip-002\n* OTIO TRUNCATED REEL NAME FROM: Clip-002\n",
            Write(timeline));

        ((Item)TrackAt(timeline, 0).Children[0]).Enabled = false;
        Assert.Equal(
            "TITLE: enable_test\n\n"
            + "001  Clip002  V     C        00:00:00:03 00:00:00:06 00:00:00:03 00:00:00:06\n"
            + "* FROM CLIP NAME:  Clip-002\n* OTIO TRUNCATED REEL NAME FROM: Clip-002\n",
            Write(timeline));
    }

    [Fact]
    public void Cdl_read()
    {
        var track = TrackAt(ReadFixture("cdl.edl"), 0);
        Assert.Equal(2, track.Children.Count);
        foreach (var child in track.Children)
        {
            var clip = (Clip)child;
            Assert.Equal("ZZ100_501 (LAY3)", clip.Name);
            Assert.Equal(Tc("00:00:01:07"), clip.SourceRange!.Value.Duration);
            var cdl = Assert.IsAssignableFrom<IDictionary<string, object?>>(clip.Metadata["cdl"]);
            Assert.Equal(0.9, cdl["asc_sat"]);
            var sop = Assert.IsAssignableFrom<IDictionary<string, object?>>(cdl["asc_sop"]);
            Assert.Equal(new object[] { 0.1, 0.2, 0.3 }, ((IEnumerable<object?>)sop["slope"]!).ToArray());
            Assert.Equal(new object[] { 1.0, -0.0122, 0.0305 }, ((IEnumerable<object?>)sop["offset"]!).ToArray());
            Assert.Equal(new object[] { 1.0, 0.0, 1.0 }, ((IEnumerable<object?>)sop["power"]!).ToArray());
        }
    }

    [Fact]
    public void Cdl_read_with_commas()
    {
        const string Text =
            "TITLE: Sequence 01\nFCM: NON-DROP FRAME\n\n"
            + "000001  A006C014_1701069O V     C        04:34:41:13 04:34:41:16 00:00:00:00 00:00:00:03\n"
            + "* FROM CLIP NAME: A006C014_1701069O_LOG_NO_LUT.mov\n"
            + "* ASC_SOP: (1.1549, 1.1469, 1.1422000000000001)(-0.067799999999999999, -0.055500000000000001, -0.032300000000000002)(1.1325000000000001, 1.1351, 1.1221000000000001)\n"
            + "* ASC_SAT: 1.2988\n";
        var cdl = Assert.IsAssignableFrom<IDictionary<string, object?>>(ClipAt(Read(Text), 0, 0).Metadata["cdl"]);
        Assert.Equal(1.2988, (double)cdl["asc_sat"]!, 9);
        var sop = Assert.IsAssignableFrom<IDictionary<string, object?>>(cdl["asc_sop"]);
        var reference = new Dictionary<string, double[]>
        {
            ["slope"] = [1.1549, 1.1469, 1.1422000000000001],
            ["offset"] = [-0.067799999999999999, -0.055500000000000001, -0.032300000000000002],
            ["power"] = [1.1325000000000001, 1.1351, 1.1221000000000001],
        };
        foreach (var (function, values) in reference)
        {
            var actual = ((IEnumerable<object?>)sop[function]!).Select(value => (double)value!).ToArray();
            Assert.Equal(values, actual);
        }
    }

    [Fact]
    public void Cdl_round_trip()
    {
        const string Original =
            "TITLE: Example_Screening.01\n\n"
            + "001  AX       V     C        01:00:04:05 01:00:05:12 00:00:00:00 00:00:01:07\n"
            + "* FROM CLIP NAME:  ZZ100_501 (LAY3)\n"
            + "*ASC_SOP (0.1 0.2 0.3) (1.0 -0.0122 0.0305) (1.0 0.0 1.0)\n*ASC_SAT 0.9\n* SOURCE FILE: ZZ100_501.LAY3.01\n";
        const string Expected =
            "TITLE: Example_Screening.01\n\n"
            + "001  ZZ100501 V     C        01:00:04:05 01:00:05:12 00:00:00:00 00:00:01:07\n"
            + "* FROM CLIP NAME:  ZZ100_501 (LAY3)\n* OTIO TRUNCATED REEL NAME FROM: ZZ100_501 (LAY3)\n"
            + "*ASC_SOP (0.1 0.2 0.3) (1.0 -0.0122 0.0305) (1.0 0.0 1.0)\n*ASC_SAT 0.9\n* SOURCE FILE: ZZ100_501.LAY3.01\n";
        Assert.Equal(Expected, Write(Read(Original)));
    }
}
