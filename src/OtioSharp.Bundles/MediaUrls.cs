using System.Text;

namespace OtioSharp.Bundles;

internal static class MediaUrls
{
    internal static bool TryResolveLocal(string url, string baseDirectory, out string fullPath, out string reason)
    {
        fullPath = string.Empty;
        reason = string.Empty;
        var end = url.AsSpan().IndexOfAny('?', '#');
        var withoutQuery = end >= 0 ? url[..end] : url;
        var scheme = SchemeOf(withoutQuery, out var rest);
        string path;
        if (scheme is null)
        {
            path = withoutQuery;
        }
        else if (scheme == "file")
        {
            if (rest.StartsWith("//", StringComparison.Ordinal))
            {
                var slash = rest.IndexOf('/', 2);
                var authority = slash < 0 ? rest[2..] : rest[2..slash];
                path = slash < 0 ? string.Empty : rest[slash..];
                if (authority.Length > 0 && !authority.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                {
                    reason = "target_url is not a file scheme url (start with url:)";
                    return false;
                }
            }
            else
            {
                path = rest;
            }
        }
        else
        {
            reason = "target_url is not a file scheme url (start with url:)";
            return false;
        }

        var decoded = Uri.UnescapeDataString(path);
        if (decoded.Contains('\0'))
        {
            throw new BundleUnsafePathException("A media path contains a NUL character.");
        }

        if (OperatingSystem.IsWindows() && decoded.Length >= 3 && decoded[0] == '/' && decoded[2] == ':' && char.IsAsciiLetter(decoded[1]))
        {
            decoded = decoded[1..];
        }

        try
        {
            fullPath = Path.GetFullPath(decoded, baseDirectory);
        }
        catch (ArgumentException error)
        {
            throw new BundleUnsafePathException("A media path is not valid: " + EntryNames.Printable(decoded), error);
        }

        if (OperatingSystem.IsWindows() && fullPath.StartsWith(@"\\", StringComparison.Ordinal))
        {
            fullPath = string.Empty;
            reason = "target_url is not a file scheme url (start with url:)";
            return false;
        }

        return true;
    }

    internal static string? SchemeOf(string url, out string rest)
    {
        rest = url;
        var colon = url.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || !char.IsAsciiLetter(url[0]))
        {
            return null;
        }

        for (var index = 0; index < colon; index++)
        {
            var current = url[index];
            if (!(char.IsAsciiLetterOrDigit(current) || current is '+' or '-' or '.'))
            {
                return null;
            }
        }

        rest = url[(colon + 1)..];
        return url[..colon].ToLowerInvariant();
    }

    internal static string[] RelativeSegments(string url)
    {
        var end = url.AsSpan().IndexOfAny('?', '#');
        var withoutQuery = end >= 0 ? url[..end] : url;
        if (SchemeOf(withoutQuery, out _) is not null)
        {
            throw new BundleUnsafePathException($"Unsafe media reference '{EntryNames.Printable(url)}': it is not a relative path.");
        }

        return EntryNames.SplitPath(Uri.UnescapeDataString(withoutQuery), false, out _);
    }

    internal static string FileUrl(string fullPath)
    {
        var builder = new StringBuilder("file://");
        var normalized = OperatingSystem.IsWindows() ? fullPath.Replace('\\', '/') : fullPath;
        if (!normalized.StartsWith('/'))
        {
            builder.Append('/');
        }

        builder.Append(EscapeSpecials(normalized));
        return builder.ToString();
    }

    private static string EscapeSpecials(string path)
    {
        var builder = new StringBuilder(path.Length);
        foreach (var character in path)
        {
            if (character is '%' or '?' or '#')
            {
                builder.Append('%').Append(((int)character).ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
