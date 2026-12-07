// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Text;

namespace OtioSharp.Adapters.Fcpx;

internal static class Text
{
    internal static string Truncate(string? value, int maxLength = 80)
    {
        if (value is null)
        {
            return "(none)";
        }

        var builder = new StringBuilder();
        foreach (var character in value)
        {
            if (builder.Length >= maxLength)
            {
                builder.Append("...");
                break;
            }

            builder.Append(char.IsControl(character) ? '?' : character);
        }

        return builder.ToString();
    }
}
