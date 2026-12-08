// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.

namespace OtioSharp.Adapters.Cmx3600;

internal sealed class EdlParser
{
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
    private readonly int maxEvents;
    private readonly EdlBudget budget;
    private readonly OwnedObjects trackWrappers = new();
    private Stack stack = null!;
    private int events;

    internal EdlParser(string edl, Cmx3600ReadOptions options)
    {
        maxEvents = options.MaxEvents;
        ignoreTimecodeMismatch = options.IgnoreTimecodeMismatch;
        budget = new EdlBudget(options);
        Timeline = new Timeline();
        OwnedObjects.Probe?.Add(Timeline);
        try
        {
            stack = trackWrappers.Add(Timeline.Tracks);
            ParseEdl(edl, options.Rate);
        }
        catch
        {
            Timeline.Dispose();
            throw;
        }
        finally
        {
            trackWrappers.Dispose();
        }
    }

    internal Timeline Timeline { get; }

    private static long LeadingNumber(string line)
    {
        var length = 0;
        while (length < line.Length && PyCompat.IsAsciiDigit(line[length]))
        {
            length++;
        }

        return PyCompat.ParseAsciiNumber(line[..length], "event number");
    }

    private static bool StartsWithDigit(string line) => line.Length > 0 && PyCompat.IsAsciiDigit(line[0]);

    private void AddClip(string line, List<string> comments, double rate, string? transitionLine = null)
    {
        if (++events > maxEvents)
        {
            throw new EdlParseException($"The EDL has more than {maxEvents} events.", EdlLimit.MaxEvents);
        }

        using var owned = new OwnedObjects();
        var commentHandler = new CommentHandler(comments, budget);
        var clipHandler = new ClipHandler(line, commentHandler.Handled, rate, transitionLine, budget, owned);
        var clip = clipHandler.Clip;
        var transition = clipHandler.Transition;

        var clipUnits = clipHandler.ClipUnits;
        var cmx = new Dictionary<string, object?>();
        if (commentHandler.Unhandled.Count > 0)
        {
            clipUnits += ChargeComments(commentHandler.Unhandled);
            cmx["comments"] = commentHandler.Unhandled.Cast<object?>().ToList();
        }

        if (clipHandler.Reel is not null && clipHandler.Reel != "AX")
        {
            cmx["reel"] = clipHandler.Reel;
            clipUnits += ChargeUnits(1 + EdlBudget.Weight(clipHandler.Reel));
        }

        if (cmx.Count > 0)
        {
            clipUnits += ChargeUnits(2);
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
                    clipUnits += ChargeUnits(1);
                    clip.Effects.Add(owned.Add(new FreezeFrame()));
                    if (clip.Name.EndsWith(" FF", StringComparison.Ordinal))
                    {
                        clip.Name = clip.Name[..^3];
                    }
                }
                else
                {
                    var speed = ParseSpeed(motion!);
                    clipUnits += ChargeUnits(1);
                    clip.Effects.Add(owned.Add(new LinearTimeWarp { EffectName = "LinearTimeWarp", TimeScalar = speed / rate }));
                }
            }
            else if (!ignoreTimecodeMismatch)
            {
                throw new EdlParseException(
                    $"Source and record duration don't match: {Describe(sourceDuration)} != {Describe(recordDuration)} for clip {clip.Name}");
            }
        }

        var tracks = TracksForChannel(clipHandler.ChannelCode);
        for (var trackIndex = 0; trackIndex < tracks.Count; trackIndex++)
        {
            var track = tracks[trackIndex];
            var trackTransition = transition;
            var trackClip = clip;
            if (trackIndex > 0)
            {
                budget.ChargeObjects(clipUnits + clipHandler.TransitionUnits);
                budget.ChargeMarkers(clipHandler.MarkerCount);
                trackClip = owned.Add((Clip)clip.Clone());
                if (transition is not null)
                {
                    trackTransition = owned.Add((Transition)transition.Clone());
                }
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
                budget.ChargeObjects(1);
                var gap = owned.Add(new Gap
                {
                    SourceRange = new TimeRange(new RationalTime(0, edlRate), recordIn - trackEnd),
                });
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

    private long ChargeUnits(long units)
    {
        budget.ChargeObjects(units);
        return units;
    }

    private long ChargeComments(List<string> comments)
    {
        var units = 1L;
        foreach (var comment in comments)
        {
            units += EdlBudget.Weight(comment);
        }

        budget.ChargeObjects(units);
        return units;
    }

    private static string Describe(RationalTime time) =>
        $"RationalTime({Short(time.Value)}, {Short(time.Rate)})";

    private static string Short(double number) =>
        number.ToString("G6", System.Globalization.CultureInfo.InvariantCulture).Replace('E', 'e');

    private static double ParseSpeed(string motion)
    {
        var text = motion.TrimEnd();
        var timecodeStart = text.Length - 11;
        if (timecodeStart < 0 || !text[timecodeStart..].All(character => character is (>= '0' and <= '9') or ':'))
        {
            throw new EdlParseException($"Cannot read the playback speed from the M2 comment: {motion}");
        }

        var beforeTimecode = text[..timecodeStart].TrimEnd();
        var speedStart = beforeTimecode.Length;
        while (speedStart > 0 && (beforeTimecode[speedStart - 1] is (>= '0' and <= '9') or '.'))
        {
            speedStart--;
        }

        if (speedStart > 0 && beforeTimecode[speedStart - 1] == '-')
        {
            speedStart--;
        }

        if (!PyCompat.TryParseFloat(beforeTimecode[speedStart..], out var speed))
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
                budget.ChargeObjects(1L + EdlBudget.Weight(trackName));
                var track = trackWrappers.Add(new Track { Name = trackName, Kind = KindForTrackName(trackName) });
                tracksByName[trackName] = track;
                stack.Children.Add(track);
            }
        }

        return trackNames.Select(name => tracksByName[name]).ToList();
    }

    private static string PopLine(LineQueue lines, string context) =>
        lines.IsEmpty ? throw new EdlParseException($"Unexpected end of the EDL after {context}.") : lines.Pop();

    private void ParseEdl(string edl, double rate)
    {
        var lines = new LineQueue(PyCompat.EnumerateLines(edl).Select(line => line.Trim()));

        while (!lines.IsEmpty)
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
            else if (StartsWithDigit(line))
            {
                ParseEvent(line, lines, rate);
            }
            else
            {
                throw new EdlParseException("Unknown event type");
            }
        }

        foreach (var child in stack.Children)
        {
            using var owner = child;
            var track = (Track)child;
            if (track.SourceRange is { } sourceRange && sourceRange == track.AvailableRange)
            {
                track.SourceRange = null;
            }
        }
    }

    private void ParseSplit(string line, LineQueue lines, double rate)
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
        var locators = 0;
        while (!lines.IsEmpty && !StartsWithDigit(lines.Peek()))
        {
            var comment = PopLine(lines, "SPLIT");
            comments.Add(comment);
            budget.ChargeCommentLine(comment, comments.Count, ref locators);
        }

        AddClip(firstLine, comments, rate);
        AddClip(secondLine, comments, rate);
    }

    private void ParseEvent(string line, LineQueue lines, double rate)
    {
        string? transitionLine = null;
        var comments = new List<string>();
        var locators = 0;
        var eventId = LeadingNumber(line);
        while (!lines.IsEmpty)
        {
            if (!StartsWithDigit(lines.Peek()))
            {
                var comment = PopLine(lines, "the event");
                comments.Add(comment);
                budget.ChargeCommentLine(comment, comments.Count, ref locators);
            }
            else if (LeadingNumber(lines.Peek()) == eventId)
            {
                if (transitionLine is not null)
                {
                    throw new EdlParseException($"Invalid transition {lines.Peek()}");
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

internal sealed class LineQueue
{
    private readonly IEnumerator<string> source;
    private string? head;

    internal LineQueue(IEnumerable<string> lines)
    {
        source = lines.GetEnumerator();
        Advance();
    }

    internal bool IsEmpty => head is null;

    internal string Peek() => head!;

    internal string Pop()
    {
        var line = head!;
        Advance();
        return line;
    }

    private void Advance()
    {
        while (source.MoveNext())
        {
            var line = source.Current;
            if (line.Length > PyCompat.MaxLineLength)
            {
                throw new EdlParseException($"A line is longer than {PyCompat.MaxLineLength} characters.", EdlLimit.MaxLineLength);
            }

            if (line.Length > 0)
            {
                head = line;
                return;
            }
        }

        head = null;
    }
}
