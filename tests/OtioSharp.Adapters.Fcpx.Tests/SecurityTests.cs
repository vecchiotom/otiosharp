using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;
using static OtioSharp.Adapters.Fcpx.Tests.TestSupport;

namespace OtioSharp.Adapters.Fcpx.Tests;

public class SecurityTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    private static T Timed<T>(Func<T> action)
    {
        var watch = Stopwatch.StartNew();
        var result = action();
        Assert.True(watch.Elapsed < Generous, $"Took {watch.Elapsed}.");
        return result;
    }

    private static FcpxException Refused(Action action)
    {
        var watch = Stopwatch.StartNew();
        var failure = Assert.ThrowsAny<FcpxException>(action);
        Assert.True(watch.Elapsed < Generous, $"Took {watch.Elapsed}.");
        return failure;
    }

    private static string BillionLaughs()
    {
        var builder = new StringBuilder("<?xml version=\"1.0\"?>\n<!DOCTYPE fcpxml [\n<!ENTITY lol0 \"lol\">\n");
        for (var level = 1; level <= 9; level++)
        {
            builder.Append($"<!ENTITY lol{level} \"{string.Concat(Enumerable.Repeat($"&lol{level - 1};", 10))}\">\n");
        }

        return builder.Append("]>\n<fcpxml version=\"1.8\"><resources/><project name=\"&lol9;\"/></fcpxml>").ToString();
    }

    [Fact]
    public void A_billion_laughs_document_is_refused_without_expanding_anything()
    {
        var failure = Refused(() => Fcpx.ReadString(BillionLaughs()));
        Assert.IsType<FcpxSecurityException>(failure);
        Assert.Equal("dtd-refused", failure.Code);
    }

    [Fact]
    public void An_external_file_entity_is_refused_and_its_content_never_surfaces()
    {
        var secret = Path.Combine(Path.GetTempPath(), "fcpx-secret-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(secret, "TOP-SECRET-MARKER-4711");
        try
        {
            var uri = new Uri(secret).AbsoluteUri;
            var text = $"<?xml version=\"1.0\"?>\n<!DOCTYPE fcpxml [<!ENTITY xxe SYSTEM \"{uri}\">]>\n<fcpxml version=\"1.8\"><project name=\"&xxe;\"/></fcpxml>";
            var failure = Refused(() => Fcpx.ReadString(text));
            Assert.Equal("dtd-refused", failure.Code);
            Assert.DoesNotContain("TOP-SECRET-MARKER-4711", failure.ToString());
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            Assert.Equal("dtd-refused", Refused(() => Fcpx.ReadStream(stream)).Code);
            var file = Path.Combine(Path.GetTempPath(), "fcpx-xxe-" + Guid.NewGuid().ToString("N") + ".fcpxml");
            File.WriteAllText(file, text);
            try
            {
                Assert.Equal("dtd-refused", Refused(() => Fcpx.ReadFile(file)).Code);
            }
            finally
            {
                File.Delete(file);
            }
        }
        finally
        {
            File.Delete(secret);
        }
    }

    [Fact]
    public void The_passwd_file_is_not_read_through_an_entity()
    {
        var text = "<?xml version=\"1.0\"?>\n<!DOCTYPE fcpxml [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]>\n<fcpxml><project name=\"&xxe;\"/></fcpxml>";
        var failure = Refused(() => Fcpx.ReadString(text));
        Assert.Equal("dtd-refused", failure.Code);
        Assert.DoesNotContain("root:", failure.ToString());
    }

    [Theory]
    [InlineData("<!DOCTYPE fcpxml SYSTEM \"http://127.0.0.1:{0}/evil.dtd\">")]
    [InlineData("<!DOCTYPE fcpxml PUBLIC \"-//x//EN\" \"http://127.0.0.1:{0}/evil.dtd\">")]
    [InlineData("<!DOCTYPE fcpxml [<!ENTITY % remote SYSTEM \"http://127.0.0.1:{0}/evil.dtd\">%remote;]>")]
    [InlineData("<!DOCTYPE fcpxml [<!ENTITY x SYSTEM \"http://127.0.0.1:{0}/x\">]>")]
    public void A_http_entity_or_dtd_is_refused_and_nothing_is_fetched(string doctype)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var text = "<?xml version=\"1.0\"?>\n" + string.Format(doctype, port) + "\n<fcpxml><project name=\"&x;\"/></fcpxml>";
            Assert.Equal("dtd-refused", Refused(() => Fcpx.ReadString(text)).Code);
            Thread.Sleep(300);
            Assert.False(listener.Pending(), "A connection was made to the listener.");
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void Media_urls_are_data_and_are_never_opened()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/media.mov";
            var text = Minimal().Replace("file:///media/A.mov", url);
            var timeline = Fcpx.ReadString(text);
            var reference = Assert.IsType<ExternalReference>(Fcpx.AsTimeline(timeline).FindClips().Single().MediaReference);
            Assert.Equal(url, reference.TargetUrl);
            Assert.Contains(url, Fcpx.Write(timeline));
            Thread.Sleep(300);
            Assert.False(listener.Pending(), "A connection was made to the listener.");
        }
        finally
        {
            listener.Stop();
        }
    }

    [Theory]
    [InlineData("<!DOCTYPE fcpxml [ ]>")]
    [InlineData("<!DOCTYPE  fcpxml  SYSTEM  \"x\">")]
    [InlineData("<!-- c --><!DOCTYPE fcpxml [<!ENTITY a \"b\">]>")]
    [InlineData("<?pi data?><!DOCTYPE fcpxml\n[<!ENTITY a \"b\">]>")]
    [InlineData("<!DOCTYPE>")]
    [InlineData("<!DOCTYPEfcpxml>")]
    public void Any_doctype_with_more_than_a_name_is_refused(string doctype)
    {
        var text = "<?xml version=\"1.0\"?>\n" + doctype + "\n<fcpxml version=\"1.8\"/>";
        var failure = Refused(() => Fcpx.ReadString(text));
        Assert.Equal("dtd-refused", failure.Code);
    }

    [Fact]
    public void The_doctype_check_holds_when_the_stream_delivers_one_byte_at_a_time()
    {
        var bytes = Encoding.UTF8.GetBytes(BillionLaughs());
        using var stream = new TrickleStream(bytes);
        Assert.Equal("dtd-refused", Refused(() => Fcpx.ReadStream(stream)).Code);
    }

    [Theory]
    [InlineData("<!DOCTYPE fcpxml>")]
    [InlineData("<!-- <!DOCTYPE fcpxml [ x ]> --><!DOCTYPE fcpxml>")]
    [InlineData("<?pi <!DOCTYPE x [ ?><!DOCTYPE fcpxml >")]
    public void The_plain_doctype_every_final_cut_export_has_is_accepted(string doctype)
    {
        var text = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + doctype + "\n" + Minimal().Split('\n')[2];
        Assert.IsType<Timeline>(Fcpx.ReadString(text));
    }

    [Fact]
    public void A_doctype_after_the_root_start_is_not_reached_and_the_xml_parser_rejects_it()
    {
        Assert.Equal("malformed-xml", Refused(() => Fcpx.ReadString("<fcpxml><!DOCTYPE fcpxml [<!ENTITY a \"b\">]></fcpxml>")).Code);
    }

    [Fact]
    public void An_xinclude_element_is_never_processed()
    {
        var secret = Path.Combine(Path.GetTempPath(), "fcpx-xi-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(secret, "<asset-clip name=\"LEAK\" ref=\"r2\" offset=\"0s\" duration=\"1s\" format=\"r1\"/>");
        try
        {
            var include = $"<xi:include xmlns:xi=\"http://www.w3.org/2001/XInclude\" href=\"{new Uri(secret).AbsoluteUri}\"/>";
            var text = Minimal().Replace("<spine>", "<spine>" + include);
            Assert.Equal("unsupported-element", Refused(() => Fcpx.ReadString(text)).Code);
            var result = Fcpx.ReadString(text, Drop, out var dropped);
            Assert.DoesNotContain("LEAK", result.ToJson());
            Assert.Contains("include", dropped.Single().Name);
        }
        finally
        {
            File.Delete(secret);
        }
    }

    [Fact]
    public void Deep_nesting_is_refused_quickly_without_overflowing_the_stack()
    {
        var text = "<fcpxml>" + string.Concat(Enumerable.Repeat("<a>", 100_000)) + string.Concat(Enumerable.Repeat("</a>", 100_000)) + "</fcpxml>";
        var failure = Refused(() => Fcpx.ReadString(text));
        Assert.Equal("too-deep", failure.Code);
        Assert.IsType<FcpxLimitException>(failure);
    }

    [Fact]
    public void A_huge_attribute_is_refused()
    {
        var text = "<fcpxml version=\"" + new string('x', 3 * 1024 * 1024) + "\"/>";
        Assert.Equal("attribute-too-long", Refused(() => Fcpx.ReadString(text)).Code);
    }

    [Fact]
    public void Huge_text_content_is_refused()
    {
        var text = "<fcpxml><note>" + new string('x', 3 * 1024 * 1024) + "</note></fcpxml>";
        Assert.Equal("text-too-long", Refused(() => Fcpx.ReadString(text)).Code);
    }

    [Fact]
    public void Huge_names_are_refused()
    {
        Assert.Equal("name-too-long", Refused(() => Fcpx.ReadString("<fcpxml><" + new string('n', 5000) + "/></fcpxml>")).Code);
        Assert.Equal("name-too-long", Refused(() => Fcpx.ReadString("<fcpxml " + new string('n', 5000) + "=\"1\"/>")).Code);
    }

    [Fact]
    public void Huge_element_counts_are_refused()
    {
        var text = "<fcpxml>" + string.Concat(Enumerable.Repeat("<a/>", 200_000)) + "</fcpxml>";
        Assert.Equal("too-many-elements", Refused(() => Fcpx.ReadString(text, new FcpxReadOptions { MaxElements = 1000 })).Code);
    }

    [Fact]
    public void Huge_attribute_counts_are_refused()
    {
        var wide = "<fcpxml " + string.Join(' ', Enumerable.Range(0, 5000).Select(index => $"a{index}=\"1\"")) + "/>";
        Assert.Equal("too-many-attributes", Refused(() => Fcpx.ReadString(wide)).Code);
        var many = "<fcpxml>" + string.Concat(Enumerable.Repeat("<a x=\"1\" y=\"2\"/>", 5000)) + "</fcpxml>";
        Assert.Equal("too-many-attributes", Refused(() => Fcpx.ReadString(many, new FcpxReadOptions { MaxAttributes = 1000 })).Code);
    }

    [Fact]
    public void Input_over_the_byte_limit_is_refused_before_it_is_loaded()
    {
        var text = Minimal();
        var options = new FcpxReadOptions { MaxBytes = text.Length / 2 };
        Assert.Equal("input-too-large", Refused(() => Fcpx.ReadString(text, options)).Code);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        Assert.Equal("input-too-large", Refused(() => Fcpx.ReadStream(stream, options)).Code);
        var file = Path.Combine(Path.GetTempPath(), "fcpx-big-" + Guid.NewGuid().ToString("N") + ".fcpxml");
        File.WriteAllText(file, text);
        try
        {
            Assert.Equal("input-too-large", Refused(() => Fcpx.ReadFile(file, options)).Code);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void An_endless_stream_is_cut_off_at_the_limit()
    {
        using var stream = new EndlessStream("<fcpxml><!--");
        var failure = Refused(() => Fcpx.ReadStream(stream, new FcpxReadOptions { MaxBytes = 1 << 20 }));
        Assert.Equal("input-too-large", failure.Code);
        Assert.True(stream.Produced <= (1 << 20) + 64 * 1024, $"Read {stream.Produced} bytes.");
    }

    [Fact]
    public void Invalid_bytes_and_unsupported_encodings_are_named_errors()
    {
        using var broken = new MemoryStream([.. Encoding.UTF8.GetBytes("<fcpxml a=\""), 0xC3, 0x28, .. Encoding.UTF8.GetBytes("\"/>")]);
        Assert.Equal("invalid-encoding", Refused(() => Fcpx.ReadStream(broken)).Code);
        Assert.Equal("unsupported-encoding", Refused(() => Fcpx.ReadString("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><fcpxml/>")).Code);
        Assert.Equal("malformed-xml", Refused(() => Fcpx.ReadString("<fcpxml a=\"&#1;\"/>")).Code);
    }

    [Theory]
    [InlineData("1/0s", "division-by-zero")]
    [InlineData("nan/1s", "invalid-number")]
    [InlineData("inf/1s", "invalid-number")]
    [InlineData("1e999/1s", "invalid-number")]
    [InlineData("0x10/1s", "invalid-number")]
    [InlineData("1_0/1s", "invalid-number")]
    [InlineData("s", "invalid-number")]
    [InlineData("", "invalid-number")]
    [InlineData("99999999999999999999999s", "number-out-of-range")]
    [InlineData("99999999999999999/1s", "number-out-of-range")]
    [InlineData("1000000000000000/1s", "number-out-of-range")]
    public void Hostile_time_values_are_named_errors(string value, string code)
    {
        var failure = Refused(() => Fcpx.ReadString(Minimal($"offset=\"0s\" duration=\"{value}\"")));
        Assert.Equal(code, failure.Code);
    }

    [Theory]
    [InlineData("1.5s", "invalid-number")]
    [InlineData("1e5s", "invalid-number")]
    [InlineData("1/2/3s", "invalid-time")]
    [InlineData("+-1s", "invalid-number")]
    public void Hostile_offsets_are_named_errors(string value, string code)
    {
        Assert.Equal(code, Refused(() => Fcpx.ReadString(Minimal($"offset=\"{value}\" duration=\"2s\""))).Code);
    }

    [Fact]
    public void Very_long_digit_runs_are_refused_without_building_big_numbers()
    {
        var digits = new string('9', 30_000);
        Assert.Equal("invalid-number", Refused(() => Fcpx.ReadString(Minimal($"offset=\"0s\" duration=\"{digits}s\""))).Code);
        Assert.Equal("invalid-number", Refused(() => Fcpx.ReadString(Minimal($"offset=\"0s\" duration=\"{digits}/{digits}s\""))).Code);
    }

    [Theory]
    [InlineData("1/0s")]
    [InlineData("0/25s")]
    [InlineData("25s")]
    [InlineData("-1/25s")]
    [InlineData("1/25/3s")]
    [InlineData("1/1000000000s")]
    [InlineData("2/1s")]
    [InlineData("")]
    public void Hostile_frame_durations_are_named_errors(string frameDuration)
    {
        var text = Project("<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" offset=\"0s\" duration=\"2s\"/>", Resources(frameDuration));
        Assert.IsAssignableFrom<FcpxException>(Refused(() => Fcpx.ReadString(text)));
    }

    [Fact]
    public void Missing_references_are_named_errors_not_crashes()
    {
        var text = Minimal().Replace("ref=\"r2\"", "ref=\"nope\"");
        Assert.Equal("missing-resource", Refused(() => Fcpx.ReadString(text)).Code);
        Assert.Equal("missing-attribute", Refused(() => Fcpx.ReadString(Minimal().Replace("name=\"A\" ref", "ref"))).Code);
    }

    [Fact]
    public void Many_clips_and_assets_read_in_bounded_time()
    {
        var resources = new StringBuilder("<resources><format id=\"r1\" frameDuration=\"1/25s\"/>");
        var spine = new StringBuilder();
        for (var index = 0; index < 5000; index++)
        {
            resources.Append($"<asset id=\"a{index}\" name=\"n{index}\" src=\"file:///m/{index}.mov\" start=\"0s\" duration=\"10s\" format=\"r1\"/>");
            spine.Append($"<asset-clip name=\"c{index}\" ref=\"a{index}\" format=\"r1\" offset=\"{index}s\" duration=\"1s\"/>");
        }

        resources.Append("</resources>");
        var timeline = Timed(() => (Timeline)Fcpx.ReadString(Project(spine.ToString(), resources.ToString())));
        Assert.Equal(5000, ((Track)timeline.Tracks.Children[0]).Children.Count);
    }

    [Fact]
    public void Many_distinct_lanes_read_in_bounded_time()
    {
        var spine = "<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" offset=\"0s\" duration=\"2s\">" +
            string.Concat(Enumerable.Range(1, 2000).Select(lane => $"<asset-clip name=\"C{lane}\" ref=\"r2\" format=\"r1\" lane=\"{lane}\" offset=\"0s\" duration=\"1s\"/>")) +
            "</asset-clip>";
        var timeline = Timed(() => (Timeline)Fcpx.ReadString(Project(spine, Resources())));
        Assert.Equal(2001, timeline.Tracks.Children.Count);
    }

    [Fact]
    public void Markers_multiplied_by_many_children_hit_the_object_budget_not_the_clock()
    {
        var markers = string.Concat(Enumerable.Repeat("<marker start=\"0s\" duration=\"1s\" value=\"m\"/>", 3000));
        var videos = string.Concat(Enumerable.Repeat("<video ref=\"r2\" offset=\"0s\" duration=\"1s\"/>", 3000));
        var spine = $"<clip name=\"A\" offset=\"0s\" duration=\"2s\">{videos}{markers}</clip>";
        var failure = Refused(() => Fcpx.ReadString(Project(spine, Resources()), new FcpxReadOptions { MaxObjects = 20_000 }));
        Assert.Equal("too-many-objects", failure.Code);
    }

    [Fact]
    public void Compound_clips_that_reference_each_other_are_cut_off()
    {
        var media = new StringBuilder();
        for (var index = 0; index < 40; index++)
        {
            var next = index + 1;
            media.Append($"<media id=\"m{index}\" name=\"m{index}\"><sequence format=\"r1\" duration=\"1s\"><spine>" +
                $"<ref-clip name=\"x\" ref=\"m{next}\" offset=\"0s\" duration=\"1s\"/><ref-clip name=\"y\" ref=\"m{next}\" offset=\"1s\" duration=\"1s\"/></spine></sequence></media>");
        }

        media.Append("<media id=\"m40\" name=\"leaf\"><sequence format=\"r1\" duration=\"1s\"><spine/></sequence></media>");
        var resources = Resources().Replace("</resources>", media + "</resources>");
        var spine = "<ref-clip name=\"top\" ref=\"m0\" offset=\"0s\" duration=\"2s\"/>";
        var failure = Refused(() => Fcpx.ReadString(Project(spine, resources), new FcpxReadOptions { MaxObjects = 50_000, MaxCompoundDepth = 100 }));
        Assert.Equal("too-many-objects", failure.Code);
    }

    [Fact]
    public void A_compound_clip_that_contains_itself_is_cut_off()
    {
        var media = "<media id=\"m0\" name=\"loop\"><sequence format=\"r1\" duration=\"1s\"><spine><ref-clip name=\"x\" ref=\"m0\" offset=\"0s\" duration=\"1s\"/></spine></sequence></media>";
        var resources = Resources().Replace("</resources>", media + "</resources>");
        var failure = Refused(() => Fcpx.ReadString(Project("<ref-clip name=\"top\" ref=\"m0\" offset=\"0s\" duration=\"2s\"/>", resources)));
        Assert.Equal("compound-too-deep", failure.Code);
    }

    [Fact]
    public void Many_references_to_one_asset_with_large_metadata_hit_the_work_budget()
    {
        var md = string.Concat(Enumerable.Range(0, 2000).Select(i => $"<md key=\"k{i}\" value=\"v\"/>"));
        var resources = Resources();
        var refs = string.Concat(Enumerable.Range(0, 3000).Select(i => $"<asset-clip name=\"c{i}\" ref=\"r2\" format=\"r1\" offset=\"{i}s\" duration=\"1s\"/>"));
        var text = Project(refs, resources).Replace("</fcpxml>", $"<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" duration=\"10s\"><metadata>{md}</metadata></asset-clip></fcpxml>");
        var failure = Refused(() => Fcpx.ReadString(text, new FcpxReadOptions { MaxWork = 1_000_000, MaxObjects = 10_000_000 }));
        Assert.Equal("work-limit-exceeded", failure.Code);
    }

    [Fact]
    public void Many_references_to_one_large_compound_clip_hit_the_work_budget()
    {
        var inner = string.Concat(Enumerable.Range(0, 2000).Select(i => $"<asset-clip name=\"i{i}\" ref=\"r2\" format=\"r1\" offset=\"{i}s\" duration=\"1s\"/>"));
        var media = $"<media id=\"m0\" name=\"big\"><sequence format=\"r1\" duration=\"2000s\"><spine>{inner}</spine></sequence></media>";
        var resources = Resources().Replace("</resources>", media + "</resources>");
        var refs = string.Concat(Enumerable.Range(0, 2000).Select(i => $"<ref-clip name=\"x{i}\" ref=\"m0\" offset=\"{i}s\" duration=\"1s\"/>"));
        var failure = Refused(() => Fcpx.ReadString(Project(refs, resources), new FcpxReadOptions { MaxWork = 1_000_000, MaxObjects = 100_000_000 }));
        Assert.Equal("work-limit-exceeded", failure.Code);
    }

    [Fact]
    public void Moderate_reuse_of_assets_and_compound_clips_still_reads()
    {
        var inner = string.Concat(Enumerable.Range(0, 20).Select(i => $"<asset-clip name=\"i{i}\" ref=\"r2\" format=\"r1\" offset=\"{i}s\" duration=\"1s\"/>"));
        var media = $"<media id=\"m0\" name=\"mid\"><sequence format=\"r1\" duration=\"20s\"><spine>{inner}</spine></sequence></media>";
        var resources = Resources().Replace("</resources>", media + "</resources>");
        var refs = string.Concat(Enumerable.Range(0, 20).Select(i => $"<ref-clip name=\"x{i}\" ref=\"m0\" offset=\"{i}s\" duration=\"1s\"/>"));
        Assert.IsType<Timeline>(Fcpx.ReadString(Project(refs, resources)));
    }

    [Fact]
    public void A_long_lane_in_a_compound_clip_referenced_many_times_hits_the_default_copy_budget()
    {
        var lane = new string('9', 60_000);
        var inner = $"<asset-clip name=\"i\" ref=\"r2\" format=\"r1\" offset=\"0s\" duration=\"1s\" lane=\"{lane}\"/>";
        var media = $"<media id=\"m0\" name=\"c\"><sequence format=\"r1\" duration=\"1s\"><spine>{inner}</spine></sequence></media>";
        var resources = Resources().Replace("</resources>", media + "</resources>");
        var refs = string.Concat(Enumerable.Range(0, 4000).Select(i => $"<ref-clip name=\"x{i}\" ref=\"m0\" offset=\"{i}s\" duration=\"1s\"/>"));
        var failure = Refused(() => Fcpx.ReadString(Project(refs, resources)));
        Assert.Equal("copy-limit-exceeded", failure.Code);
    }

    [Fact]
    public void One_large_url_referenced_many_times_hits_the_default_copy_budget()
    {
        var url = "file:///" + new string('u', 60_000);
        var resources = Resources().Replace("file:///media/A.mov", url);
        var refs = string.Concat(Enumerable.Range(0, 4000).Select(i => $"<asset-clip name=\"c{i}\" ref=\"r2\" format=\"r1\" offset=\"{i}s\" duration=\"1s\"/>"));
        Assert.Equal("copy-limit-exceeded", Refused(() => Fcpx.ReadString(Project(refs, resources))).Code);
    }

    [Fact]
    public void One_large_url_referenced_many_times_hits_the_copy_budget()
    {
        var url = "file:///" + new string('u', 60_000);
        var resources = Resources().Replace("file:///media/A.mov", url);
        var refs = string.Concat(Enumerable.Range(0, 5000).Select(i => $"<asset-clip name=\"c{i}\" ref=\"r2\" format=\"r1\" offset=\"{i}s\" duration=\"1s\"/>"));
        Assert.Equal("copy-limit-exceeded", Refused(() => Fcpx.ReadString(Project(refs, resources), new FcpxReadOptions { MaxCopiedChars = 20_000_000 })).Code);
    }

    [Fact]
    public void One_large_metadata_value_referenced_many_times_hits_the_copy_budget()
    {
        var md = $"<metadata><md key=\"k\" value=\"{new string('v', 60_000)}\"/></metadata>";
        var refs = string.Concat(Enumerable.Range(0, 5000).Select(i => $"<asset-clip name=\"c{i}\" ref=\"r2\" format=\"r1\" offset=\"{i}s\" duration=\"1s\"/>"));
        var text = Project(refs, Resources()).Replace("</fcpxml>", $"<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" duration=\"10s\">{md}</asset-clip></fcpxml>");
        Assert.Equal("copy-limit-exceeded", Refused(() => Fcpx.ReadString(text, new FcpxReadOptions { MaxCopiedChars = 20_000_000 })).Code);
    }

    [Fact]
    public void Defaults_are_realistic_and_max_bytes_is_capped()
    {
        Assert.Equal(64 * 1024, FcpxReadOptions.Default.MaxAttributeLength);
        Assert.Throws<ArgumentOutOfRangeException>(() => Fcpx.ReadString(Minimal(), new FcpxReadOptions { MaxBytes = long.MaxValue }));
    }

    [Fact]
    public void A_failing_caller_stream_is_a_named_error()
    {
        using var stream = new ThrowingStream();
        Assert.Equal("io-error", Refused(() => Fcpx.ReadStream(stream)).Code);
    }

    [Fact]
    public void A_disposed_or_unreadable_caller_stream_is_a_named_error()
    {
        var disposed = new MemoryStream(Encoding.UTF8.GetBytes(Minimal()));
        disposed.Dispose();
        Assert.Equal("io-error", Refused(() => Fcpx.ReadStream(disposed)).Code);
        using var writeOnly = new WriteOnlyStream();
        Assert.Equal("io-error", Refused(() => Fcpx.ReadStream(writeOnly)).Code);
        using var unreadableSeekable = new WriteOnlyStream(true);
        Assert.Equal("io-error", Refused(() => Fcpx.ReadStream(unreadableSeekable)).Code);
    }

    private sealed class WriteOnlyStream(bool seekable = false) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => seekable;

        public override bool CanWrite => true;

        public override long Length => seekable ? throw new NotSupportedException() : 0;

        public override long Position
        {
            get => 0;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
        }
    }

    private sealed class ThrowingStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("boom");

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void A_deep_chain_with_many_distinct_unknown_names_is_refused_cheaply_at_default_options()
    {
        var builder = new StringBuilder("<fcpxml>");
        for (var level = 0; level < 250; level++)
        {
            builder.Append("<spine>");
        }

        for (var index = 0; index < 5000; index++)
        {
            builder.Append("<u").Append(index).Append("/>");
        }

        builder.Append(string.Concat(Enumerable.Repeat("</spine>", 250))).Append("</fcpxml>");
        var text = builder.ToString();
        var before = GC.GetTotalAllocatedBytes(true);
        var failure = Refused(() => Fcpx.ReadString(text));
        Assert.True(GC.GetTotalAllocatedBytes(true) - before < 1_500_000_000L);
        Assert.Equal("unsupported-element", failure.Code);
        Assert.True(failure.Message.Length < 2000);
        var dropped = FcpxReader.FindDropped(XmlLoader.LoadString(text, FcpxReadOptions.Default));
        Assert.True(dropped.Count <= 1001);
        Assert.All(dropped, entry => Assert.True(entry.FirstPath.Length < 400));
        Assert.Contains("at least", failure.Message);
    }

    [Fact]
    public void A_namespaced_flood_is_bounded_in_allocation_at_default_options()
    {
        var ns = new string('n', 250);
        var builder = new StringBuilder("<fcpxml xmlns=\"" + ns + "\" xmlns:p=\"" + ns + "p\">");
        for (var index = 0; index < 200_000; index++)
        {
            builder.Append("<e p:a=\"\" p:b=\"\" p:c=\"\" p:d=\"\"/>");
        }

        builder.Append("</fcpxml>");
        var text = builder.ToString();
        var before = GC.GetTotalAllocatedBytes(true);
        var watch = Stopwatch.StartNew();
        var error = Assert.ThrowsAny<FcpxException>(() => Fcpx.ReadString(text));
        Assert.Equal("not-fcpxml", error.Code);
        Assert.True(GC.GetTotalAllocatedBytes(true) - before < 300_000_000L);
        Assert.True(watch.Elapsed < Generous);
    }

    [Fact]
    public void Roles_and_other_attributes_do_not_change_what_is_read()
    {
        var text = Minimal().Replace("format=\"r1\" offset", "format=\"r1\" audioRole=\"dialogue\" videoRole=\"video\" tcStart=\"0s\" offset");
        Assert.IsType<Timeline>(Fcpx.ReadString(text));
    }

    public static IEnumerable<object[]> InjectionFields() =>
        new[] { "timeline", "clip", "url", "marker", "stack", "keyword", "note", "md", "uid" }
            .SelectMany(field => new[] { "\"><injected/><x a=\"", "&lt;x&gt;&amp;", "a'b\"c", "line\nbreak\ttab\rreturn", "]]><![CDATA[", "<!-- c --><?pi?>" }
                .Select(value => new object[] { field, value }));

    [Theory]
    [MemberData(nameof(InjectionFields))]
    public void Hostile_text_is_escaped_and_never_becomes_markup(string field, string hostile)
    {
        var timeline = BuildHostileTimeline(field, hostile);
        var xml = Fcpx.Write(timeline);
        var document = System.Xml.Linq.XDocument.Parse(xml);
        Assert.DoesNotContain(document.Descendants(), element => element.Name.LocalName is "injected" or "x" or "pi");
        var values = document.Descendants()
            .SelectMany(element => element.Attributes().Select(attribute => attribute.Value).Append(string.Concat(element.Nodes().OfType<System.Xml.Linq.XText>().Select(text => text.Value))))
            .ToList();
        Assert.Contains(values, value => value.Contains(hostile, StringComparison.Ordinal));
        Assert.NotNull(Fcpx.ReadString(xml));
    }

    [Fact]
    public void Escaped_names_read_back_unchanged()
    {
        var hostile = "\"><injected/><x a=\"";
        var timeline = MakeTimeline(hostile, MakeClip(hostile, "file:///a.mov", 0, 24));
        var back = (Timeline)Fcpx.ReadString(Fcpx.Write(timeline));
        Assert.Equal(hostile, back.Name);
        Assert.Equal(hostile, back.FindClips().Single().Name);
    }

    public static IEnumerable<object[]> InvalidCharacters() =>
        new[] { "timeline", "clip", "url", "marker", "keyword", "keywordname", "note", "md", "mdkey", "uid" }
            .SelectMany(field => new[] { "\u0001", "\u0008", "\u000b", "\u001f", "\ufffe", "\uffff" }
                .Select(value => new object[] { field, value }));

    [Theory]
    [MemberData(nameof(InvalidCharacters))]
    public void Characters_xml_cannot_hold_are_refused_when_writing(string field, string hostile)
    {
        var timeline = BuildHostileTimeline(field, "x" + hostile + "y");
        var failure = Assert.Throws<FcpxUnsupportedException>(() => Fcpx.Write(timeline));
        Assert.Equal(field is "keywordname" ? "invalid-xml-name" : "invalid-xml-character", failure.Code);
    }

    [Theory]
    [InlineData("xmlns")]
    [InlineData("xmlns:evil")]
    [InlineData("a b")]
    [InlineData("a\"b")]
    [InlineData("1a")]
    [InlineData("")]
    [InlineData("a:b")]
    public void Attribute_names_from_metadata_must_be_plain_xml_names(string name)
    {
        var timeline = BuildHostileTimeline("keywordname", name);
        Assert.Equal("invalid-xml-name", Assert.Throws<FcpxUnsupportedException>(() => Fcpx.Write(timeline)).Code);
    }

    [Fact]
    public void Over_long_values_are_refused_when_writing()
    {
        var timeline = MakeTimeline("t", MakeClip(new string('n', 5000), "file:///a.mov", 0, 24));
        Assert.Equal("value-too-long", Assert.Throws<FcpxLimitException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxStringLength = 1000 })).Code);
    }

    [Fact]
    public void Non_finite_and_huge_times_are_refused_when_writing()
    {
        var timeline = MakeTimeline("t", MakeClip("c", "file:///a.mov", 0, 24));
        var clip = timeline.FindClips().Single();
        clip.SourceRange = new TimeRange(new RationalTime(0, 24), new RationalTime(1e300, 24));
        Assert.Equal("number-out-of-range", Assert.ThrowsAny<FcpxException>(() => Fcpx.Write(timeline)).Code);
        clip.SourceRange = new TimeRange(new RationalTime(0, 24), new RationalTime(double.NaN, 24));
        Assert.IsAssignableFrom<FcpxException>(Record.Exception(() => Fcpx.Write(timeline)));
    }

    [Fact]
    public void Deeply_nested_stacks_are_refused_when_writing()
    {
        Composable inner = MakeClip("c", "file:///a.mov", 0, 24);
        for (var level = 0; level < 20; level++)
        {
            var track = new Track { Name = "V", Kind = "Video" };
            track.Children.Add(inner);
            var stack = new Stack { Name = "s" + level, SourceRange = Range(0, 24) };
            stack.Children.Add(track);
            inner = stack;
        }

        var timeline = MakeTimeline("t", inner);
        Assert.Equal("nesting-too-deep", Assert.Throws<FcpxLimitException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxNesting = 5 })).Code);
        Assert.Equal("too-many-items", Assert.Throws<FcpxLimitException>(() => Fcpx.Write(timeline, new FcpxWriteOptions { MaxItems = 3 })).Code);
    }

    [Fact]
    public void Writing_many_clips_with_many_connected_clips_takes_bounded_time()
    {
        var main = new Track { Name = "V1", Kind = "Video" };
        var upper = new Track { Name = "V2", Kind = "Video" };
        for (var index = 0; index < 3000; index++)
        {
            main.Children.Add(MakeClip("m" + index, "file:///m/" + index + ".mov", 0, 24));
            upper.Children.Add(MakeClip("u" + index, "file:///u/" + index + ".mov", 0, 12));
            upper.Children.Add(new Gap { SourceRange = Range(0, 12) });
        }

        var timeline = new Timeline { Name = "t" };
        timeline.Tracks.Children.Add(main);
        timeline.Tracks.Children.Add(upper);
        var xml = Timed(() => Fcpx.Write(timeline));
        Assert.Contains("lane=\"1\"", xml);
        var back = Fcpx.ReadString(xml);
        Assert.Equal(6000, ((Timeline)back).FindClips().Count);
    }

    private static Timeline BuildHostileTimeline(string field, string hostile)
    {
        var clip = MakeClip(field == "clip" ? hostile : "c", field == "url" ? "file:///" + hostile : "file:///a.mov", 0, 24);
        var timeline = MakeTimeline(field == "timeline" ? hostile : "t", clip);
        if (field == "marker")
        {
            clip.Markers.Add(new Marker { Name = hostile, MarkedRange = Range(0, 1), Color = "RED" });
        }

        var fcpx = new Dictionary<string, object?>();
        switch (field)
        {
            case "keyword":
                fcpx["keywords"] = new List<object?> { new Dictionary<string, object?> { ["value"] = hostile } };
                break;
            case "keywordname":
                fcpx["keywords"] = new List<object?> { new Dictionary<string, object?> { [hostile] = "v" } };
                break;
            case "note":
                fcpx["note"] = hostile;
                break;
            case "md":
                fcpx["metadata"] = new List<object?> { new Dictionary<string, object?> { ["k"] = hostile } };
                break;
            case "mdkey":
                fcpx["metadata"] = new List<object?> { new Dictionary<string, object?> { [hostile] = "v" } };
                break;
            case "uid":
                timeline.Metadata["fcpx"] = new Dictionary<string, object?> { ["uid"] = hostile };
                break;
        }

        if (fcpx.Count > 0)
        {
            clip.MediaReference!.Metadata["fcpx"] = fcpx;
        }

        if (field == "stack")
        {
            var inner = new Track { Name = "V", Kind = "Video" };
            inner.Children.Add(MakeClip("s", "file:///s.mov", 0, 24));
            var stack = new Stack { Name = hostile, SourceRange = Range(0, 24) };
            stack.Children.Add(inner);
            ((Track)timeline.Tracks.Children[0]).Children.Add(stack);
        }

        return timeline;
    }

    private sealed class TrickleStream(byte[] data) : Stream
    {
        private int position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (position >= data.Length || count == 0)
            {
                return 0;
            }

            buffer[offset] = data[position++];
            return 1;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class EndlessStream(string prefix) : Stream
    {
        private readonly byte[] head = Encoding.UTF8.GetBytes(prefix);
        private long produced;

        internal long Produced => produced;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            for (var index = 0; index < count; index++)
            {
                buffer[offset + index] = produced < head.Length ? head[produced] : (byte)'x';
                produced++;
            }

            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
