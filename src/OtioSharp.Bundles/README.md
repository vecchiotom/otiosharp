# OtioSharp.Bundles

OTIOZ and OTIOD file bundles for [OtioSharp](https://github.com/vecchiotom/otiosharp): a C# port of the
OpenTimelineIO `otioz` and `otiod` adapters. A bundle holds a timeline and the local media it
references, so a cut can be handed off as one file or one directory, with no Python and no extra
native install.

    dotnet add package OtioSharp.Bundles --prerelease

```csharp
using OtioSharp;
using OtioSharp.Bundles;

using var timeline = new Timeline { Name = "hand-off" };
OtioBundle.WriteOtioz(timeline, "hand-off.otioz", new BundleWriteOptions { MediaBaseDirectory = "media-source", MediaRoots = ["media-source"] });
using var packed = (Timeline)OtioBundle.ReadOtioz("hand-off.otioz");
```

## Layout

An `.otioz` is a zip archive, an `.otiod` a directory:

    content.otio     the timeline; media references are "media/<name>" or missing references
    version.txt      "1.0.0" (OTIOZ only)
    media/<name>     the media files, flat, one entry per distinct file

Names inside the bundle use `/` on every platform. Media in an `.otioz` is stored uncompressed.

## Options

| Upstream | C# |
| --- | --- |
| `media_policy` (`ErrorIfNotFile`, `MissingIfNotFile`, `AllMissing`) | `BundleWriteOptions.MediaPolicy` |
| `dryrun` | `BundleWriteOptions.DryRun`; `BundleWriteResult.MediaBytes` is the size of the media the bundle would hold (upstream's number, except that a file stored once for several references counts once) |
| `extract_to_directory` | `OtioBundle.ExtractOtioz(path, directory)` |
| `absolute_media_reference_paths` | `BundleReadOptions.AbsoluteMediaReferencePaths` |
| (cwd for relative media) | `BundleWriteOptions.MediaBaseDirectory` |

`MediaRoots` MUST be set for any timeline you did not write yourself: without it a timeline can pull any
readable file into the bundle, so a write refuses (`BundleMediaOutsideRootException`) unless
`AllowAnyLocalFile` is set. Hard links inside a root are accepted on purpose.

Added here: `NameCollisions`, `DeduplicateIdenticalFiles`, `Overwrite` (OTIOZ files only),
`MediaRoots`, `AllowAnyLocalFile`, `Limits` and `AllowUnexpectedEntries`. All option types are immutable; derive a variant
with `with`. The shared `Default` instances are read only and there is no process-wide setting.

## Errors

All derive from `BundleException`; nothing is skipped or repaired silently.

- `NotAFileOnDiskException`: a media reference is not an existing local file (upstream `NotAFileOnDisk`).
- `BundleNameCollisionException`: two different media files share a name.
- `BundleFormatException`: not a zip file, no `content.otio`, a size or checksum that disagrees with its
  header, duplicate or unexpected entries, an unsupported version.
- `BundleUnsafePathException`: an entry name or media path that is absolute, contains `..`, a drive
  letter, a backslash, a control character or a reserved Windows name.
- `BundleLimitException`: a `BundleLimits` property was exceeded; `Limit` names it.
- `BundleLinkException`: a symbolic link or special file in an archive, or a linked media file. A media
  file that is a device, pipe or other special file throws `NotAFileOnDiskException`.
- `BundleDestinationException`: the destination exists, or its parent does not.
- `BundleMediaOutsideRootException`: media outside `MediaRoots`.

Errors from parsing `content.otio` are `OtioException`, as everywhere in OtioSharp.

## Security

- Archive entry names are validated before anything is read or written. Absolute paths, `..`, drive
  letters, backslashes, control and formatting characters, trailing dots and spaces, reserved Windows
  names, alternate data streams and names that collide by case or Unicode normalization are refused.
- Symbolic links, devices and other special files in an archive are refused. A linked media file is
  never followed. With `MediaRoots` set, a linked directory below a root is refused too; without roots
  only the final path component is checked, so a linked parent directory is followed.
- `BundleLimits` bounds the entry count (100,000), the size of one entry (64 GiB), the total
  uncompressed size (256 GiB) and the compression ratio (100, per entry from 256 bytes up, and for the archive as a whole from 1 MiB
  up, checked again while extracting). The count
  is taken from the end-of-central-directory record, zip64 included, before the directory is parsed.
  Declared sizes and CRC-32 values are verified while reading.
- `content.otio` is read with `OtioReadOptions` (size and nesting depth).
- Media files are always opened without following links and checked by handle (regular file, same
  identity as when planned, inside the roots); the planning, hashing and copying steps each open and
  check the file. `MediaRoots` are resolved once when the write is planned;
  a root that is retargeted afterwards makes the write fail.
- Writes build the bundle under a temporary name beside the destination and move it into place. A
  failed write leaves nothing behind. Extraction writes into a temporary directory first and never
  overwrites an existing file or directory.
- Media references on write may be absolute or use `..`; they are resolved, checked and confined by
  `MediaRoots`. The path rules for archive entries do not apply to the files being packed.
- Only `file:` URLs and relative paths are copied. `http:`, network (`file://host/...`) and every other
  scheme are never opened.

## Differences from upstream

- Identical files are stored once, even under different names; upstream refuses equal basenames and
  stores each path. Different files with one name still throw by default, as upstream does.
- Names are compared case-insensitively and after normalization, and names that are unsafe on another
  platform are refused on write.
- File names are percent-escaped in `target_url` only for `%`, `?` and `#`; upstream writes them raw,
  which makes a file called `50%.mov` unreadable.
- Replaced references keep their name, available range and metadata. Upstream's copy does not take
  effect, so the replacement carries only `missing_reference_because` and `original_target_url`.
  `original_target_url` is added only when the replaced reference had a URL; upstream raises
  `AttributeError` for other reference types under `AllMissing`.
- Every media reference of a clip is bundled, not only the active one.
- Network (UNC) paths are treated as not local. `OTIOZ` writes are never in place, and
  `Overwrite` is off by default. Directories are never replaced.
- Extraction needs an existing directory, as upstream, but never overwrites any file, and unexpected
  archive entries are refused unless allowed.
- A dry run counts a file shared by several references once, as the archive would store it.
- `version.txt` is checked on read: a major version other than 1 is refused.
- Making `.otiod` paths absolute throws for any reference that is not a safe relative path; upstream
  joins whatever it finds.
- Linked or unsafe media throws even under `MissingIfNotFile`; that policy only covers files that are
  absent, not files, or not local.
- Writing needs an existing parent directory for `.otioz` as well, and `MediaRoots` or
  `AllowAnyLocalFile` must be set.
- The archive is stored with fixed timestamps and attributes so equal input gives equal archives.

## Parity

The behavior is checked against the Python adapters as a test oracle, never at run time. See
`tests/ParityBundles/README.md` in the repository.

## License

Apache-2.0. The adapter logic is derived from the OpenTimelineIO `otioz`, `otiod` and
`file_bundle_utils` modules, Copyright Contributors to the OpenTimelineIO project, also Apache-2.0.
