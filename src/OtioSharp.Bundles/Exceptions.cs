// Derived from the OpenTimelineIO otioz and otiod adapters, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Bundles;

/// <summary>The base type of every error the bundle adapters raise for their own reasons.</summary>
public abstract class BundleException : Exception
{
    private protected BundleException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>The archive or directory is not a well formed bundle: not a zip file, no content.otio, a size that disagrees with its header, a duplicate or unexpected entry, or an unsupported version.</summary>
public sealed class BundleFormatException : BundleException
{
    public BundleFormatException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>An entry name or media path would leave the bundle or cannot be used safely on every platform: absolute, with "..", a drive letter, a backslash, a control character or a reserved Windows name.</summary>
public sealed class BundleUnsafePathException : BundleException
{
    public BundleUnsafePathException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A limit of <see cref="BundleLimits"/> was exceeded.</summary>
public sealed class BundleLimitException : BundleException
{
    public BundleLimitException(string limit, string message, Exception? inner = null)
        : base(message, inner)
    {
        Limit = limit;
    }

    /// <summary>The name of the <see cref="BundleLimits"/> property that was exceeded.</summary>
    public string Limit { get; }
}

/// <summary>An archive entry is a symbolic link or another special file, a media file is a symbolic link or reparse point (so is a parent directory when <see cref="BundleWriteOptions.MediaRoots"/> is set), or the platform cannot check files safely; bundles never follow or create links. A media path that names a special file such as a pipe or a device raises <see cref="NotAFileOnDiskException"/> instead.</summary>
public sealed class BundleLinkException : BundleException
{
    public BundleLinkException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>The destination exists and would be overwritten, or its parent directory is missing.</summary>
public sealed class BundleDestinationException : BundleException
{
    public BundleDestinationException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A media reference does not point at a readable local file (upstream NotAFileOnDisk), or the file changed while it was being copied.</summary>
public sealed class NotAFileOnDiskException : BundleException
{
    public NotAFileOnDiskException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>Two different media files would get the same name inside the bundle.</summary>
public sealed class BundleNameCollisionException : BundleException
{
    public BundleNameCollisionException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A media file lies outside every directory of <see cref="BundleWriteOptions.MediaRoots"/>.</summary>
public sealed class BundleMediaOutsideRootException : BundleException
{
    public BundleMediaOutsideRootException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
