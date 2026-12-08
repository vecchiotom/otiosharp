# Errors and exception types

Every error this library raises for its own reasons is one of the types below. Each adapter has a base type you can catch.

## Core

`OtioException` reports an error from the native OpenTimelineIO core, and a refusal by a managed check of this library. Its `Code` is one of these values, or 1000 plus the core outcome for an error reported by the OpenTimelineIO core:

| Code | Constant | Meaning |
| --- | --- | --- |
| 1 | none | Bad argument: a null or invalid input. |
| 2 | none | Out of memory. |
| 3 | none | Unknown native failure. |
| 4 | none | The object does not support the key. |
| 5 | none | The insert would create a cycle. |
| 6 | none | A value is out of range, such as a number that does not fit 32 bits. |
| -1 | none | The native library loaded, but its ABI version does not match the managed library. |
| 7 | `OtioReadOptions.NestingTooDeepCode` | The document nests deeper than `MaxDepth`. Also raised for malformed metadata JSON, for cyclic or too deeply nested metadata writes, and for writing or cloning an object tree nested deeper than 64 levels. |
| 8 | `OtioReadOptions.DocumentTooLargeCode` | The document is larger than `MaxBytes`. |
| 9 | `OtioReadOptions.TooManyObjectsCode` | The document holds more OTIO objects than `MaxObjects`. Also raised when a write, clone or search walks more than 1,000,000 nodes of an object tree (300,000 when comparing). |
| 10 | `OtioReadOptions.ObjectsTooDeepCode` | OTIO objects nest deeper than `MaxObjectDepth`. |
| 11 | `OtioReadOptions.TooManyValuesCode` | The document holds more JSON values than `MaxValues`. |
| 12 | `OtioReadOptions.TooMuchWorkCode` | The document costs more to parse than `MaxWork`. |
| 13 | `OtioReadOptions.ObjectReferencesCode` | The document uses object references (an `OTIO_REF_ID` key), which are refused. |
| 14 | `OtioReadOptions.NotRegularFileCode` | A native file read targeted something other than a regular file. |
| 1005 | none | The document is not valid UTF-8 or contains a NUL character. |
| 1007 | `OtioReadOptions.FileOpenFailedCode` | The file cannot be opened. |

Other exceptions follow .NET conventions: `ArgumentNullException` for a null argument, `ArgumentOutOfRangeException` for an option outside its range, and `KeyNotFoundException` when a dictionary indexer finds no key.

## EDL

All derive from `EdlException`.

| Type | When |
| --- | --- |
| `EdlParseException` | The EDL text is malformed or inconsistent, or exceeds a read limit (`MaxBytes`, `MaxEvents`, `MaxCommentLines`, `MaxCommentLinesPerEvent`, `MaxMarkers`, `MaxMarkersPerEvent`, `MaxObjects` or the line length), or is not valid text (`EdlLimit.InvalidText`). `EdlParseException.Limit` says which. Also raised when a stream or reader you pass in fails with an `IOException`, is disposed, or cannot be read; the original exception is the inner exception. |
| `EdlTimecodeException` | A timecode or frame number is invalid at the rate in use. |
| `EdlNotSupportedException` | The timeline or options cannot be written as an EDL, or the track to write has more than `Cmx3600WriteOptions.MaxEvents` children, or more than `MaxFallbackChildren` children that need a slow position lookup (more than 16 distinct rates). |

## FCPXML

All derive from `FcpxException`, whose `Code` is a stable kebab-case string. Test the code, not the message. The lists are complete for this version; the codes are checked against the source.

| Type | Codes |
| --- | --- |
| `FcpxParseException` | `malformed-xml`, `not-fcpxml`, `no-timeline-content`, `not-one-timeline`, `missing-element`, `missing-attribute`, `missing-resource`, `orphan-element`, `invalid-time`, `invalid-frame-duration`, `invalid-number`, `invalid-marker-completed`, `division-by-zero`, `invalid-encoding`, `unsupported-encoding`, `io-error`, `otio-error`. `io-error` also covers a file that cannot be opened and a stream you pass in that fails, is disposed or cannot be read. |
| `FcpxLimitException` | `input-too-large`, `too-deep`, `nesting-too-deep`, `compound-too-deep`, `too-many-elements`, `too-many-attributes`, `too-many-names`, `too-many-objects`, `too-many-items`, `attribute-too-long`, `text-too-long`, `name-too-long`, `value-too-long`, `number-out-of-range`, `copy-limit-exceeded`, `work-limit-exceeded`, `output-limit-exceeded` |
| `FcpxSecurityException` | `dtd-refused` |
| `FcpxUnsupportedException` | `unsupported-element` (read); `unsupported-input`, `otio-error`; on write `connected-clip-without-parent`, `internal-structure`, `invalid-metadata`, `invalid-xml-character`, `invalid-xml-name`, `missing-available-range`, `missing-source-range`, `unsupported-disabled`, `unsupported-effect`, `unsupported-frame-rate`, `unsupported-media-reference`, `unsupported-nesting`, `unsupported-track-kind`, `unsupported-transition`. What to do about each is in [Known differences](Known-differences-from-the-Python-adapters#fcpxml). |

## Bundles

All derive from `BundleException`.

| Type | When |
| --- | --- |
| `BundleFormatException` | Not a zip file, no `content.otio`, a size that disagrees with its header, a duplicate or unexpected entry, or an unsupported version. |
| `BundleUnsafePathException` | An entry name or media path is absolute, has `..`, a drive letter, a backslash, a control character or a reserved Windows name. |
| `BundleLimitException` | A `BundleLimits` value was exceeded. `Limit` names the property: `MaxEntries`, `MaxEntryBytes`, `MaxTotalBytes`, `MaxCompressionRatio`, `MaxEntryNameBytes`, `MaxPathDepth` or `MaxTotalNameBytes`. |
| `BundleRollbackException` | Extraction failed while moving names into the destination and some names already moved could not be taken back. `LeftBehind` lists the paths; `InnerException` is the original failure. |
| `BundleLinkException` | An archive entry is a symbolic link or special file, a media file is a symbolic link, or the platform cannot check files safely. A media file that is a device or FIFO raises `NotAFileOnDiskException` or becomes a missing reference. |
| `BundleDestinationException` | The destination exists, or its parent directory is missing. |
| `NotAFileOnDiskException` | A media reference does not name a regular file on disk (it does not exist, or is a pipe, device, directory or other non-regular file), or the file changed while it was checked or copied. A regular file that exists but cannot be opened, such as one with permission denied, raises `IOException`. |
| `BundleNameCollisionException` | Two different media files get the same name. |
| `BundleMediaOutsideRootException` | A media file lies outside every `MediaRoots` directory, a root cannot be resolved, or no roots are set and `AllowAnyLocalFile` is false. |

## Native loading

A native library that cannot be found surfaces as a `TypeInitializationException` whose inner exception is a `DllNotFoundException`; its message lists every location searched, and says so when the platform has no native package. The operating system default search path is never used. A library whose ABI version does not match surfaces as a `TypeInitializationException` wrapping an `OtioException` with `Code` -1. See [Native packages and platforms](Native-packages-and-platforms#version-mismatch).

An `.otioz` write or extraction can also raise a plain `IOException` or `UnauthorizedAccessException` from the file system, for example when the destination changes while names are moved into it or a path cannot be created.
