# Security notes and limits

## Untrusted `.otio` input

`OtioObject.ReadFile`, `ReadString` and `ReadStream` read the content once, check its size and nesting depth against `OtioReadOptions`, and parse that same content. The defaults are 256 nesting levels and 64 MiB. Change them by passing your own `OtioReadOptions` to a call (`OtioReadOptions.Default` is immutable; use `OtioReadOptions.Default with { MaxDepth = 64 }` to derive one); `MaxDepth` accepts 1 to 1024 and `MaxBytes` accepts 1 to `Int32.MaxValue`.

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

- The native parser has its own guard and refuses text nested deeper than 1024 levels.
- Objects built through the API are checked for cycles on insert. A very deep tree built in code can still exhaust the native stack when cloned or serialized.
- A file that cannot be opened fails closed with an `OtioException` whose `Code` is `OtioReadOptions.FileOpenFailedCode`.

## FCPXML input

`OtioSharp.Adapters.Fcpx` treats FCPXML as hostile. DTD processing is off and no resolver is set, so entities, external DTDs and XInclude are never processed; a DOCTYPE with anything beyond its name is refused with `FcpxSecurityException`. `FcpxReadOptions` bounds the input size, element depth, element and attribute counts, string lengths, the number of objects built, the total work (`MaxWork`) and the characters copied for every reference to a shared value (`MaxCopiedChars`), and stream reads stop at the limit. Time values are parsed by hand with checked ranges. Media URLs inside a document are data and are never opened. See [FCPXML adapter](FCPXML-adapter).

## File bundles

`OtioSharp.Bundles` reads archives that may be hostile.

- Entry names are checked before anything is read or written: absolute paths, `..` segments, drive letters, alternate data streams, backslashes, control and formatting characters, reserved Windows names and names that differ only by case or Unicode normalization are refused with `BundleUnsafePathException` or `BundleFormatException`.
- Symbolic links and special files in an archive are refused with `BundleLinkException`. When writing, a media file that is itself a link is always refused, and a linked parent directory is refused only when `MediaRoots` is set; with `AllowAnyLocalFile` and no roots it is followed, so use `MediaRoots` for untrusted timelines.
- `BundleLimits` (immutable; `BundleLimits.Default` is shared and read only) caps the entry count (100,000), the size of one entry (64 GiB), the total (256 GiB) and the compression ratio (100 per entry from 256 bytes up, and for the whole archive from 1 MiB up, checked again while extracting). It also caps each entry name (`MaxEntryNameBytes`, 1,024 bytes), its depth (`MaxPathDepth`, 64 levels) and the sum of all entry names (`MaxTotalNameBytes`, 16 MiB), so the memory used for names grows with that sum and not with path depth. The central directory is walked and checked against the entry, name length, depth and name total limits before the zip library builds its entry list; to make sure every runtime reads the same directory, an archive is refused with `BundleFormatException` when its end record is not the last bytes of the file, when it names a disk other than 0, when its zip64 record is missing, malformed or disagrees with the end record, when a zip64 locator signature appears anywhere in the 29 bytes that start 48 bytes before the end record, wherever the end record sits in the file and however long the archive comment is, other than as the one real locator directly before it in an archive where an end-record field holds a 0xFFFF or 0xFFFFFFFF sentinel (some runtimes accept a locator at any of those positions; a real locator is refused when no field holds a sentinel), when the central directory records do not add up to exactly the declared size, or when the four bytes after the declared directory are not an end record signature. An archive with exactly 65,535 entries is written as a classic archive with the count field set to 65,535 by Python and Info-ZIP and as a zip64 archive by the .NET writer; both are read. The same name limits are checked again on the entries the zip library actually yields, before any entry data is read. Declared sizes and checksums are verified while reading, so a header that lies is refused.
- `content.otio` is read with `OtioReadOptions`, so the size and depth limits of the core apply.
- Writes and extractions go through a temporary name beside the destination and are moved into place; an existing destination is never overwritten unless `BundleWriteOptions.Overwrite` is set for an `.otioz` file. When it replaces an existing regular file on Linux or macOS, the new file is created with the old file's permission bits less setuid, setgid, sticky and group or other write, so at most 0755 (a 0666 bundle becomes 0644); the bits are read from the opened file, never through a link, and applied through the open file before any data is written. If the destination is a link or not a regular file when the mode is read, the new file is 0600; a new destination gets the default mode of the process, normally 0666 less the umask. Owner, group, extended attributes and ACLs are not carried over, and a destination that is a symbolic link is refused. The final step is a rename over the destination, which replaces whatever is there, including a link swapped in after the check, without following it. If moving the extracted names into the destination fails part way, the names this call already moved are moved back, and only if they still look unchanged (same size and modification time, same entry count for a directory); if any cannot be taken back, `BundleRollbackException` lists them and carries the original failure. Such a failure, and a destination that changes during extraction, can also surface as a plain `IOException`. A directory that appears at a destination name between the check and the move can still be replaced if it is empty, because the operating system rename does that.
- The archive path given to `ReadOtioz` and `ExtractOtioz` is opened as an ordinary file. A path that is a FIFO or another blocking device waits until the other side opens it, so only pass paths you chose.
- When writing, an oversize media file, a count of distinct sizes above `MaxEntries` and a size total above `MaxTotalBytes` are refused before identical-content hashing starts.
- `BundleWriteOptions.MediaRoots` confines which local files may be copied into a bundle and must be set for untrusted timelines; without it a write refuses unless `AllowAnyLocalFile` is set.

## Native library location

`OTIOSHARP_NATIVE_DIR` makes OtioSharp load the native library from the directory it names. Treat it like any other library search path and do not let untrusted users set it.

## Native binary hardening

Native binaries are built with stack protector, `_FORTIFY_SOURCE`, full RELRO and a non-executable stack on Linux, and with control-flow guard, CET compatibility and ASLR on Windows. Exported symbols are restricted to the `otio_` prefix.

## Threading

The OpenTimelineIO object graph is not thread-safe. See [Reading and writing](Reading-and-writing#behavior-notes).
