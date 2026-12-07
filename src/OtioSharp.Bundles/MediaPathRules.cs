namespace OtioSharp.Bundles;

internal static class MediaPathRules
{
    internal static bool IsAcceptableDecoded(string decoded)
    {
        if (decoded.Contains('\\') || decoded.Contains('?') || decoded.Contains('\0') || decoded.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        var rest = decoded;
        if (rest.Length >= 3 && rest[0] == '/' && char.IsAsciiLetter(rest[1]) && rest[2] == ':')
        {
            rest = rest[3..];
        }
        else if (rest.Length >= 2 && char.IsAsciiLetter(rest[0]) && rest[1] == ':')
        {
            rest = rest[2..];
        }

        return !rest.Contains(':');
    }

    internal static bool IsAcceptableResolved(string fullPath, bool windows) =>
        windows
            ? fullPath.Length >= 3 && char.IsAsciiLetter(fullPath[0]) && fullPath[1] == ':' && fullPath[2] == '\\' && !fullPath.AsSpan(3).Contains('?')
            : fullPath.StartsWith('/');
}
