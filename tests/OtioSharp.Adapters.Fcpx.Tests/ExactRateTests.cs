using System.Diagnostics;
using System.Text;
using Xunit;
using static OtioSharp.Adapters.Fcpx.Tests.TestSupport;

namespace OtioSharp.Adapters.Fcpx.Tests;

public class ExactRateTests
{
    private static readonly FcpxReadOptions Exact = new() { ExactRates = true };
    private static readonly FcpxWriteOptions ExactWrite = new() { ExactRates = true };
    private const double Ntsc30 = 30000.0 / 1001;

    private static string Load(string name) => File.ReadAllText(Fixture("ntsc/" + name + ".fcpxml")).Replace("\r\n", "\n");

    private static Timeline ReadExact(string text) => Fcpx.AsTimeline(Fcpx.ReadString(text, Exact));

    private static Track Lane(Timeline timeline, string name) =>
        timeline.Tracks.Children.Cast<Track>().Single(track => track.Name == name);

    private static double[] Frames(Track track) => track.Children.Cast<Item>().Select(item => item.Duration.Value).ToArray();

    public static IEnumerable<object[]> Documents() =>
    [
        ["ntsc_2997_ndf", 30000.0 / 1001],
        ["ntsc_2997_df", 30000.0 / 1001],
        ["ntsc_23976", 24000.0 / 1001],
        ["ntsc_5994", 60000.0 / 1001],
    ];

    [Fact]
    public void Default_mode_reads_ntsc_at_the_integer_rate_and_truncates_as_upstream_does()
    {
        var timeline = Fcpx.AsTimeline(Fcpx.ReadString(Load("ntsc_2997_ndf")));
        var first = (Clip)Lane(timeline, "0").Children[0];
        Assert.Equal(29, first.SourceRange!.Value.Duration.Rate);
        Assert.Equal(2, first.SourceRange!.Value.Duration.Value);
    }

    [Fact]
    public void Exact_rates_are_off_by_default()
    {
        Assert.False(FcpxReadOptions.Default.ExactRates);
        Assert.False(FcpxWriteOptions.Default.ExactRates);
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public void Exact_mode_keeps_the_rate_and_the_frame_counts(string document, double rate)
    {
        var timeline = ReadExact(Load(document));
        var spine = Lane(timeline, "0");
        Assert.Equal(["Interview_A", "", "Broll_B", "Interview_A"], spine.Children.Select(child => child.Name).ToArray());
        Assert.Equal([3.0, 5.0, 30.0, 12.0], Frames(spine));
        Assert.All(spine.Children.Cast<Item>(), item => Assert.Equal(rate, item.Duration.Rate));
        Assert.Equal(50, spine.Duration.RescaledTo(rate).Value);
        var connected = Lane(timeline, "1");
        Assert.Equal([18.0, 12.0], Frames(connected));
        var marker = Assert.Single(((Item)spine.Children[2]).Markers);
        Assert.Equal(1010, marker.MarkedRange.StartTime.Value);
        Assert.Equal(1, marker.MarkedRange.Duration.Value);
        Assert.Equal(rate, marker.MarkedRange.Duration.Rate);
    }

    [Fact]
    public void Three_frames_at_30000_over_1001_stay_three_frames()
    {
        var clip = (Clip)Lane(ReadExact(Load("ntsc_2997_ndf")), "0").Children[0];
        Assert.Equal(3, clip.SourceRange!.Value.Duration.Value);
        Assert.Equal(3, clip.SourceRange!.Value.Duration.ToFrames());
        Assert.Equal(3003.0 / 30000, clip.SourceRange!.Value.Duration.ToSeconds(), 12);
    }

    [Fact]
    public void The_rate_is_the_double_nearest_to_the_rational_and_equal_rationals_give_the_same_double()
    {
        var first = ReadExact(Load("ntsc_2997_ndf"));
        var rate = ((Item)Lane(first, "0").Children[0]).Duration.Rate;
        Assert.Equal(30000.0 / 1001, rate);
        Assert.NotEqual(29.97, rate);
        var doubled = Load("ntsc_2997_ndf").Replace("1001/30000s\" width", "2002/60000s\" width");
        Assert.Equal(rate, ((Item)Lane(ReadExact(doubled), "0").Children[0]).Duration.Rate);
        var value = new RationalTime(3, rate);
        Assert.True(value.Equals(new RationalTime(3, 30000.0 / 1001)));
        Assert.False(value.Equals(new RationalTime(3, 29.97)));
    }

    [Theory]
    [InlineData("1/25s", 25.0)]
    [InlineData("1/24s", 24.0)]
    [InlineData("1/30s", 30.0)]
    [InlineData("1/50s", 50.0)]
    [InlineData("1/60s", 60.0)]
    [InlineData("100/3000s", 30.0)]
    [InlineData("25/600s", 24.0)]
    [InlineData("1001/24000s", 24000.0 / 1001)]
    [InlineData("1001/30000s", 30000.0 / 1001)]
    [InlineData("1001/60000s", 60000.0 / 1001)]
    [InlineData("1001/120000s", 120000.0 / 1001)]
    [InlineData("1/48s", 48.0)]
    public void Frame_durations_give_exact_rates(string frameDuration, double rate)
    {
        var timeline = ReadExact(Minimal("offset=\"0s\" duration=\"3/1s\"").Replace("1/25s", frameDuration));
        var clip = (Clip)Lane(timeline, "0").Children.Single();
        Assert.Equal(rate, clip.SourceRange!.Value.Duration.Rate);
        Assert.Equal(3 * rate, clip.SourceRange!.Value.Duration.Value, 9);
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public void Read_write_read_is_equivalent_with_the_same_frame_counts(string document, double rate)
    {
        var first = ReadExact(Load(document));
        var xml = Fcpx.Write(first, ExactWrite);
        var second = ReadExact(xml);
        Assert.True(first.IsEquivalentTo(second));
        Assert.Equal(Frames(Lane(first, "0")), Frames(Lane(second, "0")));
        Assert.Equal(Frames(Lane(first, "1")), Frames(Lane(second, "1")));
        Assert.Equal(rate, ((Item)Lane(second, "0").Children[0]).Duration.Rate);
        Assert.Equal(xml, Fcpx.Write(second, ExactWrite));
    }

    [Theory]
    [InlineData("ntsc_2997_ndf", "1001/30000s")]
    [InlineData("ntsc_2997_df", "1001/30000s")]
    [InlineData("ntsc_23976", "1001/24000s")]
    [InlineData("ntsc_5994", "1001/60000s")]
    public void The_exact_frame_duration_is_written(string document, string frameDuration)
    {
        var xml = Fcpx.Write(ReadExact(Load(document)), ExactWrite);
        Assert.Contains($"frameDuration=\"{frameDuration}\"", xml);
        Assert.DoesNotContain("tcFormat", xml);
    }

    [Fact]
    public void Drop_frame_and_non_drop_frame_read_the_same_structure_and_the_format_flag_is_not_kept()
    {
        var drop = ReadExact(Load("ntsc_2997_df"));
        var nonDrop = ReadExact(Load("ntsc_2997_ndf"));
        Assert.Equal(Frames(Lane(nonDrop, "0")), Frames(Lane(drop, "0")));
        var again = ReadExact(Fcpx.Write(drop, ExactWrite));
        Assert.True(drop.IsEquivalentTo(again));
    }

    [Fact]
    public void A_mixed_rate_sequence_has_no_spurious_gap_in_exact_mode()
    {
        var text = Load("ntsc_2997_ndf")
            .Replace("<asset id=\"r3\"", "<asset id=\"r3\" format=\"r9\" ")
            .Replace("hasVideo=\"1\" format=\"r1\" hasAudio=\"1\" audioSources=\"1\" audioChannels=\"2\" audioRate=\"48000\"/>\n        <asset id=\"r4\"", "hasVideo=\"1\" hasAudio=\"1\" audioSources=\"1\" audioChannels=\"2\" audioRate=\"48000\"/>\n        <asset id=\"r4\"")
            .Replace("<asset id=\"r2\"", "<format id=\"r9\" name=\"FFVideoFormat1080p2398\" frameDuration=\"1001/24000s\" width=\"1920\" height=\"1080\"/>\n        <asset id=\"r2\"")
            .Replace("<asset-clip name=\"Broll_B\" ref=\"r3\" offset=\"240240/30000s\" duration=\"30030/30000s\" start=\"1001000/30000s\" format=\"r1\"", "<asset-clip name=\"Broll_B\" ref=\"r3\" offset=\"240240/30000s\" duration=\"24024/24000s\" start=\"1001000/24000s\" format=\"r9\"");
        var spine = Lane(ReadExact(text), "0");
        Assert.Equal(4, spine.Children.Count);
        var broll = (Clip)spine.Children[2];
        Assert.Equal(24000.0 / 1001, broll.SourceRange!.Value.Duration.Rate);
        Assert.Equal(24, broll.SourceRange!.Value.Duration.Value);
        Assert.Equal(5, ((Item)spine.Children[1]).Duration.Value);
    }

    [Fact]
    public void Writing_a_mixed_rate_timeline_reads_back_equivalent_or_is_refused_by_name()
    {
        var timeline = new Timeline { Name = "mixed" };
        var track = new Track { Name = "0", Kind = "Video" };
        track.Children.Add(MakeClip("a", "file:///a.mov", 0, 30, 30000.0 / 1001));
        track.Children.Add(MakeClip("b", "file:///b.mov", 0, 24, 24000.0 / 1001));
        timeline.Tracks.Children.Add(track);
        var back = ReadExact(Fcpx.Write(timeline, ExactWrite));
        Assert.True(back.IsEquivalentTo(Fcpx.AsTimeline(Fcpx.ReadString(Fcpx.Write(back, ExactWrite), Exact))));
        Assert.Equal([30.0, 24.0], Frames(Lane(back, "0")));
    }

    [Fact]
    public void Ntsc_rates_are_refused_by_name_unless_the_write_option_is_set()
    {
        var timeline = MakeTimeline("t", MakeClip("a", "file:///a.mov", 0, 30, 30000.0 / 1001));
        Assert.Equal("unsupported-frame-rate", Assert.Throws<FcpxUnsupportedException>(() => Fcpx.Write(timeline)).Code);
        Assert.Contains("1001/30000s", Fcpx.Write(timeline, ExactWrite));
    }

    [Theory]
    [InlineData(24000.0 / 1001, "1001/24000s")]
    [InlineData(30000.0 / 1001, "1001/30000s")]
    [InlineData(60000.0 / 1001, "1001/60000s")]
    [InlineData(120000.0 / 1001, "1001/120000s")]
    public void Every_exact_rate_is_written_with_its_frame_duration(double rate, string frameDuration)
    {
        var timeline = MakeTimeline("t", MakeClip("a", "file:///a.mov", 0, 7, rate));
        var xml = Fcpx.Write(timeline, ExactWrite);
        Assert.Contains($"frameDuration=\"{frameDuration}\"", xml);
        Assert.Equal(7, ReadExact(xml).Duration().Value);
    }

    [Theory]
    [InlineData(23.98, "1001/24000s")]
    [InlineData(29.97, "1001/30000s")]
    [InlineData(59.94, "1001/60000s")]
    public void The_legacy_rates_are_still_accepted_in_both_modes(double rate, string frameDuration)
    {
        var timeline = MakeTimeline("t", MakeClip("a", "file:///a.mov", 0, 7, rate));
        Assert.Contains($"frameDuration=\"{frameDuration}\"", Fcpx.Write(timeline));
        Assert.Contains($"frameDuration=\"{frameDuration}\"", Fcpx.Write(timeline, ExactWrite));
    }

    [Theory]
    [InlineData(29.5)]
    [InlineData(48)]
    [InlineData(29.9701)]
    [InlineData(23.976)]
    public void Unsupported_rates_are_refused_by_name_in_exact_mode(double rate)
    {
        var timeline = MakeTimeline("t", MakeClip("a", "file:///a.mov", 0, 7, rate));
        Assert.Equal("unsupported-frame-rate", Assert.Throws<FcpxUnsupportedException>(() => Fcpx.Write(timeline, ExactWrite)).Code);
    }

    [Fact]
    public void A_long_timeline_round_trips_exactly()
    {
        var timeline = MakeTimeline("long", MakeClip("a", "file:///a.mov", 0, 1_079_999, 30000.0 / 1001), MakeClip("b", "file:///b.mov", 7, 3, 30000.0 / 1001));
        var back = ReadExact(Fcpx.Write(timeline, ExactWrite));
        Assert.Equal([1_079_999.0, 3.0], Frames(Lane(back, "0")));
        Assert.True(timeline.Tracks.Children.Count == back.Tracks.Children.Count);
    }

    [Theory]
    [InlineData("0/30000s", "division-by-zero")]
    [InlineData("1001/0s", "invalid-frame-duration")]
    [InlineData("-1001/30000s", "invalid-frame-duration")]
    [InlineData("1/200000s", "invalid-frame-duration")]
    [InlineData("30000/1001s", "invalid-frame-duration")]
    [InlineData("1.5/30s", "invalid-number")]
    [InlineData("1001", "invalid-frame-duration")]
    [InlineData("1/2/3s", "invalid-frame-duration")]
    [InlineData("1234567890123456789012/30000s", "number-out-of-range")]
    public void Bad_frame_durations_are_refused_by_name(string frameDuration, string code)
    {
        var failure = Assert.ThrowsAny<FcpxException>(() => Fcpx.ReadString(Minimal().Replace("1/25s", frameDuration), Exact));
        Assert.Equal(code, failure.Code);
    }

    [Theory]
    [InlineData("1/0s", "division-by-zero")]
    [InlineData("1.5s", "invalid-number")]
    [InlineData("1/2/3s", "invalid-time")]
    [InlineData("abc", "invalid-number")]
    [InlineData("99999999999999999999/1s", "number-out-of-range")]
    [InlineData("999999999999999999/1s", "number-out-of-range")]
    public void Bad_times_are_refused_by_name(string time, string code)
    {
        var failure = Assert.ThrowsAny<FcpxException>(() => Fcpx.ReadString(Minimal($"offset=\"0s\" duration=\"{time}\""), Exact));
        Assert.Equal(code, failure.Code);
    }

    [Fact]
    public void A_time_between_frames_is_kept_as_a_fractional_frame_count_not_truncated()
    {
        var clip = (Clip)Lane(ReadExact(Minimal("offset=\"0s\" duration=\"1/7s\"").Replace("1/25s", "1001/30000s")), "0").Children.Single();
        Assert.Equal(30000.0 / 1001 / 7, clip.SourceRange!.Value.Duration.Value, 12);
    }

    [Fact]
    public void Exact_mode_has_no_spurious_gap_where_default_mode_creates_one()
    {
        var spine = "<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" offset=\"0s\" duration=\"3003/30000s\"/><asset-clip name=\"A\" ref=\"r2\" format=\"r1\" offset=\"3003/30000s\" duration=\"3003/30000s\"/>";
        var text = Project(spine, Resources("1001/30000s"));
        var track = Lane(ReadExact(text), "0");
        Assert.Equal([3.0, 3.0], Frames(track));
        var truncating = Lane(Fcpx.AsTimeline(Fcpx.ReadString(text)), "0");
        Assert.Equal(["Clip", "Gap", "Clip"], truncating.Children.Select(child => child.GetType().Name).ToArray());
        Assert.Equal([2.0, 1.0, 2.0], Frames(truncating));
    }

    private static string HostileExactSpine(int clips)
    {
        var builder = new StringBuilder(clips * 220);
        for (var index = 0; index < clips; index++)
        {
            var denominator = 999_999_999_999_999_989L - (2L * index);
            var offset = 900_000_000_000_000_000L - (7L * index);
            var start = 899_999_999_999_999_000L + index;
            var length = 100_000_000_000_000_001L + index;
            builder.Append("<asset-clip name=\"c").Append(index).Append("\" ref=\"r2\" format=\"r1\" offset=\"")
                .Append(offset).Append('/').Append(denominator).Append("s\" start=\"")
                .Append(start).Append('/').Append(denominator).Append("s\" duration=\"")
                .Append(length).Append('/').Append(denominator).Append("s\"/>");
        }

        return builder.ToString();
    }

    [Fact]
    public void A_hundred_thousand_clips_with_eighteen_digit_rationals_read_in_bounded_time_and_memory_with_bounded_gaps()
    {
        var document = Project(HostileExactSpine(100_000), Resources("1001/30000s"));
        var options = new FcpxReadOptions { ExactRates = true, MaxBytes = 64L * 1024 * 1024, MaxFrames = 1_000_000 };
        GC.Collect();
        var allocatedBefore = GC.GetTotalAllocatedBytes(true);
        var clock = Stopwatch.StartNew();
        var timeline = Fcpx.AsTimeline(Fcpx.ReadString(document, options));
        clock.Stop();
        var allocated = GC.GetTotalAllocatedBytes(true) - allocatedBefore;
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(120), $"took {clock.Elapsed}");
        Assert.True(allocated < 6L * 1024 * 1024 * 1024, $"allocated {allocated} bytes");
        Assert.Equal(100_000, timeline.FindClips().Count());
        var gaps = timeline.Tracks.Children.Cast<Track>().SelectMany(track => track.Children).OfType<Gap>().ToList();
        Assert.NotEmpty(gaps);
        Assert.All(gaps, gap => Assert.InRange(Math.Abs(gap.SourceRange!.Value.Duration.Value), 0, options.MaxFrames));
    }
}

internal static class TimelineExtensions
{
    internal static RationalTime Duration(this Timeline timeline) => timeline.Tracks.Duration;

}
