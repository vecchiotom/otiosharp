# Errors and exception types

Every error this library raises for its own reasons is one of the types below. Each adapter has a base type you can catch.

## Core

`OtioException` reports an error from the native OpenTimelineIO core. Its `Code` is 1000 plus the core outcome, or one of these values from `OtioReadOptions`:

| Code | Constant | Meaning |
| --- | --- | --- |
| 7 | `OtioReadOptions.NestingTooDeepCode` | The document nests deeper than `MaxDepth`. |
| 8 | `OtioReadOptions.DocumentTooLargeCode` | The document is larger than `MaxBytes`. |
| 1005 | none | The document is not valid UTF-8 or contains a NUL character. |
| 1007 | `OtioReadOptions.FileOpenFailedCode` | The file cannot be opened. |

Other exceptions follow .NET conventions: `ArgumentNullException` for a null argument, `ArgumentOutOfRangeException` for an option outside its range, and `KeyNotFoundException` when a dictionary indexer finds no key.

## EDL

All derive from `EdlException`.

| Type | When |
| --- | --- |
| `EdlParseException` | The EDL text is malformed or inconsistent, or exceeds `MaxBytes` or `MaxEvents`. |
| `EdlTimecodeException` | A timecode or frame number is invalid at the rate in use. |
| `EdlNotSupportedException` | The timeline or options cannot be written as an EDL. |

## FCPXML

All derive from `FcpxException`, whose `Code` is a stable kebab-case string. Test the code, not the message.

| Type | Codes |
| --- | --- |
| `FcpxParseException` | `malformed-xml`, `not-fcpxml`, `no-timeline-content`, `not-one-timeline`, `invalid-time`, `invalid-frame-duration`, `invalid-number`, `invalid-marker-completed`, `division-by-zero`, `invalid-encoding`, `unsupported-encoding`, `io-error`, `otio-error` |
| `FcpxLimitException` | `too-deep`, `nesting-too-deep`, `compound-too-deep`, `too-many-elements`, `too-many-attributes`, `too-many-names`, `too-many-objects`, `too-many-items`, `attribute-too-long`, `text-too-long`, `name-too-long`, `value-too-long`, `number-out-of-range`, `copy-limit-exceeded`, `work-limit-exceeded` |
| `FcpxSecurityException` | `dtd-refused` |
| `FcpxUnsupportedException` | `unsupported-element` (read), `unsupported-input`, `otio-error`, and on write the codes listed in [Known differences](Known-differences-from-the-Python-adapters#fcpxml) |

## Bundles

All derive from `BundleException`.

| Type | When |
| --- | --- |
| `BundleFormatException` | Not a zip file, no `content.otio`, a size that disagrees with its header, a duplicate or unexpected entry, or an unsupported version. |
| `BundleUnsafePathException` | An entry name or media path is absolute, has `..`, a drive letter, a backslash, a control character or a reserved Windows name. |
| `BundleLimitException` | A `BundleLimits` value was exceeded. `Limit` names the property. |
| `BundleLinkException` | An entry or media file is a symbolic link or special file. |
| `BundleDestinationException` | The destination exists, or its parent directory is missing. |
| `NotAFileOnDiskException` | A media reference is not a readable local file, or the file changed while it was copied. |
| `BundleNameCollisionException` | Two different media files get the same name. |
| `BundleMediaOutsideRootException` | A media file lies outside every `MediaRoots` directory. |

## Native loading

A native library that is missing or whose ABI version does not match surfaces as a `TypeInitializationException` wrapping an `OtioException`; see [Native packages and platforms](Native-packages-and-platforms#version-mismatch).
