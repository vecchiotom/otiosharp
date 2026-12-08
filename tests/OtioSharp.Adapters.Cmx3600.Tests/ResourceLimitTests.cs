using System.Diagnostics;
using System.Text;
using Xunit;

namespace OtioSharp.Adapters.Cmx3600.Tests;

public class ResourceLimitTests
{
    private const string SplitHeader =
        "SPLIT AUDIO DELAY=00:00:00:01\n"
        + "001  AX       AA/V  C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        + "002  AX       AA/V  C        00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n";

    private static string Repeat(string head, string line, int bytes)
    {
        var text = new StringBuilder(head, bytes + line.Length);
        while (text.Length < bytes)
        {
            text.Append(line);
        }

        return text.ToString();
    }

    private static string EventsWithComments(int events, int linesPerEvent, string line, string channel = "AA/V")
    {
        var text = new StringBuilder();
        for (var index = 0; index < events; index++)
        {
            text.Append($"{index + 1:D6}  AX       {channel}  C        0 1 {index} {index + 1}\n");
            for (var comment = 0; comment < linesPerEvent; comment++)
            {
                text.Append(line);
            }
        }

        return text.ToString();
    }

    private static EdlParseException ReadRefused(string text, Cmx3600ReadOptions? options = null)
    {
        var allocatedBefore = GC.GetTotalAllocatedBytes(true);
        var clock = Stopwatch.StartNew();
        var error = Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(text, options));
        clock.Stop();
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed}");
        Assert.True(GC.GetTotalAllocatedBytes(true) - allocatedBefore < 1_500_000_000L, "allocated too much managed memory");
        return error;
    }

    [Fact]
    public void A_flood_of_locators_in_one_split_event_is_refused_at_default_options()
    {
        var text = Repeat(SplitHeader, "LOC 00:00:00:00 R\n", 8 * 1024 * 1024);
        Assert.Equal(EdlLimit.MaxMarkersPerEvent, ReadRefused(text).Limit);
    }

    [Fact]
    public void Locators_spread_over_many_events_are_refused_by_the_total_marker_limit()
    {
        var text = EventsWithComments(400, 5_000, "LOC 00:00:00:00 R\n", "V");
        Assert.Equal(EdlLimit.MaxMarkers, ReadRefused(text).Limit);
    }

    [Fact]
    public void Split_and_multitrack_copies_are_charged_to_the_marker_limit()
    {
        var text = new StringBuilder();
        for (var index = 0; index < 100; index++)
        {
            text.Append($"SPLIT AUDIO DELAY=00:00:00:01\n{index * 2 + 1:D6}  AX       AA/V  C        0 1 {index * 2} {index * 2 + 1}\n")
                .Append($"{index * 2 + 2:D6}  AX       AA/V  C        0 1 {index * 2 + 1} {index * 2 + 2}\n");
            for (var locator = 0; locator < 1_000; locator++)
            {
                text.Append("LOC 00:00:00:00 R\n");
            }
        }

        Assert.Equal(EdlLimit.MaxMarkers, ReadRefused(text.ToString()).Limit);
    }

    [Fact]
    public void A_flood_of_one_character_comments_in_one_split_event_is_refused_at_default_options()
    {
        var text = Repeat(SplitHeader, "x\n", 8 * 1024 * 1024);
        Assert.Equal(EdlLimit.MaxCommentLinesPerEvent, ReadRefused(text).Limit);
    }

    [Fact]
    public void Comments_spread_over_many_events_are_refused_by_the_total_comment_limit()
    {
        var text = EventsWithComments(300, 5_000, "x\n", "V");
        Assert.Equal(EdlLimit.MaxCommentLines, ReadRefused(text).Limit);
    }

    [Fact]
    public void Multitrack_copies_of_comments_are_charged_to_the_object_budget()
    {
        var text = Repeat(SplitHeader, "x\n", 40_000);
        var options = new Cmx3600ReadOptions { MaxObjects = 100_000 };
        Assert.Equal(EdlLimit.MaxObjects, ReadRefused(text, options).Limit);
    }

    [Fact]
    public void Multitrack_events_with_transitions_are_charged_to_the_object_budget()
    {
        var text = new StringBuilder("000000  AX       AA/V  C        0 1 0 1\n");
        for (var index = 1; index < 260_000; index++)
        {
            text.Append($"{index:D6}  AX       AA/V  C        0 1 {index} {index + 1}\n")
                .Append($"{index:D6}  AX       AA/V  D    001 0 1 {index} {index + 1}\n");
        }

        var error = ReadRefused(text.ToString());
        Assert.Equal(EdlLimit.MaxObjects, error.Limit);
    }

    [Fact]
    public void A_line_flood_is_not_copied_into_lists_before_a_limit_applies()
    {
        var text = Repeat("001  AX       V     C        0 1 0 1\n", "x\n", 32 * 1024 * 1024);
        var allocatedBefore = GC.GetTotalAllocatedBytes(true);
        Assert.Equal(EdlLimit.MaxCommentLinesPerEvent, Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(text)).Limit);
        Assert.True(GC.GetTotalAllocatedBytes(true) - allocatedBefore < 64L * 1024 * 1024);
    }

    [Fact]
    public void Limits_can_be_raised_for_trusted_input()
    {
        var text = Repeat(SplitHeader, "x\n", 200_000);
        var options = new Cmx3600ReadOptions { MaxCommentLinesPerEvent = 1_000_000, MaxCommentLines = 1_000_000 };
        var timeline = Cmx3600.ReadString(text, options);
        Assert.Equal(3, timeline.Tracks.Children.Count);
    }

    [Fact]
    public void Ordinary_multitrack_events_with_transitions_and_locators_still_read()
    {
        var text = new StringBuilder("000000  AX       AA/V  C        0 1 0 1\n");
        for (var index = 1; index < 200; index++)
        {
            text.Append($"{index:D6}  AX       AA/V  C        0 1 {index} {index + 1}\n")
                .Append($"{index:D6}  AX       AA/V  D    001 0 1 {index} {index + 1}\n")
                .Append("* LOC: 00:00:00:00 RED first\n* a note\n");
        }

        var timeline = Cmx3600.ReadString(text.ToString());
        Assert.Equal(3, timeline.Tracks.Children.Count);
        var clip = (Clip)((Track)timeline.Tracks.Children[2]).Children[^1];
        Assert.Single(clip.Markers);
    }

    [Theory]
    [InlineData("MaxCommentLines")]
    [InlineData("MaxCommentLinesPerEvent")]
    [InlineData("MaxMarkers")]
    [InlineData("MaxMarkersPerEvent")]
    [InlineData("MaxObjects")]
    public void Non_positive_limits_are_rejected(string name)
    {
        var options = name switch
        {
            "MaxCommentLines" => new Cmx3600ReadOptions { MaxCommentLines = 0 },
            "MaxCommentLinesPerEvent" => new Cmx3600ReadOptions { MaxCommentLinesPerEvent = -1 },
            "MaxMarkers" => new Cmx3600ReadOptions { MaxMarkers = 0 },
            "MaxMarkersPerEvent" => new Cmx3600ReadOptions { MaxMarkersPerEvent = 0 },
            _ => new Cmx3600ReadOptions { MaxObjects = 0 },
        };
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => Cmx3600.ReadString("TITLE: x\n", options));
        Assert.Contains(name, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_size_and_event_limits_report_their_codes()
    {
        Assert.Equal(EdlLimit.MaxBytes, Assert.Throws<EdlParseException>(() => Cmx3600.ReadString("TITLE: abc\n", new Cmx3600ReadOptions { MaxBytes = 4 })).Limit);
        var two = "001  AX       V     C        0 1 0 1\n002  AX       V     C        0 1 1 2\n";
        Assert.Equal(EdlLimit.MaxEvents, Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(two, new Cmx3600ReadOptions { MaxEvents = 1 })).Limit);
        Assert.Equal(EdlLimit.None, Assert.Throws<EdlParseException>(() => Cmx3600.ReadString("junk\n")).Limit);
    }

    [Fact]
    public void Writing_a_large_single_track_is_linear()
    {
        var track = new Track { Name = "V" };
        for (var index = 0; index < 20_000; index++)
        {
            track.Children.Add(MakeShortClip(index));
        }

        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add(track);
        var clock = Stopwatch.StartNew();
        var text = Cmx3600.Write(timeline);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"took {clock.Elapsed}");
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.Equal(20_000, text.Split('\n').Count(line => line.Contains(" V     C ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Writing_more_children_than_the_limit_is_refused()
    {
        var track = new Track { Name = "V" };
        for (var index = 0; index < 3; index++)
        {
            track.Children.Add(MakeShortClip(index));
        }

        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add(track);
        Assert.Throws<EdlNotSupportedException>(() => Cmx3600.Write(timeline, new Cmx3600WriteOptions { MaxEvents = 2 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Cmx3600.Write(timeline, new Cmx3600WriteOptions { MaxEvents = 0 }));
    }

    [Fact]
    public void The_fast_record_range_matches_the_native_range_with_transitions_and_gaps()
    {
        var track = new Track { Name = "V" };
        track.Children.Add(MakeShortClip(0));
        track.Children.Add(TestSupport.MakeTransition(2, 3));
        track.Children.Add(MakeShortClip(1));
        track.Children.Add(new Gap { SourceRange = TestSupport.Range(0, 7) });
        track.Children.Add(MakeShortClip(2));
        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add(track);
        var ranges = RecordRanges.TryCreate(timeline.Tracks, track);
        Assert.NotNull(ranges);
        for (var index = 0; index < track.Children.Count; index++)
        {
            if (track.Children[index] is Item item)
            {
                Assert.Equal(Items.RangeInStack(item, timeline.Tracks), ranges!.Of(item, index));
            }
        }
    }

    private static Clip MakeShortClip(int index) =>
        TestSupport.MakeClip("clip" + index, "/media/clip.mov", 0, 24);
}
