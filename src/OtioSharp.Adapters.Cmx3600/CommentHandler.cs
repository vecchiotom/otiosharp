// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Text.RegularExpressions;

namespace OtioSharp.Adapters.Cmx3600;

internal sealed class CommentData
{
    internal string? ClipName { get; set; }

    internal string? DestClipName { get; set; }

    internal string? MediaReference { get; set; }

    internal List<string>? Locators { get; set; }

    internal string? AscSop { get; set; }

    internal string? AscSat { get; set; }

    internal string? MotionEffect { get; set; }

    internal string? FreezeFrame { get; set; }
}

internal sealed class CommentHandler
{
    private readonly EdlBudget budget;

    private static readonly (Regex Pattern, string Kind)[] CommentIdMap =
    [
        Entry("FROM CLIP NAME", "clip_name"),
        Entry("TO CLIP NAME", "dest_clip_name"),
        Entry("FROM CLIP", "media_reference"),
        Entry("FROM FILE", "media_reference"),
        Entry("LOC", "locators"),
        Entry("ASC_SOP", "asc_sop"),
        Entry("ASC_SAT", "asc_sat"),
        Entry("M2", "motion_effect"),
        Entry("\\* FREEZE FRAME", "freeze_frame"),
        Entry("\\* OTIO REFERENCE [a-zA-Z]+", "media_reference"),
    ];

    internal CommentHandler(IEnumerable<string> comments, EdlBudget budget)
    {
        this.budget = budget;
        foreach (var comment in comments)
        {
            Parse(comment);
        }
    }

    internal CommentData Handled { get; } = new();

    internal List<string> Unhandled { get; } = [];

    private static (Regex Pattern, string Kind) Entry(string id, string kind) =>
        (PyCompat.Compile(@"^\*?\s*" + id + @":?\s*(?<comment_body>.*)"), kind);

    private void Parse(string comment)
    {
        foreach (var (pattern, kind) in CommentIdMap)
        {
            var match = pattern.Match(comment);
            if (!match.Success)
            {
                continue;
            }

            Store(kind, match.Groups["comment_body"].Value.Trim());
            return;
        }

        var stripped = comment.TrimStart('*').Trim();
        if (stripped.Length > 0)
        {
            Unhandled.Add(stripped);
        }
    }

    private void Store(string kind, string body)
    {
        switch (kind)
        {
            case "clip_name":
                Handled.ClipName = body;
                break;
            case "dest_clip_name":
                Handled.DestClipName = body;
                break;
            case "media_reference":
                Handled.MediaReference = body;
                break;
            case "locators":
                var locators = Handled.Locators ??= [];
                locators.Add(body);
                budget.CheckLocatorsInEvent(locators.Count);
                break;
            case "asc_sop":
                Handled.AscSop = body;
                break;
            case "asc_sat":
                Handled.AscSat = body;
                break;
            case "motion_effect":
                Handled.MotionEffect = body;
                break;
            default:
                Handled.FreezeFrame = body;
                break;
        }
    }
}
