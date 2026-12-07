using System.Numerics;
using System.Text.RegularExpressions;

namespace OtioSharp.Adapters.Cmx3600;

internal sealed class EdlParser
{
    private static readonly Regex SpeedEffectPattern =
        new(@"^(?<name>.*?)\s*(?<speed>-?[0-9\.]*)\s*(?<tc>[0-9:]{11})$", RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, string[]> ChannelMap = new()
    {
        ["A"] = ["A1"],
        ["AA"] = ["A1", "A2"],
        ["B"] = ["V", "A1"],
        ["A2/V"] = ["V", "A2"],
        ["AA/V"] = ["V", "A1", "A2"],
    };

    private readonly Dictionary<string, Track> tracksByName = [];
    private readonly bool ignoreTimecodeMismatch;

    internal EdlParser(string edl, double rate, bool ignoreTimecodeMismatch)
    {
        this.ignoreTimecodeMismatch = ignoreTimecodeMismatch;
        Timeline = new Timeline();
        ParseEdl(edl, rate);
    }

    internal Timeline Timeline { get; }

    private static BigInteger LeadingNumber(string line) => PyCompat.ParseDigits(Regex.Match(line, @"^\d+").Value);

    private void AddClip(string line, List<string> comments, double rate, string? transitionLine = null)
    {
        var commentHandler = new CommentHandler(comments);
        var clipHandler = new ClipHandler(line, commentHandler.Handled, rate, transitionLine);
        var clip = clipHandler.Clip;
        var transition = clipHandler.Transition;

        var cmx = new Dictionary<string, object?>();
        if (commentHandler.Unhandled.Count > 0)
        {
            cmx["comments"] = commentHandler.Unhandled.Cast<object?>().ToList();
        }

        if (clipHandler.Reel is not null && clipHandler.Reel != "AX")
        {
            cmx["reel"] = clipHandler.Reel;
        }

        if (cmx.Count > 0)
        {
            clip.Metadata["cmx_3600"] = cmx;
        }

        var edlRate = clipHandler.EdlRate;
        var recordIn = Timecodes.FromTimecode(clipHandler.RecordTcIn, edlRate);
        var recordOut = Timecodes.FromTimecode(clipHandler.RecordTcOut, edlRate);

        var sourceDuration = clip.Duration;
        var recordDuration = recordOut - recordIn;
        if (recordDuration != sourceDuration)
        {
            var motion = commentHandler.Handled.MotionEffect;
            var freeze = commentHandler.Handled.FreezeFrame;
            if (motion is not null || freeze is not null)
            {
                clip.SourceRange = new TimeRange(clip.SourceRange!.Value.StartTime, recordDuration);

                if (freeze is not null)
                {
                    clip.Effects.Add(new FreezeFrame());
                    if (clip.Name.EndsWith(" FF", StringComparison.Ordinal))
                    {
                        clip.Name = clip.Name[..^3];
                    }
                }
                else
                {
                    var speed = ParseSpeed(motion!);
                    clip.Effects.Add(new LinearTimeWarp { EffectName = "LinearTimeWarp", TimeScalar = speed / rate });
                }
            }
            else if (!ignoreTimecodeMismatch)
            {
                throw new EdlParseException(
                    $"Source and record duration don't match: {Describe(sourceDuration)} != {Describe(recordDuration)} for clip {clip.Name}");
            }
        }

        var tracks = TracksForChannel(clipHandler.ChannelCode);
        foreach (var track in tracks)
        {
            var trackTransition = transition;
            Clip trackClip;
            if (tracks.Count > 1)
            {
                trackClip = (Clip)clip.Clone();
                if (transition is not null)
                {
                    trackTransition = (Transition)transition.Clone();
                }
            }
            else
            {
                trackClip = clip;
            }

            if (track.SourceRange is null)
            {
                var zero = new RationalTime(0, edlRate);
                track.SourceRange = new TimeRange(zero - recordIn, zero);
            }

            var trackEnd = track.Duration - track.SourceRange!.Value.StartTime;
            if (recordIn < trackEnd)
            {
                if (ignoreTimecodeMismatch)
                {
                    recordIn = trackEnd;
                }
                else
                {
                    throw new EdlParseException($"Overlapping record in value: {clipHandler.RecordTcIn} for clip {trackClip.Name}");
                }
            }

            if (recordIn > trackEnd && track.Children.Count > 0)
            {
                var gap = new Gap
                {
                    SourceRange = new TimeRange(new RationalTime(0, edlRate), recordIn - trackEnd),
                };
                track.Children.Add(gap);
                Timecodes.ExtendSourceRangeDuration(track, gap.Duration);
            }

            if (trackTransition is not null)
            {
                if (track.Children.Count < 1)
                {
                    throw new EdlParseException("Transitions can't be at the very beginning of a track");
                }

                track.Children.Add(trackTransition);
            }

            track.Children.Add(trackClip);
            Timecodes.ExtendSourceRangeDuration(track, trackClip.Duration);
        }
    }

    private static string Describe(RationalTime time) =>
        $"RationalTime({PyCompat.FloatRepr(time.Value)}, {PyCompat.FloatRepr(time.Rate)})";

    private static double ParseSpeed(string motion)
    {
        var match = SpeedEffectPattern.Match(motion);
        if (!match.Success || !PyCompat.TryParseFloat(match.Groups["speed"].Value, out var speed))
        {
            throw new EdlParseException($"Cannot read the playback speed from the M2 comment: {motion}");
        }

        return speed;
    }

    private static string KindForTrackName(string name) => name.StartsWith('A') ? "Audio" : "Video";

    private List<Track> TracksForChannel(string channelCode)
    {
        var trackNames = ChannelMap.TryGetValue(channelCode, out var mapped) ? mapped : [channelCode];
        foreach (var trackName in trackNames)
        {
            if (!tracksByName.ContainsKey(trackName))
            {
                var track = new Track { Name = trackName, Kind = KindForTrackName(trackName) };
                tracksByName[trackName] = track;
                Timeline.Tracks.Children.Add(track);
            }
        }

        return trackNames.Select(name => tracksByName[name]).ToList();
    }

    private static string PopLine(List<string> lines, string context)
    {
        if (lines.Count == 0)
        {
            throw new EdlParseException($"Unexpected end of the EDL after {context}.");
        }

        var line = lines[0];
        lines.RemoveAt(0);
        return line;
    }

    private void ParseEdl(string edl, double rate)
    {
        var lines = PyCompat.SplitLines(edl).Select(line => line.Trim()).Where(line => line.Length > 0).ToList();

        while (lines.Count > 0)
        {
            var line = PopLine(lines, "the previous line");

            if (line.StartsWith("TITLE:", StringComparison.Ordinal))
            {
                Timeline.Name = line.Replace("TITLE:", string.Empty, StringComparison.Ordinal).Trim();
            }
            else if (line.StartsWith("FCM", StringComparison.Ordinal))
            {
            }
            else if (line.StartsWith("SPLIT", StringComparison.Ordinal))
            {
                ParseSplit(line, lines, rate);
            }
            else if (char.IsDigit(line[0]))
            {
                ParseEvent(line, lines, rate);
            }
            else
            {
                throw new EdlParseException("Unknown event type");
            }
        }

        foreach (var child in Timeline.Tracks.Children)
        {
            var track = (Track)child;
            if (track.SourceRange is { } sourceRange && sourceRange == track.AvailableRange)
            {
                track.SourceRange = null;
            }
        }
    }

    private void ParseSplit(string line, List<string> lines, double rate)
    {
        var audioDelay = line.Contains("AUDIO DELAY", StringComparison.Ordinal);
        var videoDelay = line.Contains("VIDEO DELAY", StringComparison.Ordinal);
        if (audioDelay && videoDelay)
        {
            throw new EdlParseException("both audio and video delay declared after SPLIT.");
        }

        if (!(audioDelay || videoDelay))
        {
            throw new EdlParseException("either audio or video delay declared after SPLIT.");
        }

        var firstLine = PopLine(lines, "SPLIT");
        var secondLine = PopLine(lines, "SPLIT");
        var comments = new List<string>();
        while (lines.Count > 0 && Regex.IsMatch(lines[0], @"^\D"))
        {
            comments.Add(PopLine(lines, "SPLIT"));
        }

        AddClip(firstLine, comments, rate);
        AddClip(secondLine, comments, rate);
    }

    private void ParseEvent(string line, List<string> lines, double rate)
    {
        string? transitionLine = null;
        var comments = new List<string>();
        if (!Regex.IsMatch(line, @"^\d+"))
        {
            throw new EdlParseException($"Cannot read the event number in: {line}");
        }

        var eventId = LeadingNumber(line);
        while (lines.Count > 0)
        {
            if (!Regex.IsMatch(lines[0], @"^\d+"))
            {
                comments.Add(PopLine(lines, "the event"));
            }
            else if (LeadingNumber(lines[0]) == eventId)
            {
                if (transitionLine is not null)
                {
                    throw new EdlParseException($"Invalid transition {lines[0]}");
                }

                transitionLine = PopLine(lines, "the event");
            }
            else
            {
                break;
            }
        }

        AddClip(line, comments, rate, transitionLine);
    }
}
