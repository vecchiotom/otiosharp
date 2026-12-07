using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Xunit;

namespace OtioSharp.Adapters.Fcpx.Tests;

public class LimitTests
{
    private static string Wide(int names, int perElement)
    {
        var builder = new StringBuilder("<fcpxml>");
        var index = 0;
        while (index < names)
        {
            builder.Append("<e");
            for (var column = 0; column < perElement && index < names; column++, index++)
            {
                builder.Append(" a").Append(index).Append("=\"\"");
            }

            builder.Append("/>");
        }

        return builder.Append("</fcpxml>").ToString();
    }

    [Fact]
    public void The_default_distinct_name_limit_is_pinned()
    {
        Assert.Equal(10_000, FcpxReadOptions.Default.MaxDistinctNames);
    }

    [Fact]
    public void Ten_thousand_and_one_distinct_attribute_names_are_refused_by_name()
    {
        var error = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(Wide(10_001, 100)));
        Assert.Equal("too-many-names", error.Code);
    }

    [Fact]
    public void The_limit_counts_element_names_too_and_the_boundary_is_exact()
    {
        var accepted = Assert.ThrowsAny<FcpxException>(() => Fcpx.ReadString(Wide(9_998, 100)));
        Assert.NotEqual("too-many-names", accepted.Code);
        var refused = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(Wide(9_999, 100)));
        Assert.Equal("too-many-names", refused.Code);
    }

    [Fact]
    public void A_lower_name_limit_is_honored_and_a_zero_limit_is_an_option_error()
    {
        Assert.Equal("too-many-names", Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(Wide(50, 10), new FcpxReadOptions { MaxDistinctNames = 20 })).Code);
        Assert.Throws<ArgumentOutOfRangeException>(() => Fcpx.ReadString(Wide(5, 5), new FcpxReadOptions { MaxDistinctNames = 0 }));
    }

    [Fact]
    public void The_default_attribute_limit_covers_a_real_export_of_the_largest_accepted_size()
    {
        Assert.Equal(3_000_000, FcpxReadOptions.Default.MaxAttributes);
        var densest = Directory.GetFiles(ParityManifest.PathOf("fixtures"), "*.fcpxml")
            .Select(path => (Bytes: new FileInfo(path).Length, Attributes: XDocument.Load(path).Descendants().Sum(element => element.Attributes().Count())))
            .Max(sample => (double)sample.Attributes / sample.Bytes);
        var projected = densest * FcpxReadOptions.Default.MaxBytes;
        Assert.InRange(projected, 1_500_000, FcpxReadOptions.Default.MaxAttributes / 1.25);
    }

    [Fact]
    public void An_attribute_flood_over_the_default_limit_is_refused_with_bounded_memory()
    {
        var element = "<e " + string.Join(' ', Enumerable.Range(0, 100).Select(index => $"a{index}=\"1\"")) + "/>";
        var text = "<fcpxml>" + string.Concat(Enumerable.Repeat(element, 30_001)) + "</fcpxml>";
        var before = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        var error = Assert.Throws<FcpxLimitException>(() => Fcpx.ReadString(text));
        Assert.Equal("too-many-attributes", error.Code);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 400_000_000L);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60));
    }
}
