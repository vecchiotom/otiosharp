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
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        var error = Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(text, options));
        clock.Stop();
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(120), $"took {clock.Elapsed}");
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore < 1_500_000_000L, "allocated too much managed memory");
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
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(EdlLimit.MaxCommentLinesPerEvent, Assert.Throws<EdlParseException>(() => Cmx3600.ReadString(text)).Limit);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore < 64L * 1024 * 1024);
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

    private static Timeline TimelineOfClips(int count)
    {
        var track = new Track { Name = "V" };
        for (var index = 0; index < count; index++)
        {
            track.Children.Add(MakeShortClip(index));
        }

        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add(track);
        return timeline;
    }

    private static TimeSpan WriteTime(int count)
    {
        var timeline = TimelineOfClips(count);
        var clock = Stopwatch.StartNew();
        var text = Cmx3600.Write(timeline);
        clock.Stop();
        Assert.Equal(count, text.Split('\n').Count(line => line.Contains(" V     C ", StringComparison.Ordinal)));
        return clock.Elapsed;
    }

    [Fact]
    public void Writing_a_large_single_track_scales_linearly()
    {
        _ = WriteTime(500);
        var small = WriteTime(2_500);
        var large = WriteTime(10_000);
        Assert.True(large.TotalSeconds < small.TotalSeconds * 9 + 0.5, $"2,500 clips took {small}, 10,000 took {large}");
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

    private static Timeline MixedRateTimeline(int count, int distinctRates = 17)
    {
        var track = new Track { Name = "V" };
        for (var index = 0; index < count; index++)
        {
            var rate = 24 + (index % distinctRates);
            track.Children.Add(TestSupport.MakeClip("clip" + index, "/media/clip.mov", 0, rate, null, rate));
        }

        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add(track);
        return timeline;
    }

    [Fact]
    public void A_mixed_rate_track_above_the_fallback_limit_is_refused_and_below_it_is_written()
    {
        var small = MixedRateTimeline(40);
        Assert.Contains("040  ", Cmx3600.Write(small, new Cmx3600WriteOptions { MaxFallbackChildren = 40, Rate = 24 }), StringComparison.Ordinal);
        var error = Assert.Throws<EdlNotSupportedException>(() => Cmx3600.Write(small, new Cmx3600WriteOptions { MaxFallbackChildren = 39, Rate = 24 }));
        Assert.Contains("MaxFallbackChildren", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => Cmx3600.Write(small, new Cmx3600WriteOptions { MaxFallbackChildren = 0 }));
    }

    [Fact]
    public void The_mixed_rate_fallback_at_its_default_limit_finishes_quickly()
    {
        var timeline = MixedRateTimeline(5_000);
        var clock = Stopwatch.StartNew();
        _ = Cmx3600.Write(timeline, new Cmx3600WriteOptions { Rate = 24 });
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), clock.Elapsed.ToString());
    }

    [Fact]
    public void The_fast_record_range_matches_the_native_range_with_a_track_offset_and_a_leading_gap()
    {
        var track = new Track { Name = "V", SourceRange = TestSupport.Range(10, 100) };
        track.Children.Add(new Gap { SourceRange = TestSupport.Range(0, 5) });
        track.Children.Add(MakeShortClip(0));
        track.Children.Add(MakeShortClip(1));
        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add(track);
        var ranges = RecordRanges.TryCreate(timeline.Tracks, track);
        Assert.NotNull(ranges);
        for (var index = 0; index < track.Children.Count; index++)
        {
            var item = (Item)track.Children[index];
            Assert.Equal(Items.RangeInStack(item, timeline.Tracks), ranges!.Of(item, index));
        }
    }

    [Fact]
    public void A_track_with_more_than_sixteen_rates_has_no_fast_index()
    {
        var timeline = MixedRateTimeline(40);
        Assert.Null(RecordRanges.TryCreate(timeline.Tracks, (Track)timeline.Tracks.Children[0]));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(16)]
    public void The_fast_record_range_matches_the_native_range_for_mixed_rates_and_transitions(int distinctRates)
    {
        var timeline = MixedRateTimeline(48, distinctRates);
        var track = (Track)timeline.Tracks.Children[0];
        track.Children.Insert(5, TestSupport.MakeTransition(2, 3));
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

    [Fact]
    public void A_track_with_few_rates_takes_the_fast_index_at_any_size()
    {
        var timeline = MixedRateTimeline(6_000, 3);
        var clock = Stopwatch.StartNew();
        _ = Cmx3600.Write(timeline, new Cmx3600WriteOptions { Rate = 24 });
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), clock.Elapsed.ToString());
    }

    [Fact]
    public void A_long_destination_clip_name_is_charged_for_every_copy()
    {
        var text = "001  AX       AA/V  C        0 1 0 1\n* TO CLIP NAME: " + new string('n', 8_000) + "\n";
        Assert.Equal(EdlLimit.MaxObjects, ReadRefused(text, new Cmx3600ReadOptions { MaxObjects = 60 }).Limit);
        _ = Cmx3600.ReadString(text, new Cmx3600ReadOptions { MaxObjects = 400 });
    }

    [Fact]
    public void Invalid_utf8_is_refused_by_every_entry_point_unless_replacement_is_chosen()
    {
        var bytes = new byte[] { 0x54, 0x49, 0x54, 0x4C, 0x45, 0x3A, 0x20, 0xFF, 0xFE, 0x41, 0x0A };
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, bytes);
            Assert.Equal(EdlLimit.InvalidText, Assert.Throws<EdlParseException>(() => Cmx3600.ReadFile(path)).Limit);
            Assert.Equal(EdlLimit.InvalidText, Assert.Throws<EdlParseException>(() => Cmx3600.ReadStream(new MemoryStream(bytes))).Limit);
            Assert.Equal(EdlLimit.InvalidText, Assert.Throws<EdlParseException>(() => Cmx3600.ReadString("TITLE: \ud800\n")).Limit);
            var replace = new Cmx3600ReadOptions { InvalidBytes = EdlInvalidBytes.Replace };
            Assert.Contains('\ufffd', Cmx3600.ReadFile(path, replace).Name);
            Assert.Contains('\ufffd', Cmx3600.ReadStream(new MemoryStream(bytes), replace).Name);
            Assert.Equal("\ufffd", Cmx3600.ReadString("TITLE: \ud800\n", replace).Name);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("utf-8-bom")]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    [InlineData("utf-32le")]
    [InlineData("utf-32be")]
    public void Valid_text_with_a_byte_order_mark_is_read(string kind)
    {
        var text = "TITLE: caf\u00e9\n";
        var bytes = kind switch
        {
            "utf-8-bom" => new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(text)).ToArray(),
            "utf-16le" => new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(text)).ToArray(),
            "utf-16be" => new byte[] { 0xFE, 0xFF }.Concat(Encoding.BigEndianUnicode.GetBytes(text)).ToArray(),
            "utf-32be" => new byte[] { 0, 0, 0xFE, 0xFF }.Concat(new UTF32Encoding(true, false).GetBytes(text)).ToArray(),
            _ => new byte[] { 0xFF, 0xFE, 0, 0 }.Concat(Encoding.UTF32.GetBytes(text)).ToArray(),
        };
        Assert.Equal("caf\u00e9", Cmx3600.ReadStream(new MemoryStream(bytes)).Name);
    }

    private static bool IsDisposed(OtioObject item)
    {
        try
        {
            _ = item.SchemaName;
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private static List<OtioObject> ObserveRead(string text)
    {
        var seen = new List<OtioObject>();
        OwnedObjects.Probe = seen;
        try
        {
            try
            {
                _ = Cmx3600.ReadString(text);
            }
            catch (EdlParseException)
            {
            }
        }
        finally
        {
            OwnedObjects.Probe = null;
        }

        return seen;
    }

    [Fact]
    public void A_failed_read_releases_every_wrapper_it_created()
    {
        var text = "000  AX       AA/V  C        0 1 0 1\n001  AX       AA/V  C        0 1 1 2\n001  AX       AA/V  D    001 0 1 1 2\n* LOC: 00:00:00:00 RED a\n* note\n002  AX       AA/V  X        0 1 0 1\n";
        var seen = ObserveRead(text);
        Assert.True(seen.Count > 10);
        Assert.All(seen, item => Assert.True(IsDisposed(item), item.GetType().Name));
    }

    [Fact]
    public void A_successful_read_releases_everything_except_the_timeline()
    {
        var text = "000  AX       AA/V  C        0 1 0 1\n001  AX       AA/V  C        0 1 1 2\n001  AX       AA/V  D    001 0 1 1 2\n";
        var seen = ObserveRead(text);
        Assert.True(seen.Count > 10);
        Assert.IsType<Timeline>(Assert.Single(seen, item => !IsDisposed(item)));
    }

    [Fact]
    public void Invalid_text_is_refused_through_a_reader_and_in_wide_encodings()
    {
        Assert.Equal(EdlLimit.InvalidText, Assert.Throws<EdlParseException>(() => Cmx3600.Read(new StringReader("TITLE: \udc00\n"))).Limit);
        var utf16 = new byte[] { 0xFF, 0xFE, 0x41, 0x00, 0x00, 0xD8, 0x42, 0x00 };
        var utf32 = new byte[] { 0xFF, 0xFE, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF };
        Assert.Equal(EdlLimit.InvalidText, Assert.Throws<EdlParseException>(() => Cmx3600.ReadStream(new MemoryStream(utf16))).Limit);
        Assert.Equal(EdlLimit.InvalidText, Assert.Throws<EdlParseException>(() => Cmx3600.ReadStream(new MemoryStream(utf32))).Limit);
    }
}
