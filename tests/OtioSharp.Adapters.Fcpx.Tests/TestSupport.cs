using System.Text;
using System.Xml;

namespace OtioSharp.Adapters.Fcpx.Tests;

internal static class TestSupport
{
    internal static string Fixture(string name) => ParityManifest.PathOf("fixtures/" + name);

    internal static FcpxReadOptions Drop { get; } = new() { UnsupportedElements = FcpxUnsupportedElements.Drop };

    internal static string Header => "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE fcpxml>\n";

    internal static string Resources(string frameDuration = "1/25s") =>
        $"<resources><format id=\"r1\" frameDuration=\"{frameDuration}\"/><asset id=\"r2\" name=\"A\" src=\"file:///media/A.mov\" start=\"0s\" duration=\"10s\" format=\"r1\" hasVideo=\"1\"/></resources>";

    internal static string Project(string spine, string resources) =>
        $"{Header}<fcpxml version=\"1.8\">{resources}<project name=\"P\"><sequence format=\"r1\" duration=\"10s\"><spine>{spine}</spine></sequence></project></fcpxml>";

    internal static string Minimal(string attributes = "offset=\"0s\" duration=\"2s\"") =>
        Project($"<asset-clip name=\"A\" ref=\"r2\" format=\"r1\" {attributes}/>", Resources());

    internal static RationalTime Frames(double frames, double rate = 24) => new(frames, rate);

    internal static TimeRange Range(double start, double duration, double rate = 24) => new(new RationalTime(start, rate), new RationalTime(duration, rate));

    internal static Clip MakeClip(string name, string url, double start, double duration, double rate = 24)
    {
        var clip = new Clip
        {
            Name = name,
            SourceRange = Range(start, duration, rate),
            MediaReference = new ExternalReference { TargetUrl = url, AvailableRange = Range(0, 1000, rate) },
        };
        return clip;
    }

    internal static Timeline MakeTimeline(string name, params Composable[] children)
    {
        var track = new Track { Name = "V", Kind = "Video" };
        foreach (var child in children)
        {
            track.Children.Add(child);
        }

        var timeline = new Timeline { Name = name };
        timeline.Tracks.Children.Add(track);
        return timeline;
    }

    internal static Timeline First(OtioObject root) => FcpxWriter.Descendants(root).OfType<Timeline>().FirstOrDefault() ?? (Timeline)root;

    internal static string Canonical(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var builder = new StringBuilder();
        var pendingText = new StringBuilder();
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    Flush(builder, pendingText);
                    builder.Append('<').Append(reader.Name);
                    var attributes = new SortedDictionary<string, string>(StringComparer.Ordinal);
                    while (reader.MoveToNextAttribute())
                    {
                        attributes[reader.Name] = reader.Value;
                    }

                    reader.MoveToElement();
                    foreach (var (key, value) in attributes)
                    {
                        builder.Append(' ').Append(key).Append("=[").Append(value).Append(']');
                    }

                    builder.Append('>');
                    if (reader.IsEmptyElement)
                    {
                        builder.Append("</").Append(reader.Name).Append('>');
                    }

                    break;
                case XmlNodeType.EndElement:
                    Flush(builder, pendingText);
                    builder.Append("</").Append(reader.Name).Append('>');
                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                    pendingText.Append(reader.Value);
                    break;
            }
        }

        return builder.ToString();
    }

    private static void Flush(StringBuilder builder, StringBuilder text)
    {
        if (text.Length > 0)
        {
            builder.Append("{text:").Append(text).Append('}');
            text.Clear();
        }
    }
}
