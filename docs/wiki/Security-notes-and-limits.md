# Security notes and limits

## Untrusted `.otio` input

`OtioObject.ReadFile`, `ReadString` and `ReadStream` read the content once, check it against `OtioReadOptions` in one linear pass that allocates nothing proportional to the input, and parse that same content. The native parser costs far more than the file size suggests: about 0.7 to 2.1 KiB per OTIO object, up to about 230 bytes per JSON value, and CPU that grows with nesting because it copies each finished subtree into its parent at every level. A hostile 64 MiB file can therefore ask for several GiB or many minutes if only the size is limited, so the options bound the work as well:

| Option | Default | Refused with | Bounds |
| --- | --- | --- | --- |
| `MaxBytes` | 64 MiB | code 8 | the input size (1 to `Int32.MaxValue`) |
| `MaxDepth` | 256 | code 7 | JSON nesting (1 to 1024) |
| `MaxObjects` | 200,000 | code 9 | objects carrying an `OTIO_SCHEMA` key, at any depth; about 420 MiB at the limit |
| `MaxObjectDepth` | 64 | code 10 | OTIO objects nested inside one another, counted apart from JSON nesting (1 to 512); real timelines nest about 5 to 10 levels |
| `MaxValues` | 3,000,000 | code 11 | every JSON value, at any depth; about 700 MiB at the limit |
| `MaxWork` | 33,554,432 | code 12 | the sum over every JSON value of its nesting depth; about 8 seconds of native CPU at the limit |

At the defaults the worst case measured on Linux x64 stays near 1 GiB of native memory and about 8 seconds of CPU, instead of about 5 GiB and about 11 minutes. The native lock is held for the whole parse, so every other OTIO call in the process waits; lower `MaxWork` where that matters. Genuine files at the defaults: a 16 MiB timeline of 100,000 clips uses about 225 MiB and 0.6 seconds. Raise the limits per call for larger trusted files. `OtioReadOptions.Default` is immutable; use `OtioReadOptions.Default with { MaxObjects = 1_000_000 }` to derive a variant.

```csharp readme:read-limits
var limits = new OtioReadOptions { MaxDepth = 64, MaxBytes = 16 };
try
{
    using var untrusted = OtioObject.ReadFile("simple_cut.otio", limits);
}
catch (OtioException error) when (error.Code == OtioReadOptions.DocumentTooLargeCode)
{
    Console.WriteLine($"refused: code {error.Code}");
}
```

- The native parser applies the same checks to every text it parses, including metadata set through the API (with the default limits), and refuses text nested deeper than 1024 levels.
- Objects built through the API are checked for cycles on insert. Writing, cloning and comparing a tree nested deeper than 512 object levels is refused with code 7 (comparison returns `false`), so a deep tree built in code no longer exhausts the native stack on those calls; releasing such a tree is not guarded.
- A native file read refuses anything that is not a regular file (a pipe, a device, a directory) with code 14, and opens files without blocking.
- A file that cannot be opened fails closed with an `OtioException` whose `Code` is `OtioReadOptions.FileOpenFailedCode`.

## FCPXML input

`OtioSharp.Adapters.Fcpx` treats FCPXML as hostile. DTD processing is off and no resolver is set, so entities, external DTDs and XInclude are never processed; a DOCTYPE with anything beyond its name is refused with `FcpxSecurityException`. `FcpxReadOptions` bounds the input size, element depth, element and attribute counts, string lengths, the number of objects built, the total work (`MaxWork`) and the characters copied for every reference to a shared value (`MaxCopiedChars`), and stream reads stop at the limit. Time values are parsed by hand with checked ranges. Media URLs inside a document are data and are never opened. See [FCPXML adapter](FCPXML-adapter).

## File bundles

`OtioSharp.Bundles` reads archives that may be hostile.

- Entry names are checked before anything is read or written: absolute paths, `..` segments, drive letters, alternate data streams, backslashes, control and formatting characters, reserved Windows names and names that differ only by case or Unicode normalization are refused with `BundleUnsafePathException` or `BundleFormatException`.
- Symbolic links and special files in an archive are refused with `BundleLinkException`. When writing, a media file that is itself a link is always refused, and a linked parent directory is refused only when `MediaRoots` is set; with `AllowAnyLocalFile` and no roots it is followed, so use `MediaRoots` for untrusted timelines.
- `BundleLimits` (immutable; `BundleLimits.Default` is shared and read only) caps the entry count (100,000), the size of one entry (64 GiB), the total (256 GiB) and the compression ratio (100 per entry from 256 bytes up, and for the whole archive from 1 MiB up, checked again while extracting). The central directory is checked against the entry limit before it is parsed, zip64 included. Declared sizes and checksums are verified while reading, so a header that lies is refused.
- `content.otio` is read with `OtioReadOptions`, so the size and depth limits of the core apply.
- Writes and extractions go through a temporary name beside the destination and are moved into place; an existing destination is never overwritten unless `BundleWriteOptions.Overwrite` is set for an `.otioz` file.
- `BundleWriteOptions.MediaRoots` confines which local files may be copied into a bundle and must be set for untrusted timelines; without it a write refuses unless `AllowAnyLocalFile` is set.

## Native library location

`OTIOSHARP_NATIVE_DIR` makes OtioSharp load the native library from the directory it names. Treat it like any other library search path and do not let untrusted users set it. The search is closed: only the variable's directory, `runtimes/<rid>/native` and the application directory are tried, and a miss throws `DllNotFoundException` instead of falling back to the operating system search path. See [Native packages and platforms](Native-packages-and-platforms#where-the-library-is-loaded-from).

## Native binary hardening

Native binaries are built with stack protector, `_FORTIFY_SOURCE`, full RELRO and a non-executable stack on Linux, and with control-flow guard, CET compatibility and ASLR on Windows. Exported symbols are restricted to the `otio_` prefix.

## Threading

The OpenTimelineIO object graph is not thread-safe. See [Reading and writing](Reading-and-writing#behavior-notes).
