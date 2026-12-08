using Xunit;
using static OtioSharp.Adapters.Fcpx.Tests.TestSupport;

namespace OtioSharp.Adapters.Fcpx.Tests;

[CollectionDefinition("Serial writer differential", DisableParallelization = true)]
public sealed class SerialWriterDifferentialCollection;

public sealed class UnixTheoryAttribute : TheoryAttribute
{
    public UnixTheoryAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Unix permissions only.";
        }
    }
}

[Collection("Serial writer differential")]
public class WriterBudgetTests
{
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

    private static long WorkOf(Timeline timeline)
    {
        var writer = new FcpxWriter(timeline, new FcpxWriteOptions { MaxWork = long.MaxValue });
        writer.ToXml();
        return writer.Work;
    }

    [Fact]
    public void Writing_work_grows_in_proportion_to_the_number_of_items()
    {
        var small = WorkOf(UnsortedParentsTimeline(2_500, 3_000));
        var large = WorkOf(UnsortedParentsTimeline(10_000, 12_000));
        Assert.True(large <= small * 5, $"Work grew from {small} to {large} for four times the items.");
        var writer = new FcpxWriter(UnsortedParentsTimeline(2_000, 2_000), new FcpxWriteOptions { MaxWork = long.MaxValue });
        writer.ToXml();
        Assert.Equal(0, writer.NativeLookups);
    }

    [Fact]
    public void A_track_with_more_than_sixteen_frame_rates_falls_back_to_the_native_range()
    {
        var track = new Track { Name = "V", Kind = "Video" };
        for (var index = 0; index < 20; index++)
        {
            track.Children.Add(new Gap { SourceRange = Range(0, 24, 20 + index) });
        }

        var writer = new FcpxWriter(track, FcpxWriteOptions.Default);
        Assert.All(writer.ChildrenWithStarts(track), entry => Assert.Null(entry.Start));
    }

    [Fact]
    public void A_wide_track_with_a_source_range_and_mixed_rates_is_written_without_native_lookups_per_item()
    {
        var track = new Track { Name = "V", Kind = "Video", SourceRange = Range(10, 1_000_000) };
        for (var index = 0; index < 20_000; index++)
        {
            track.Children.Add(new Gap { SourceRange = Range(0, 24, index % 2 == 0 ? 24 : 23.976) });
        }

        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add(track);
        var writer = new FcpxWriter(timeline, FcpxWriteOptions.Default);
        writer.ToXml();
        Assert.Equal(0, writer.NativeLookups);
        Assert.True(writer.Work < 1_000_000, $"Work was {writer.Work}.");
    }

    private static Timeline NestedNamesTimeline(int clips, int nameLength, int depth)
    {
        var innerTrack = new Track { Name = "V", Kind = "Video" };
        for (var index = 0; index < clips; index++)
        {
            innerTrack.Children.Add(MakeClip(new string((char)('a' + index % 20), nameLength), "file:///a" + index + ".mov", 0, 24));
        }

        Composable inner = innerTrack;
        Stack? stack = null;
        for (var level = 0; level < depth; level++)
        {
            stack = new Stack { Name = "s" + level, SourceRange = Range(0, 24) };
            stack.Children.Add((Track)inner);
            var track = new Track { Name = "V", Kind = "Video" };
            track.Children.Add(stack);
            inner = track;
        }

        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add((Track)inner);
        return timeline;
    }

    [Fact]
    public void Output_is_charged_for_every_time_an_item_is_written()
    {
        var shallow = new FcpxWriter(NestedNamesTimeline(4, 10_000, 2), new FcpxWriteOptions { MaxWork = long.MaxValue });
        shallow.ToXml();
        var deep = new FcpxWriter(NestedNamesTimeline(4, 10_000, 12), new FcpxWriteOptions { MaxWork = long.MaxValue });
        deep.ToXml();
        Assert.True(deep.OutputChars > shallow.OutputChars * 3, $"Output charged {shallow.OutputChars} then {deep.OutputChars}.");
    }

    [Fact]
    public void A_deeply_nested_timeline_with_long_names_is_refused_by_the_output_limit()
    {
        var timeline = NestedNamesTimeline(8, 100_000, 40);
        var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxOutputChars = 10_000_000 }));
        Assert.Equal("output-limit-exceeded", failure.Code);
    }

    [Fact]
    public void The_output_limit_is_enforced_and_validated()
    {
        var timeline = NestedNamesTimeline(4, 1_000, 5);
        var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxOutputChars = 10_000 }));
        Assert.Equal("output-limit-exceeded", failure.Code);
        Assert.Throws<ArgumentOutOfRangeException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxOutputChars = 0 }));
        Assert.Equal(64L * 1024 * 1024, FcpxWriteOptions.Default.MaxOutputChars);
    }

    [Fact]
    public void The_work_limit_stops_a_write_and_is_validated()
    {
        var timeline = UnsortedParentsTimeline(500, 500);
        Assert.Equal("work-limit-exceeded", Assert.Throws<FcpxLimitException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxWork = 100 })).Code);
        Assert.Throws<ArgumentOutOfRangeException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxWork = 0 }));
        Assert.Equal(10_000_000L, FcpxWriteOptions.Default.MaxWork);
    }

    [Fact]
    public void The_parent_lookup_returns_the_first_covering_candidate_for_random_candidates()
    {
        var random = new Random(7);
        for (var round = 0; round < 200; round++)
        {
            var count = random.Next(1, 40);
            var candidates = new List<(RationalTime Offset, RationalTime Total)>();
            for (var index = 0; index < count; index++)
            {
                var offset = random.Next(0, 30);
                var length = random.Next(-2, 12);
                candidates.Add((Frames(offset), Frames(offset + length)));
            }

            var cover = FcpxWriter.FirstCover.Build(candidates);
            for (var time = -2; time < 45; time++)
            {
                var at = Frames(time);
                int? expected = null;
                for (var index = 0; index < candidates.Count && expected is null; index++)
                {
                    if (!(candidates[index].Offset > at) && candidates[index].Total > at)
                    {
                        expected = index;
                    }
                }

                Assert.Equal(expected, cover.Find(at));
            }
        }
    }

    [Fact]
    public void Cached_child_starts_equal_the_native_range_in_parent_for_random_tracks()
    {
        var random = new Random(11);
        for (var round = 0; round < 400; round++)
        {
            var mixedRates = round % 3 == 0;
            var manyRates = round % 7 == 0;
            var track = new Track { Name = "T", Kind = "Video" };
            var trimmed = round % 5 == 1;
            if (trimmed)
            {
                track.SourceRange = Range(random.Next(0, 40), random.Next(1, 200));
            }

            for (var index = 0; index < random.Next(1, 25); index++)
            {
                var rate = manyRates ? 20.0 + random.Next(0, 20) : mixedRates ? new[] { 24.0, 25.0, 23.976, 29.97, 30.0 }[random.Next(5)] : 24.0;
                switch (random.Next(4))
                {
                    case 0:
                        track.Children.Add(MakeClip("c" + index, "file:///a.mov", 0, random.Next(1, 100), rate));
                        break;
                    case 1:
                        track.Children.Add(new Gap { SourceRange = Range(0, random.Next(0, 4) == 0 ? 0 : random.Next(-3, 100) + random.Next(0, 4) * 0.25 + (random.Next(0, 9) == 0 ? 1e12 : 0), rate) });
                        break;
                    case 2:
                        if (index > 0)
                        {
                            track.Children.Add(new Transition { InOffset = Frames(random.Next(0, 5), rate), OutOffset = Frames(random.Next(0, 5), rate) });
                        }

                        break;
                    default:
                        var inner = new Track { Name = "I", Kind = "Video" };
                        inner.Children.Add(new Gap { SourceRange = Range(0, random.Next(1, 50), rate) });
                        var stack = new Stack { Name = "s" };
                        stack.Children.Add(inner);
                        track.Children.Add(stack);
                        break;
                }
            }

            var writer = new FcpxWriter(track, FcpxWriteOptions.Default);
            foreach (var (child, start) in writer.ChildrenWithStarts(track))
            {
                if (child is not Item item)
                {
                    continue;
                }

                TimeRange? native = null;
                try
                {
                    native = item.TrimmedRangeInParent;
                }
                catch (OtioException)
                {
                }

                if (manyRates && start is null)
                {
                    continue;
                }

                if (start is null)
                {
                    Assert.True(trimmed || manyRates || mixedRates);
                    continue;
                }

                if (native is { } range)
                {
                    Assert.Equal(range.StartTime.Value, start.Value.Value);
                    Assert.Equal(range.StartTime.Rate, start.Value.Rate);
                }
                else
                {
                    Assert.True(start is null);
                }
            }
        }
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
        var declarations = string.Join(" ", Enumerable.Range(0, 150).Select(index => $"xmlns:p{index}=\"urn:{index}\""));
        var document = Minimal().Replace("<fcpxml version=\"1.8\">", "<fcpxml version=\"1.8\" " + declarations + ">");
        Assert.NotNull(Fcpx.ReadString(Minimal(), new FcpxReadOptions { MaxAttributes = 100 }));
        var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(document, new FcpxReadOptions { MaxAttributes = 100 }));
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

    [Fact]
    public void Namespace_uris_count_toward_the_distinct_name_limit_on_their_own()
    {
        var declarations = string.Concat(Enumerable.Range(0, 150).Select(index => $"<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" offset=\"{index}s\" duration=\"1s\" xmlns:p=\"urn:{index}\"/>"));
        var document = Project(declarations, Resources());
        var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(document, new FcpxReadOptions { MaxDistinctNames = 100 }));
        Assert.Equal("too-many-names", failure.Code);
    }

    [Fact]
    public void Namespace_prefixes_and_uris_count_toward_the_distinct_name_limit()
    {
        var declarations = string.Concat(Enumerable.Range(0, 150).Select(index => $"<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" offset=\"{index}s\" duration=\"1s\" xmlns:p{index}=\"urn:{index}\"/>"));
        var document = Project(declarations, Resources());
        var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(document, new FcpxReadOptions { MaxDistinctNames = 100 }));
        Assert.Equal("too-many-names", failure.Code);
    }

    private static Timeline NamedClipTimeline(string name, int depth)
    {
        var inner = NestedNamesTimeline(1, 1, depth);
        var clip = inner.FindClips().Single();
        clip.Name = name;
        return inner;
    }

    [Theory]
    [InlineData('&')]
    [InlineData('<')]
    [InlineData('"')]
    [InlineData('\t')]
    public void Escaped_characters_count_at_their_written_size(char special)
    {
        var plain = NamedClipTimeline(new string('x', 20_000), 3);
        var escaped = NamedClipTimeline(new string(special, 20_000), 3);
        var plainLength = Fcpx.Write(plain).Length;
        var limit = new FcpxWriteOptions { MaxOutputChars = plainLength * 2L };
        Assert.NotEmpty(Fcpx.Write(plain, limit));
        var meter = new FcpxWriter(escaped, new FcpxWriteOptions { MaxOutputChars = long.MaxValue });
        meter.ToXml();
        Assert.True(meter.OutputChars < limit.MaxOutputChars, "The early estimate alone must not refuse it.");
        Assert.Equal("output-limit-exceeded", Assert.Throws<FcpxLimitException>(() => Fcpx.Write(escaped, limit)).Code);
    }

    [Theory]
    [InlineData('"')]
    [InlineData('&')]
    [InlineData('<')]
    [InlineData('\t')]
    public void Escaped_names_at_default_options_are_refused_without_exhausting_memory(char special)
    {
        var timeline = NestedNamesTimeline(6, 1_000_000, 8);
        foreach (var clip in timeline.FindClips())
        {
            clip.Name = new string(special, 1_000_000);
        }

        var before = GC.GetTotalAllocatedBytes(true);
        Assert.Equal("output-limit-exceeded", Assert.Throws<FcpxLimitException>(() => Fcpx.Write(timeline)).Code);
        Assert.True(GC.GetTotalAllocatedBytes(true) - before < 2L * 1024 * 1024 * 1024, "Allocated too much.");
    }

    [Fact]
    public void Writing_to_a_file_streams_the_same_text_and_leaves_nothing_when_refused()
    {
        var timeline = NamedClipTimeline("a&b", 3);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".fcpxml");
        try
        {
            Fcpx.WriteFile(timeline, path);
            Assert.Equal(Fcpx.Write(timeline), File.ReadAllText(path));
            File.Delete(path);
            Assert.Throws<FcpxLimitException>(() => Fcpx.WriteFile(timeline, path, new FcpxWriteOptions { MaxOutputChars = 50 }));
            Assert.False(File.Exists(path));
            Assert.Empty(Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*.tmp"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(4242)]
    [InlineData(7)]
    public void Trimmed_starts_have_the_same_nullness_and_value_as_native_for_odd_durations(int seed)
    {
        var random = new Random(seed);
        var rates = new[] { 24.0, 25.0, 23.976, 30.0 };
        var divergences = 0;
        var firstDivergence = string.Empty;
        var fallbacks = 0;
        var items = 0;
        for (var round = 0; round < 1500; round++)
        {
            var rate = rates[random.Next(rates.Length)];
            var track = new Track { Name = "T", Kind = "Video", SourceRange = Range(random.Next(-5, 30) + random.Next(0, 3) * 0.5, random.Next(0, 60), rate) };
            for (var index = 0; index < random.Next(1, 8); index++)
            {
                var childRate = rates[random.Next(rates.Length)];
                track.Children.Add(new Gap { SourceRange = Range(0, random.Next(-6, 40) + random.Next(0, 4) * 0.25, childRate) });
            }

            var writer = new FcpxWriter(track, FcpxWriteOptions.Default);
            foreach (var (child, start) in writer.ChildrenWithStarts(track))
            {
                TimeRange? native = null;
                try
                {
                    native = ((Item)child).TrimmedRangeInParent;
                }
                catch (OtioException)
                {
                }

                if (native is not null)
                {
                    items++;
                }

                if (start is null)
                {
                    if (native is not null)
                    {
                        fallbacks++;
                    }

                    continue;
                }

                if (native is not { } range || Math.Abs(range.StartTime.Value - start.Value.Value) > 1e-12 * (1 + Math.Abs(range.StartTime.Value)) || range.StartTime.Rate != start.Value.Rate)
                {
                    divergences++;
                    if (firstDivergence.Length == 0)
                    {
                        firstDivergence = DescribeDivergence(seed, round, track, (Item)child, start, native);
                    }
                }
            }
            GC.KeepAlive(track);
        }

        Assert.True(divergences == 0, $"{divergences} divergences; first: {firstDivergence}");
        Assert.True(fallbacks * 10 < items, $"{fallbacks} of {items} items fell back to the native lookup.");
    }

    private static string Bits(double value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "[" + BitConverter.DoubleToInt64Bits(value).ToString("X16") + "]";

    private static string Describe(RationalTime time) => $"{Bits(time.Value)}@{Bits(time.Rate)}";

    private static string DescribeDivergence(int seed, int round, Track track, Item item, RationalTime? fast, TimeRange? native)
    {
        var children = string.Join(", ", track.Children.OfType<Item>().Select(child => Describe(child.Duration)));
        var trim = track.SourceRange is { } range ? Describe(range.StartTime) + " + " + Describe(range.Duration) : "none";
        return $"seed {seed} round {round}; trim {trim}; child durations [{children}]; item duration {Describe(item.Duration)}; fast {(fast is { } f ? Describe(f) : "null")}; native {(native is { } n ? Describe(n.StartTime) : "null")}";
    }

    private static string TemporaryDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    [Fact]
    public void A_write_refused_by_the_counting_writer_leaves_the_destination_and_the_directory_unchanged()
    {
        var timeline = NamedClipTimeline(new string('&', 20_000), 3);
        var meter = new FcpxWriter(timeline, new FcpxWriteOptions { MaxOutputChars = long.MaxValue });
        meter.ToXml();
        var limit = new FcpxWriteOptions { MaxOutputChars = meter.OutputChars + 1 };
        var directory = TemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "out.fcpxml");
            File.WriteAllText(path, "original");
            var failure = Assert.Throws<FcpxLimitException>(() => Fcpx.WriteFile(timeline, path, limit));
            Assert.Equal("output-limit-exceeded", failure.Code);
            Assert.True(new FcpxWriter(timeline, new FcpxWriteOptions { MaxOutputChars = long.MaxValue }).ToXml().Length > limit.MaxOutputChars, "The early estimate must pass and the written text must not.");
            Assert.Equal("original", File.ReadAllText(path));
            Assert.Equal([path], Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void WriteFile_keeps_the_permissions_of_the_file_it_replaces_and_uses_a_short_temporary_name()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = TemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, new string('n', 200) + ".fcpxml");
            File.WriteAllText(path, "original");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Fcpx.WriteFile(NamedClipTimeline("a", 1), path);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            Assert.StartsWith("<?xml", File.ReadAllText(path));
            var fresh = Path.Combine(directory, "fresh.fcpxml");
            Fcpx.WriteFile(NamedClipTimeline("a", 1), fresh);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(fresh));
            Assert.Equal(2, Directory.GetFiles(directory).Length);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [UnixTheory]
    [InlineData(0x9ED, 0x1ED, false)]
    [InlineData(0x1FF, 0x1ED, false)]
    [InlineData(0x5ED, 0x1ED, false)]
    [InlineData(0x180, 0x180, false)]
    [InlineData(0x1B4, 0x1A4, false)]
    [InlineData(0x9ED, 0x180, true)]
    [InlineData(0x1B6, 0x180, true)]
    public void WriteFile_masks_the_mode_it_copies_and_never_reads_it_through_a_link(int destinationMode, int expectedMode, bool viaLink)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = TemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "out.fcpxml");
            var real = viaLink ? Path.Combine(directory, "real.fcpxml") : path;
            File.WriteAllText(real, "original");
            File.SetUnixFileMode(real, (UnixFileMode)destinationMode);
            if (viaLink)
            {
                File.CreateSymbolicLink(path, real);
            }

            Fcpx.WriteFile(NamedClipTimeline("a", 1), path);
            Assert.Equal((UnixFileMode)expectedMode, File.GetUnixFileMode(path));
            Assert.Null(new FileInfo(path).LinkTarget);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
