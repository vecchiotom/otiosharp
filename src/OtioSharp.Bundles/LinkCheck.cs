namespace OtioSharp.Bundles;

internal static class LinkCheck
{
    internal static bool IsLink(string path)
    {
        try
        {
            if (new FileInfo(path).LinkTarget is not null)
            {
                return true;
            }

            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    internal static bool ExistsOrIsLink(string path) => File.Exists(path) || Directory.Exists(path) || IsLink(path);

    internal static void ThrowIfLinkBelow(string root, string[] segments, string display)
    {
        var current = root;
        foreach (var segment in segments)
        {
            current = Path.Combine(current, segment);
            if (IsLink(current))
            {
                throw new BundleLinkException($"The path '{EntryNames.Printable(display)}' goes through a symbolic link, which is never followed.");
            }
        }
    }
}
