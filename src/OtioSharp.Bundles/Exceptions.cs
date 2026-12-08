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
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public BundleFormatException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>An entry name or media path would leave the bundle or cannot be used safely on every platform: absolute, with "..", a drive letter, a backslash, a control character or a reserved Windows name.</summary>
public sealed class BundleUnsafePathException : BundleException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public BundleUnsafePathException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A limit of <see cref="BundleLimits"/> was exceeded.</summary>
public sealed class BundleLimitException : BundleException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="limit">The name of the <see cref="BundleLimits"/> property that was exceeded, exposed as <see cref="Limit"/>.</param>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public BundleLimitException(string limit, string message, Exception? inner = null)
        : base(message, inner)
    {
        Limit = limit;
    }

    /// <summary>The name of the <see cref="BundleLimits"/> property that was exceeded.</summary>
    public string Limit { get; }
}

/// <summary>An archive entry is a symbolic link or another special file, a media file is a symbolic link or reparse point, or the platform cannot check files safely. Bundles never create links, and never follow a link in an archive or in the last component of a media path. A linked parent directory of a media file is refused only when <see cref="BundleWriteOptions.MediaRoots"/> is set; with <see cref="BundleWriteOptions.AllowAnyLocalFile"/> and no roots it is followed. A media path that names a special file such as a pipe or a device is not a link: it raises <see cref="NotAFileOnDiskException"/> or becomes a missing reference, depending on the media policy.</summary>
public sealed class BundleLinkException : BundleException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public BundleLinkException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>The destination exists and would be overwritten, or its parent directory is missing.</summary>
public sealed class BundleDestinationException : BundleException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public BundleDestinationException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A media reference does not name a regular file on disk (upstream NotAFileOnDisk): the path does not exist or is a pipe, device, directory or another non-regular file, or the target is not a local file URL or path. It is also raised when the file changed while it was being checked or copied. A regular file that exists but cannot be opened, for example because permission is denied, raises <see cref="IOException"/> instead.</summary>
public sealed class NotAFileOnDiskException : BundleException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public NotAFileOnDiskException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>Two different media files would get the same name inside the bundle.</summary>
public sealed class BundleNameCollisionException : BundleException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public BundleNameCollisionException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A media file lies outside every directory of <see cref="BundleWriteOptions.MediaRoots"/>, a media root cannot be resolved, or no roots are set and <see cref="BundleWriteOptions.AllowAnyLocalFile"/> is false.</summary>
public sealed class BundleMediaOutsideRootException : BundleException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public BundleMediaOutsideRootException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>Extracting an .otioz archive failed while its names were being moved into the destination, and some of the names already moved could not be taken back. <see cref="Exception.InnerException"/> is the original failure.</summary>
public sealed class BundleRollbackException : BundleException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="leftBehind">The paths in the destination that this call created and could not remove.</param>
    /// <param name="inner">The original failure.</param>
    public BundleRollbackException(string message, IReadOnlyList<string> leftBehind, Exception inner)
        : base(message, inner)
    {
        LeftBehind = leftBehind;
    }

    /// <summary>The paths in the destination that this call created and could not remove.</summary>
    public IReadOnlyList<string> LeftBehind { get; }
}
