// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Text.RegularExpressions;

namespace OtioSharp.Adapters.Cmx3600;

internal static class EdlComments
{
    private static readonly Regex ExtensionPattern = PyCompat.Compile(@"([.][a-zA-Z]+)$");

    private static readonly Regex InvalidReelCharacters = PyCompat.Compile(@"[^ a-zA-Z0-9]+");

    internal static IDictionary<string, object?>? Cmx3600Metadata(Item item, IDictionary<string, object?>? snapshot = null)
    {
        var metadata = snapshot ?? item.Metadata;
        if (!metadata.TryGetValue("cmx_3600", out var value) || value is null)
        {
            return null;
        }

        return value as IDictionary<string, object?>
            ?? throw new EdlNotSupportedException($"The cmx_3600 metadata of '{item.Name}' must be a dictionary.");
    }

    private static Dictionary<string, object?> Snapshot(Item item)
    {
        var copy = new Dictionary<string, object?>();
        foreach (var entry in item.Metadata)
        {
            copy[entry.Key] = entry.Value;
        }

        return copy;
    }

    internal static bool HasReel(Item item, IDictionary<string, object?>? snapshot = null) =>
        Cmx3600Metadata(item, snapshot) is { } cmx && cmx.TryGetValue("reel", out var reel) && PyCompat.IsTruthy(reel);

    internal static IReadOnlyList<Effect> EffectsOf(Clip clip)
    {
        try
        {
            return clip.Effects.ToList();
        }
        catch (InvalidCastException error)
        {
            throw new EdlNotSupportedException($"The clip '{clip.Name}' has an effect whose schema OtioSharp does not model.", error);
        }
    }

    internal static LinearTimeWarp? RelevantTimingEffect(Clip clip)
    {
        var all = EffectsOf(clip);
        var supported = all.OfType<LinearTimeWarp>().ToList();
        if (all.Any(effect => effect is TimeEffect && effect is not LinearTimeWarp))
        {
            throw new EdlNotSupportedException($"Clip contains timing effects not supported by the EDL adapter.\nClip: {clip.Name}");
        }

        if (supported.Count > 1)
        {
            throw new EdlNotSupportedException("EDL Adapter only allows one timing effect / clip.");
        }

        return supported.Count == 1 ? supported[0] : null;
    }

    internal static string ReelFromClip(Item item, int? reelNameLength)
    {
        if (item is Gap)
        {
            return "BL";
        }

        var clip = (Clip)item;
        if (Cmx3600Metadata(clip) is { } cmx && cmx.TryGetValue("reel", out var storedReel) && PyCompat.IsTruthy(storedReel))
        {
            var stored = PyCompat.FormatValue(storedReel);
            PyCompat.RejectLineBreaks(stored, "reel name", allowTab: false);
            return stored;
        }

        var reelSource = clip.Name.Length > 0 ? clip.Name : "AX";
        var reference = clip.MediaReference;
        if (reference is ExternalReference or ImageSequenceReference)
        {
            if (reference.Name.Length > 0)
            {
                reelSource = reference.Name;
            }
            else if (reference is ExternalReference external)
            {
                reelSource = PyCompat.Basename(external.TargetUrl);
            }
            else
            {
                reelSource = ImageSequenceUrls.ForClip(clip);
            }
        }

        reelSource = PyCompat.Basename(PyCompat.FlipWindowsSlashes(reelSource));
        var reel = ExtensionPattern.Replace(reelSource, string.Empty);

        if (reelNameLength is > 0)
        {
            reel = InvalidReelCharacters.Replace(reel, string.Empty);
            if (reel.Length > reelNameLength)
            {
                reel = reel[..reelNameLength.Value];
            }
            else if (reel.Length < reelNameLength)
            {
                reel += new string(' ', reelNameLength.Value - reel.Length);
            }
        }

        PyCompat.RejectLineBreaks(reel, "reel name", allowTab: false);
        return reel;
    }

    internal static List<string> Generate(Item item, Cmx3600Style style, double edlRate, int? reelNameLength, string fromOrTo)
    {
        var lines = new List<string>();
        if (item is not Clip clip)
        {
            return lines;
        }

        var snapshot = style == Cmx3600Style.Premiere ? null : Snapshot(clip);
        PyCompat.RejectLineBreaks(clip.Name, "clip name");
        string? url = null;
        var suffix = string.Empty;
        var timingEffect = RelevantTimingEffect(clip);
        var freezeFrame = timingEffect?.EffectName == "FreezeFrame";
        if (freezeFrame)
        {
            suffix = " FF";
        }

        var reference = clip.MediaReference;
        if (reference is not null)
        {
            if (reference is ExternalReference external)
            {
                url = external.TargetUrl;
            }
            else if (reference is ImageSequenceReference)
            {
                url = ImageSequenceUrls.ForClip(clip);
            }

            if (!string.IsNullOrEmpty(url) && style == Cmx3600Style.Premiere)
            {
                if (reference is not ExternalReference premiereReference)
                {
                    throw new EdlNotSupportedException($"The premiere style needs an external media reference for clip '{clip.Name}'.");
                }

                clip.Name = PyCompat.Basename(premiereReference.TargetUrl);
            }
        }
        else
        {
            url = clip.Name;
        }

        PyCompat.RejectLineBreaks(url, "media url");
        PyCompat.RejectLineBreaks(clip.Name, "clip name");
        if (timingEffect is not null)
        {
            lines.Add(
                "M2   " + clip.Name + "\t\t" + PyCompat.FloatRepr(timingEffect.TimeScalar * edlRate) + "\t\t\t"
                + Timecodes.ToTimecode(Items.TrimmedRange(clip).StartTime, edlRate));
        }

        if (clip.Name.Length > 0)
        {
            string shownName;
            if (style == Cmx3600Style.Premiere)
            {
                shownName = PyCompat.Basename(url ?? throw new EdlNotSupportedException($"The premiere style needs a media url for clip '{clip.Name}'."));
            }
            else
            {
                shownName = clip.Name;
            }

            lines.Add($"* {fromOrTo} CLIP NAME:  {shownName}{suffix}");
        }

        if (freezeFrame)
        {
            lines.Add("* * FREEZE FRAME");
        }

        if (!string.IsNullOrEmpty(url))
        {
            var flipped = PyCompat.FlipWindowsSlashes(url);
            var styleSpec = style switch
            {
                Cmx3600Style.Avid => "CLIP",
                Cmx3600Style.Nucoda => "FILE",
                _ => null,
            };
            lines.Add(styleSpec is not null
                ? $"* {fromOrTo} {styleSpec}: {flipped}"
                : $"* OTIO REFERENCE {fromOrTo}: {flipped}");
        }

        if (reelNameLength is > 0 && !HasReel(clip, snapshot))
        {
            var source = !string.IsNullOrEmpty(url) ? url : clip.Name;
            lines.Add("* OTIO TRUNCATED REEL NAME FROM: " + PyCompat.Basename(PyCompat.FlipWindowsSlashes(source)));
        }

        if (style == Cmx3600Style.Premiere)
        {
            var cmx = Cmx3600Metadata(clip) ?? new Dictionary<string, object?>();
            cmx["reel"] = "AX";
            clip.Metadata["cmx_3600"] = cmx;
        }

        AddCdlLines(clip, lines, snapshot);
        AddMarkerLines(clip, edlRate, lines);

        if (Cmx3600Metadata(clip, snapshot) is { } extra && extra.TryGetValue("comments", out var comments) && comments is System.Collections.IEnumerable list and not string)
        {
            foreach (var comment in list)
            {
                var text = PyCompat.FormatValue(comment);
                PyCompat.RejectLineBreaks(text, "comment");
                lines.Add("* " + text);
            }
        }

        return lines;
    }

    private static void AddCdlLines(Clip clip, List<string> lines, IDictionary<string, object?>? snapshot)
    {
        if (!(snapshot ?? clip.Metadata).TryGetValue("cdl", out var cdlValue) || !PyCompat.IsTruthy(cdlValue))
        {
            return;
        }

        var cdl = cdlValue as IDictionary<string, object?>
            ?? throw new EdlNotSupportedException($"The cdl metadata of '{clip.Name}' must be a dictionary.");
        cdl.TryGetValue("asc_sop", out var ascSop);
        cdl.TryGetValue("asc_sat", out var ascSat);
        if (PyCompat.IsTruthy(ascSop))
        {
            var sop = ascSop as IDictionary<string, object?>
                ?? throw new EdlNotSupportedException($"The asc_sop metadata of '{clip.Name}' must be a dictionary.");
            var values = new[] { "slope", "offset", "power" }.SelectMany(key => Triple(sop, key, clip.Name)).ToList();
            values.ForEach(value => PyCompat.RejectLineBreaks(value, "ASC_SOP value"));
            lines.Add($"*ASC_SOP ({values[0]} {values[1]} {values[2]}) ({values[3]} {values[4]} {values[5]}) ({values[6]} {values[7]} {values[8]})");
        }

        if (PyCompat.IsTruthy(ascSat))
        {
            var saturation = PyCompat.FormatValue(ascSat);
            PyCompat.RejectLineBreaks(saturation, "ASC_SAT value");
            lines.Add("*ASC_SAT " + saturation);
        }
    }

    private static IEnumerable<string> Triple(IDictionary<string, object?> sop, string key, string clipName)
    {
        if (!sop.TryGetValue(key, out var value) || value is not System.Collections.IList { Count: >= 3 } list)
        {
            throw new EdlNotSupportedException($"The asc_sop metadata of '{clipName}' needs a '{key}' list of three numbers.");
        }

        return [PyCompat.FormatValue(list[0]), PyCompat.FormatValue(list[1]), PyCompat.FormatValue(list[2])];
    }

    private static void AddMarkerLines(Clip clip, double edlRate, List<string> lines)
    {
        foreach (var marker in clip.Markers.ToList())
        {
            var timecode = Timecodes.ToTimecode(marker.MarkedRange.StartTime, edlRate);
            var color = marker.Color;
            if (color.Length == 0
                && marker.Metadata.TryGetValue("cmx_3600", out var metadata)
                && metadata is IDictionary<string, object?> markerCmx
                && markerCmx.TryGetValue("color", out var storedColor)
                && PyCompat.IsTruthy(storedColor))
            {
                color = PyCompat.FormatValue(storedColor).ToUpperInvariant();
            }

            PyCompat.RejectLineBreaks(color, "marker color");
            PyCompat.RejectLineBreaks(marker.Name, "marker name");
            lines.Add($"* LOC: {timecode} {color.PadRight(7)} {marker.Name.ToUpperInvariant()}");
        }
    }
}
