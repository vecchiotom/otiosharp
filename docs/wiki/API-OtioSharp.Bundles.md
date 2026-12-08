# Namespace OtioSharp.Bundles

| Type | Kind | Summary |
| --- | --- | --- |
| [`BundleDestinationException`](#bundledestinationexception) | sealed class | The destination exists and would be overwritten, or its parent directory is missing. |
| [`BundleException`](#bundleexception) | abstract class | The base type of every error the bundle adapters raise for their own reasons. |
| [`BundleFormatException`](#bundleformatexception) | sealed class | The archive or directory is not a well formed bundle: not a zip file, no content.otio, a size that disagrees with its header, a duplicate or unexpected entry, or an unsupported version. |
| [`BundleLimitException`](#bundlelimitexception) | sealed class | A limit of `BundleLimits` was exceeded. |
| [`BundleLimits`](#bundlelimits) | sealed class | Limits that protect against hostile archives and runaway media sets. The shared `Default` instance is immutable; derive another with `Default with { MaxEntries = 1000 }`. |
| [`BundleLinkException`](#bundlelinkexception) | sealed class | An archive entry is a symbolic link or another special file, a media file is a symbolic link or reparse point, or the platform cannot check files safely. Bundles never create links, and never follow a link in an archive or in the last component of a media path. A linked parent directory of a media file is refused only when `MediaRoots` is set; with `AllowAnyLocalFile` and no roots it is followed. A media path that names a special file such as a pipe or a device is not a link: it raises `NotAFileOnDiskException` or becomes a missing reference, depending on the media policy. |
| [`BundleMediaOutsideRootException`](#bundlemediaoutsiderootexception) | sealed class | A media file lies outside every directory of `MediaRoots`, a media root cannot be resolved, or no roots are set and `AllowAnyLocalFile` is false. |
| [`BundleNameCollisionException`](#bundlenamecollisionexception) | sealed class | Two different media files would get the same name inside the bundle. |
| [`BundleReadOptions`](#bundlereadoptions) | sealed class | Options for reading a bundle. |
| [`BundleRollbackException`](#bundlerollbackexception) | sealed class | Extracting an .otioz archive failed while its names were being moved into the destination, and some of the names already moved could not be taken back. `InnerException` is the original failure. |
| [`BundleUnsafePathException`](#bundleunsafepathexception) | sealed class | An entry name or media path would leave the bundle or cannot be used safely on every platform: absolute, with "..", a drive letter, a backslash, a control character or a reserved Windows name. |
| [`BundleWriteOptions`](#bundlewriteoptions) | sealed class | Options for writing a bundle. Names follow the upstream adapter arguments. |
| [`BundleWriteResult`](#bundlewriteresult) | sealed class | What a write call stored, or would store when `DryRun` is set. |
| [`MediaReferencePolicy`](#mediareferencepolicy) | enum | How media references are treated when a bundle is written. It mirrors upstream `MediaReferencePolicy`. |
| [`NameCollisionPolicy`](#namecollisionpolicy) | enum | What happens when two different media files have the same file name. |
| [`NotAFileOnDiskException`](#notafileondiskexception) | sealed class | A media reference does not name a regular file on disk (upstream NotAFileOnDisk): the path does not exist or is a pipe, device, directory or another non-regular file, or the target is not a local file URL or path. It is also raised when the file changed while it was being checked or copied. A regular file that exists but cannot be opened, for example because permission is denied, raises `IOException` instead. |
| [`OtioBundle`](#otiobundle) | static class | Reads and writes OpenTimelineIO file bundles: .otioz (a zip archive) and .otiod (a directory). Both hold `content.otio`, `version.txt` (OTIOZ) and the local media in a flat `media` directory. |

## `BundleDestinationException`

```csharp
public sealed class BundleDestinationException : BundleException
```

The destination exists and would be overwritten, or its parent directory is missing.

### Constructors

- `BundleDestinationException(string message, Exception inner = null)` - Creates the exception.


## `BundleException`

```csharp
public abstract class BundleException : Exception
```

The base type of every error the bundle adapters raise for their own reasons.


## `BundleFormatException`

```csharp
public sealed class BundleFormatException : BundleException
```

The archive or directory is not a well formed bundle: not a zip file, no content.otio, a size that disagrees with its header, a duplicate or unexpected entry, or an unsupported version.

### Constructors

- `BundleFormatException(string message, Exception inner = null)` - Creates the exception.


## `BundleLimitException`

```csharp
public sealed class BundleLimitException : BundleException
```

A limit of `BundleLimits` was exceeded.

### Constructors

- `BundleLimitException(string limit, string message, Exception inner = null)` - Creates the exception.

### Properties

- `string Limit { get; }` - The name of the `BundleLimits` property that was exceeded.


## `BundleLimits`

```csharp
public sealed class BundleLimits : IEquatable<BundleLimits>
```

Limits that protect against hostile archives and runaway media sets. The shared `Default` instance is immutable; derive another with `Default with { MaxEntries = 1000 }`.

### Constructors

- `BundleLimits()`

### Properties

- `static BundleLimits Default { get; }` - The limits used when a call does not pass its own: 100,000 entries, 64 GiB per entry, 256 GiB in total, a compression ratio of 100, entry names of 1,024 bytes and 64 levels, and 16 MiB of entry names in total.
- `int MaxCompressionRatio { get; init; }` - The largest ratio of uncompressed to compressed size accepted: for one entry of at least 256 bytes, and for the whole archive once it holds at least 1 MiB. Default 100; valid values 1 to 100,000, otherwise the setter throws `ArgumentOutOfRangeException`. Exceeding it throws `BundleLimitException` whose `Limit` is "MaxCompressionRatio". It is checked when reading and extracting an .otioz archive, never when writing.
- `int MaxEntries { get; init; }` - The largest number of archive entries, or, when writing, media files plus 2 for the two fixed files (counted the same for an .otiod directory, which has one fixed file). Default 100,000; valid values 1 to 10,000,000, otherwise the setter throws `ArgumentOutOfRangeException`. Exceeding it throws `BundleLimitException` whose `Limit` is "MaxEntries".
- `long MaxEntryBytes { get; init; }` - The largest uncompressed size of one entry or one media file, in bytes. Default 64 GiB; must be positive, otherwise the setter throws `ArgumentOutOfRangeException`. Exceeding it throws `BundleLimitException` whose `Limit` is "MaxEntryBytes".
- `int MaxEntryNameBytes { get; init; }` - The largest length of one archive entry name, in bytes as stored in the central directory. Default 1,024; valid values 1 to 65,535, otherwise the setter throws `ArgumentOutOfRangeException`. Checked on the central directory before any entry is materialised when reading an .otioz archive. Exceeding it throws `BundleLimitException` whose `Limit` is "MaxEntryNameBytes".
- `int MaxPathDepth { get; init; }` - The largest number of path levels in one archive entry name, so "media/a/b.mov" is 3 levels deep. Default 64; valid values 1 to 65,535, otherwise the setter throws `ArgumentOutOfRangeException`. Checked on the central directory before any entry is materialised when reading an .otioz archive. Exceeding it throws `BundleLimitException` whose `Limit` is "MaxPathDepth".
- `long MaxTotalBytes { get; init; }` - The largest sum of uncompressed entry sizes, in bytes. Default 256 GiB; must be positive, otherwise the setter throws `ArgumentOutOfRangeException`. Exceeding it throws `BundleLimitException` whose `Limit` is "MaxTotalBytes".
- `long MaxTotalNameBytes { get; init; }` - The largest sum of the lengths of all archive entry names, in bytes. Memory used for the names is proportional to this sum. Default 16 MiB; must be positive, otherwise the setter throws `ArgumentOutOfRangeException`. Checked on the central directory before any entry is materialised when reading an .otioz archive. Exceeding it throws `BundleLimitException` whose `Limit` is "MaxTotalNameBytes".


## `BundleLinkException`

```csharp
public sealed class BundleLinkException : BundleException
```

An archive entry is a symbolic link or another special file, a media file is a symbolic link or reparse point, or the platform cannot check files safely. Bundles never create links, and never follow a link in an archive or in the last component of a media path. A linked parent directory of a media file is refused only when `MediaRoots` is set; with `AllowAnyLocalFile` and no roots it is followed. A media path that names a special file such as a pipe or a device is not a link: it raises `NotAFileOnDiskException` or becomes a missing reference, depending on the media policy.

### Constructors

- `BundleLinkException(string message, Exception inner = null)` - Creates the exception.


## `BundleMediaOutsideRootException`

```csharp
public sealed class BundleMediaOutsideRootException : BundleException
```

A media file lies outside every directory of `MediaRoots`, a media root cannot be resolved, or no roots are set and `AllowAnyLocalFile` is false.

### Constructors

- `BundleMediaOutsideRootException(string message, Exception inner = null)` - Creates the exception.


## `BundleNameCollisionException`

```csharp
public sealed class BundleNameCollisionException : BundleException
```

Two different media files would get the same name inside the bundle.

### Constructors

- `BundleNameCollisionException(string message, Exception inner = null)` - Creates the exception.


## `BundleReadOptions`

```csharp
public sealed class BundleReadOptions : IEquatable<BundleReadOptions>
```

Options for reading a bundle.

### Constructors

- `BundleReadOptions()`

### Properties

- `bool AbsoluteMediaReferencePaths { get; init; }` - OTIOD only: rewrite the media references to absolute file URLs inside the bundle directory (upstream `absolute_media_reference_paths`). Default false.
- `bool AllowUnexpectedEntries { get; init; }` - OTIOZ only: accept entries other than version.txt, content.otio and media/. They are validated like all others and extracted by `ExtractOtioz`. Default false.
- `OtioReadOptions ContentOptions { get; init; }` - The size and depth limits applied to content.otio. Default `Default`.
- `static BundleReadOptions Default { get; }` - The options used when a call does not pass its own.
- `BundleLimits Limits { get; init; }` - The archive limits. They apply to .otioz reading and extraction only; reading an .otiod directory does not use them. Default `Default`.


## `BundleRollbackException`

```csharp
public sealed class BundleRollbackException : BundleException
```

Extracting an .otioz archive failed while its names were being moved into the destination, and some of the names already moved could not be taken back. `InnerException` is the original failure.

### Constructors

- `BundleRollbackException(string message, IReadOnlyList<string> leftBehind, Exception inner)` - Creates the exception.

### Properties

- `IReadOnlyList<string> LeftBehind { get; }` - The paths in the destination that this call created and could not remove.


## `BundleUnsafePathException`

```csharp
public sealed class BundleUnsafePathException : BundleException
```

An entry name or media path would leave the bundle or cannot be used safely on every platform: absolute, with "..", a drive letter, a backslash, a control character or a reserved Windows name.

### Constructors

- `BundleUnsafePathException(string message, Exception inner = null)` - Creates the exception.


## `BundleWriteOptions`

```csharp
public sealed class BundleWriteOptions : IEquatable<BundleWriteOptions>
```

Options for writing a bundle. Names follow the upstream adapter arguments.

### Constructors

- `BundleWriteOptions()`

### Properties

- `bool AllowAnyLocalFile { get; init; }` - When `MediaRoots` is null, a write throws `BundleMediaOutsideRootException` unless this is true, because a timeline can name any readable file. Set `MediaRoots` for every timeline you did not write yourself. Hard links inside a root are accepted on purpose. Default false.
- `bool DeduplicateIdenticalFiles { get; init; }` - When true (the default), media files with identical content are stored once and every reference points at that copy.
- `static BundleWriteOptions Default { get; }` - The options used when a call does not pass its own.
- `bool DryRun { get; init; }` - When true, nothing is written and the result reports what would be written (upstream `dryrun`). Default false.
- `BundleLimits Limits { get; init; }` - The limits applied to the media set when planning a write: the entry count (`MaxEntries`) and the entry and total sizes. `MaxCompressionRatio` is not checked on write. Default `Default`.
- `string MediaBaseDirectory { get; init; }` - The directory that relative media paths are resolved against. Default: the current directory, as upstream.
- `MediaReferencePolicy MediaPolicy { get; init; }` - How media references are treated. Default `ErrorIfNotFile`.
- `IReadOnlyList<string> MediaRoots { get; init; }` - When set, only media files below one of these directories are copied; any other file throws `BundleMediaOutsideRootException`. Links below a root are refused, never followed. Roots are resolved once when the write is planned. Must be set for untrusted timelines. Default null, which requires `AllowAnyLocalFile`.
- `NameCollisionPolicy NameCollisions { get; init; }` - What happens when two different media files have the same name. Default `Error`.
- `bool Overwrite { get; init; }` - OTIOZ only: replace an existing regular file at the destination. Directories are never replaced. Default false.


## `BundleWriteResult`

```csharp
public sealed class BundleWriteResult : IEquatable<BundleWriteResult>
```

What a write call stored, or would store when `DryRun` is set.

### Constructors

- `BundleWriteResult(string Path, long MediaBytes, IReadOnlyList<string> MediaEntries, int ReplacedWithMissing)` - What a write call stored, or would store when `DryRun` is set.

### Properties

- `long MediaBytes { get; init; }` - The total size of the media files in the bundle (upstream dryrun result).
- `IReadOnlyList<string> MediaEntries { get; init; }` - The bundle-relative names of the media files, such as "media/shot.mov".
- `string Path { get; init; }` - The bundle path, or null for a dry run.
- `int ReplacedWithMissing { get; init; }` - How many media references were replaced by missing references.


## `MediaReferencePolicy`

```csharp
public enum MediaReferencePolicy
```

How media references are treated when a bundle is written. It mirrors upstream `MediaReferencePolicy`.

### Values

- `ErrorIfNotFile = 0` - A reference that is not an existing local file throws `NotAFileOnDiskException` (upstream ErrorIfNotFile, the default).
- `MissingIfNotFile = 1` - A reference that is not an existing local file becomes a missing reference (upstream MissingIfNotFile).
- `AllMissing = 2` - Every media reference becomes a missing reference and no media is copied (upstream AllMissing).


## `NameCollisionPolicy`

```csharp
public enum NameCollisionPolicy
```

What happens when two different media files have the same file name.

### Values

- `Error = 0` - Throw `BundleNameCollisionException` (upstream behavior, the default).
- `Rename = 1` - Keep the first file's name and add "-2", "-3" and so on before the extension of the others.


## `NotAFileOnDiskException`

```csharp
public sealed class NotAFileOnDiskException : BundleException
```

A media reference does not name a regular file on disk (upstream NotAFileOnDisk): the path does not exist or is a pipe, device, directory or another non-regular file, or the target is not a local file URL or path. It is also raised when the file changed while it was being checked or copied. A regular file that exists but cannot be opened, for example because permission is denied, raises `IOException` instead.

### Constructors

- `NotAFileOnDiskException(string message, Exception inner = null)` - Creates the exception.


## `OtioBundle`

```csharp
public static class OtioBundle
```

Reads and writes OpenTimelineIO file bundles: .otioz (a zip archive) and .otiod (a directory). Both hold `content.otio`, `version.txt` (OTIOZ) and the local media in a flat `media` directory.

### Methods

- `static BundleWriteResult WriteOtiod(OtioObject timeline, string path, BundleWriteOptions options = null)` - Writes the timeline and its local media to an .otiod directory. The directory must not exist; it is built beside the destination and moved into place; on failure the removal of the temporary directory is best effort.
- `static BundleWriteResult WriteOtioz(OtioObject timeline, string path, BundleWriteOptions options = null)` - Writes the timeline and its local media to an .otioz zip archive. The media references of the written copy point into `media/`; the input is not changed. The archive is built beside the destination and moved into place, so a failed write normally leaves nothing behind; the removal of the temporary file is best effort. When `Overwrite` replaces an existing regular file on Linux or macOS, the new file gets the existing file's permission bits (not setuid, setgid or sticky) from the moment it is created; owner, group, extended attributes and ACLs are not carried over, and a destination that is a symbolic link is refused, never followed. A new file is created owner-only (0600) on Linux and macOS. On Windows the replacement takes the inherited permissions of the directory.
- `static OtioObject ExtractOtioz(string path, string directory, BundleReadOptions options = null)` - Reads the timeline of an .otioz archive and extracts its contents into an existing directory (upstream `extract_to_directory`). Nothing is overwritten: if the media directory or any extracted name already exists, the call throws before writing.
- `static OtioObject ReadOtiod(string directory, BundleReadOptions options = null)` - Reads the timeline of an .otiod directory. With `AbsoluteMediaReferencePaths` the media references become absolute file URLs inside the directory; a reference that is not a safe relative path throws `BundleUnsafePathException`.
- `static OtioObject ReadOtioz(string path, BundleReadOptions options = null)` - Reads the timeline of an .otioz archive. Only content.otio is decompressed; the archive is checked against the limits and every entry name is validated first.

### Fields

- `const string ContentFileName = content.otio` - The name of the timeline file in a bundle.
- `const string MediaDirectoryName = media` - The name of the media directory in a bundle.
- `const string Version = 1.0.0` - The bundle version written to `VersionFileName`.
- `const string VersionFileName = version.txt` - The name of the version file in an OTIOZ bundle.

