namespace OtioSharp.Adapters.Cmx3600;

internal sealed class EdlBudget
{
    private const int CharactersPerUnit = 256;

    private readonly Cmx3600ReadOptions options;
    private long objects;
    private long markers;
    private long commentLines;

    internal EdlBudget(Cmx3600ReadOptions options)
    {
        this.options = options;
    }

    internal long Objects => objects;

    internal long Markers => markers;

    internal static int Weight(string? text) => 1 + ((text?.Length ?? 0) / CharactersPerUnit);

    internal void ChargeObjects(long units)
    {
        objects += units;
        if (objects > options.MaxObjects)
        {
            throw new EdlParseException(
                $"The EDL would create more than {options.MaxObjects} objects and metadata entries (MaxObjects).",
                EdlLimit.MaxObjects);
        }
    }

    internal void ChargeMarkers(long count)
    {
        markers += count;
        if (markers > options.MaxMarkers)
        {
            throw new EdlParseException($"The EDL would create more than {options.MaxMarkers} markers (MaxMarkers).", EdlLimit.MaxMarkers);
        }
    }

    internal static bool IsLocatorLine(string line)
    {
        var start = 0;
        if (line.Length > 0 && line[0] == '*')
        {
            start = 1;
        }

        while (start < line.Length && char.IsWhiteSpace(line[start]))
        {
            start++;
        }

        return string.CompareOrdinal(line, start, "LOC", 0, 3) == 0;
    }

    internal void ChargeCommentLine(string line, int linesInEvent, ref int locatorsInEvent)
    {
        if (linesInEvent > options.MaxCommentLinesPerEvent)
        {
            throw new EdlParseException(
                $"An event has more than {options.MaxCommentLinesPerEvent} comment lines (MaxCommentLinesPerEvent).",
                EdlLimit.MaxCommentLinesPerEvent);
        }

        if (++commentLines > options.MaxCommentLines)
        {
            throw new EdlParseException($"The EDL has more than {options.MaxCommentLines} comment lines (MaxCommentLines).", EdlLimit.MaxCommentLines);
        }

        if (IsLocatorLine(line))
        {
            CheckLocatorsInEvent(++locatorsInEvent);
        }
    }

    internal void CheckLocatorsInEvent(int locators)
    {
        if (locators > options.MaxMarkersPerEvent)
        {
            throw new EdlParseException(
                $"An event has more than {options.MaxMarkersPerEvent} locators (MaxMarkersPerEvent).",
                EdlLimit.MaxMarkersPerEvent);
        }
    }
}
