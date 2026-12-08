// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Globalization;
using System.Text.RegularExpressions;

namespace OtioSharp.Adapters.Cmx3600;

internal sealed class ClipHandler
{
    private static readonly Regex TransitionWipePattern = PyCompat.Compile(@"^W(\d{3})");

    private static readonly Regex LocatorPattern = PyCompat.Compile(@"^(\d\d:\d\d:\d\d:\d\d)\s+(\w*)(\s+|$)(.*)");

    private const string Triple = @"([-+]?[\d.]+),? ([-+]?[\d.]+),? ([-+]?[\d.]+),?";

    private static readonly Regex AscSopPattern =
        PyCompat.Compile(@"^\(" + Triple + @"\)\s*\(" + Triple + @"\)\s*\(" + Triple + @"\)");

    private string? transitionId;
    private string? transitionData;
    private string? transitionType;
    private string sourceTcIn = string.Empty;
    private string sourceTcOut = string.Empty;

    private readonly EdlBudget budget;
    private readonly OwnedObjects owned;

    internal ClipHandler(string line, CommentData commentData, double rate, string? transitionLine, EdlBudget budget, OwnedObjects owned)
    {
        this.budget = budget;
        this.owned = owned;
        EdlRate = rate;
        Parse(line);
        if (transitionLine is not null)
        {
            Parse(transitionLine);
        }

        Clip = MakeClip(commentData);
        if (transitionLine is not null)
        {
            Transition = MakeTransition(commentData);
        }
    }

    internal string? ClipNum { get; private set; }

    internal string? Reel { get; private set; }

    internal string ChannelCode { get; private set; } = string.Empty;

    internal double EdlRate { get; }

    internal string RecordTcIn { get; private set; } = string.Empty;

    internal string RecordTcOut { get; private set; } = string.Empty;

    internal Clip Clip { get; }

    internal long ClipUnits { get; private set; }

    internal long TransitionUnits { get; private set; }

    internal int MarkerCount { get; private set; }

    internal Transition? Transition { get; }

    private static bool IsImageSequence(CommentData commentData) =>
        ImageSequenceSyntax.TryParse(commentData.MediaReference!, out _);

    private ImageSequenceReference CreateImageSequenceReference(CommentData commentData)
    {
        var path = commentData.MediaReference!;
        ImageSequenceSyntax.TryParse(path, out var syntax);
        var (directory, basename) = PyCompat.SplitPath(path);
        var parts = basename.Split(syntax.Range);
        if (parts.Length != 2)
        {
            throw new EdlParseException($"The image sequence range {syntax.Range} must appear exactly once in the file name: {path}");
        }

        var startText = syntax.Start;
        var reference = owned.Add(new ImageSequenceReference
        {
            TargetUrlBase = Native(directory),
            NamePrefix = Native(parts[0]),
            NameSuffix = Native(parts[1]),
            Rate = EdlRate,
            StartFrame = ParseFrame(startText),
            FrameZeroPadding = startText.Length,
            AvailableRange = TimeRange.FromStartEndTime(
                Timecodes.FromTimecode(sourceTcIn, EdlRate),
                Timecodes.FromTimecode(sourceTcOut, EdlRate)),
        });
        return reference;
    }

    private static int ParseFrame(string text)
    {
        var value = PyCompat.ParseAsciiNumber(text, "frame number");
        return value > int.MaxValue
            ? throw new EdlParseException($"The frame number '{text}' is out of range.")
            : (int)value;
    }

    private Clip MakeClip(CommentData commentData)
    {
        ChargeClip(commentData);
        var clip = owned.Add(new Clip { Name = Native(ClipNum ?? "None") });

        MediaReference reference;
        if (Reel is "BL" or "BLACK")
        {
            reference = owned.Add(new GeneratorReference { GeneratorKind = "black" });
        }
        else if (Reel == "BARS")
        {
            reference = owned.Add(new GeneratorReference { GeneratorKind = "SMPTEBars" });
        }
        else if (commentData.MediaReference is not null)
        {
            reference = IsImageSequence(commentData)
                ? CreateImageSequenceReference(commentData)
                : owned.Add(new ExternalReference { TargetUrl = Native(commentData.MediaReference) });
        }
        else
        {
            reference = owned.Add(new MissingReference());
        }

        clip.MediaReference = reference;

        if (commentData.ClipName is not null)
        {
            clip.Name = Native(commentData.ClipName);
        }
        else if (reference is ExternalReference external)
        {
            clip.Name = Native(PyCompat.StripExtension(PyCompat.Basename(external.TargetUrl)));
        }
        else if (reference is ImageSequenceReference sequence)
        {
            clip.Name = Native(PyCompat.StripExtension(PyCompat.Basename(ImageSequenceUrls.ForClip(clip, sequence))));
        }

        ApplyCdl(clip, commentData);

        if (commentData.DestClipName is not null)
        {
            clip.Name = Native(commentData.DestClipName);
        }

        if (commentData.Locators is not null)
        {
            ChargeMarkers(commentData.Locators);
            foreach (var locator in commentData.Locators)
            {
                AddMarker(clip, locator);
            }
        }

        clip.SourceRange = TimeRange.FromStartEndTime(
            Timecodes.FromTimecode(sourceTcIn, EdlRate),
            Timecodes.FromTimecode(sourceTcOut, EdlRate));
        return clip;
    }

    private string Native(string value)
    {
        var units = EdlBudget.Weight(value);
        budget.ChargeObjects(units);
        ClipUnits += units;
        return value;
    }

    private void ChargeClip(CommentData commentData)
    {
        var units = 2L;
        if (!string.IsNullOrEmpty(commentData.AscSop) || !string.IsNullOrEmpty(commentData.AscSat))
        {
            units += CdlUnits;
        }

        budget.ChargeObjects(units);
        ClipUnits += units;
    }

    private void ChargeMarkers(List<string> locators)
    {
        var units = 0L;
        foreach (var locator in locators)
        {
            units += MarkerUnits + EdlBudget.Weight(locator);
        }

        budget.ChargeMarkers(locators.Count);
        budget.ChargeObjects(units);
        ClipUnits += units;
        MarkerCount = locators.Count;
    }

    private const int CdlUnits = 12;

    private const int MarkerUnits = 4;

    private static void ApplyCdl(Clip clip, CommentData commentData)
    {
        var ascSop = commentData.AscSop;
        var ascSat = commentData.AscSat;
        if (string.IsNullOrEmpty(ascSop) && string.IsNullOrEmpty(ascSat))
        {
            return;
        }

        object?[] slope = [1L, 1L, 1L];
        object?[] offset = [0L, 0L, 0L];
        object?[] power = [1L, 1L, 1L];
        object saturation = 1.0;

        if (!string.IsNullOrEmpty(ascSop))
        {
            var match = AscSopPattern.Match(ascSop);
            if (!match.Success)
            {
                throw new EdlParseException($"Invalid ASC_SOP found: {ascSop}");
            }

            var numbers = new double[9];
            for (var index = 0; index < 9; index++)
            {
                numbers[index] = ParseCdlNumber(match.Groups[index + 1].Value, ascSop);
            }

            slope = [numbers[0], numbers[1], numbers[2]];
            offset = [numbers[3], numbers[4], numbers[5]];
            power = [numbers[6], numbers[7], numbers[8]];
        }

        if (!string.IsNullOrEmpty(ascSat))
        {
            saturation = ParseCdlNumber(ascSat, ascSat);
        }

        clip.Metadata["cdl"] = new Dictionary<string, object?>
        {
            ["asc_sat"] = saturation,
            ["asc_sop"] = new Dictionary<string, object?>
            {
                ["slope"] = slope.ToList(),
                ["offset"] = offset.ToList(),
                ["power"] = power.ToList(),
            },
        };
    }

    private static double ParseCdlNumber(string text, string context)
    {
        if (!PyCompat.TryParseFloat(text, out var number))
        {
            throw new EdlParseException($"Invalid CDL number '{text}' in: {context}");
        }

        return number;
    }

    private void AddMarker(Clip clip, string locator)
    {
        var match = LocatorPattern.Match(locator);
        if (!match.Success)
        {
            return;
        }

        var parsedColor = match.Groups[2].Value;
        var marker = owned.Add(new Marker
        {
            MarkedRange = new TimeRange(Timecodes.FromTimecode(match.Groups[1].Value, EdlRate), RationalTime.Zero),
        });
        marker.Metadata["cmx_3600"] = new Dictionary<string, object?> { ["color"] = parsedColor };
        var upper = parsedColor.ToUpperInvariant();
        marker.Color = MarkerColors.IsKnown(upper) ? upper : MarkerColors.Red;
        marker.Name = match.Groups[4].Value;
        clip.Markers.Add(marker);
    }

    private void Parse(string line)
    {
        var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string[] timecodes;
        if (fields.Length == 9)
        {
            transitionId = fields[0];
            Reel = fields[1];
            ChannelCode = fields[2];
            transitionType = fields[3];
            transitionData = fields[4];
            timecodes = fields[5..];
        }
        else if (fields.Length == 8)
        {
            ClipNum = fields[0];
            Reel = fields[1];
            ChannelCode = fields[2];
            if (fields[3] != "C")
            {
                throw new EdlParseException($"incorrect edit type {fields[3]} in form statement: {line}");
            }

            timecodes = fields[4..];
        }
        else
        {
            throw new EdlParseException($"incorrect number of fields [{fields.Length}] in form statement: {line}");
        }

        sourceTcIn = NormalizeTimecode(timecodes[0]);
        sourceTcOut = NormalizeTimecode(timecodes[1]);
        RecordTcIn = NormalizeTimecode(timecodes[2]);
        RecordTcOut = NormalizeTimecode(timecodes[3]);
    }

    private string NormalizeTimecode(string field)
    {
        if (field.Contains(':'))
        {
            return field;
        }

        if (!long.TryParse(field, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var frames))
        {
            throw new EdlTimecodeException($"The frame number '{field}' is not a number.");
        }

        return Timecodes.ToTimecode(RationalTime.FromFrames(frames, EdlRate), EdlRate);
    }

    private Transition MakeTransition(CommentData commentData)
    {
        if (transitionId != ClipNum)
        {
            throw new EdlParseException($"transition and event id mismatch: {transitionId ?? "None"} vs {ClipNum ?? "None"}");
        }

        string transitionKind;
        if (transitionType is not null && TransitionWipePattern.IsMatch(transitionType))
        {
            transitionKind = "SMPTE_Wipe";
        }
        else if (transitionType == "D")
        {
            transitionKind = "SMPTE_Dissolve";
        }
        else
        {
            throw new EdlParseException($"Transition type '{transitionType ?? "None"}' not supported by the CMX EDL reader currently.");
        }

        if (!PyCompat.TryParseFloat(transitionData ?? string.Empty, out var durationValue))
        {
            throw new EdlParseException($"Invalid transition duration '{transitionData}'.");
        }

        var duration = new RationalTime(durationValue, Clip.SourceRange!.Value.Duration.Rate);
        var name = $"{transitionKind} to {Clip.Name}";
        if (commentData.DestClipName is not null && commentData.ClipName is not null)
        {
            name = $"{transitionKind} from {commentData.ClipName} to {commentData.DestClipName}";
        }

        var units = 4L + EdlBudget.Weight(name) + EdlBudget.Weight(transitionType);
        budget.ChargeObjects(units);
        TransitionUnits = units;
        var transition = owned.Add(new Transition
        {
            Name = name,
            TransitionType = transitionKind,
            InOffset = new RationalTime(0, duration.Rate),
            OutOffset = duration,
        });
        transition.Metadata["cmx_3600"] = new Dictionary<string, object?>
        {
            ["transition"] = transitionType,
            ["transition_duration"] = duration.Value,
        };
        return transition;
    }
}

internal static class MarkerColors
{
    internal const string Red = "RED";

    private static readonly HashSet<string> Known =
        ["PINK", "RED", "ORANGE", "YELLOW", "GREEN", "CYAN", "BLUE", "PURPLE", "MAGENTA", "BLACK", "WHITE"];

    internal static bool IsKnown(string upperName) => Known.Contains(upperName);
}

internal readonly record struct ImageSequenceSyntax(string Range, string Start, string End)
{
    internal static bool TryParse(string path, out ImageSequenceSyntax syntax)
    {
        syntax = default;
        var dot = path.LastIndexOf('.');
        if (dot < 2 || dot == path.Length - 1 || path[dot - 1] != ']')
        {
            return false;
        }

        for (var index = dot + 1; index < path.Length; index++)
        {
            if (!(char.IsLetterOrDigit(path[index]) || path[index] == '_'))
            {
                return false;
            }
        }

        var open = path.LastIndexOf('[', dot - 1);
        if (open < 1 || path[open - 1] != '.')
        {
            return false;
        }

        var inner = path[(open + 1)..(dot - 1)];
        var dash = inner.IndexOf('-');
        if (dash < 1 || dash == inner.Length - 1)
        {
            return false;
        }

        var start = inner[..dash];
        var end = inner[(dash + 1)..];
        if (!start.All(PyCompat.IsAsciiDigit) || !end.All(PyCompat.IsAsciiDigit))
        {
            return false;
        }

        syntax = new ImageSequenceSyntax(path[open..dot], start, end);
        return true;
    }
}
