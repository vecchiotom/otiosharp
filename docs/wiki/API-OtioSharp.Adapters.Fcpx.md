# Namespace OtioSharp.Adapters.Fcpx

| Type | Kind | Summary |
| --- | --- | --- |
| [`Fcpx`](#fcpx) | static class | Reads and writes Final Cut Pro X (FCPXML) documents as OtioSharp objects. A port of the OpenTimelineIO fcpx_xml adapter. |
| [`FcpxDroppedElement`](#fcpxdroppedelement) | sealed class | An element name the reader skipped because upstream does not read it, with the path of its first occurrence and how often it occurred. |
| [`FcpxException`](#fcpxexception) | abstract class | The base type of every error the FCPXML adapter raises for its own reasons. `Code` is a stable, machine-readable name for the reason. |
| [`FcpxLimitException`](#fcpxlimitexception) | sealed class | A configured limit was exceeded: input size, nesting depth, element or attribute counts, string lengths, object counts or number ranges. |
| [`FcpxParseException`](#fcpxparseexception) | sealed class | The FCPXML text is malformed, or refers to something it does not define (upstream: an uncaught Python error). Code `io-error` means the file could not be opened, or a caller-supplied stream could not be read (an `IOException`, `ObjectDisposedException` or `NotSupportedException` is wrapped, with the original as the inner exception). |
| [`FcpxReadOptions`](#fcpxreadoptions) | sealed class | Options for reading FCPXML. Immutable; `Default` is a shared read-only instance. Each limit is checked while the document is read, and the size limit is checked before the text is loaded when the size is known up front. The work and copy limits (`MaxWork`, `MaxCopiedChars`) are counted as the conversion runs, and `MaxBytes` on a stream that cannot seek is enforced while reading, so some memory is spent before they trigger. |
| [`FcpxSecurityException`](#fcpxsecurityexception) | sealed class | The input uses an XML feature that is refused outright because it is a vector for attacks: a DOCTYPE with an internal subset or external identifier (entities, external DTDs). |
| [`FcpxUnsupportedElements`](#fcpxunsupportedelements) | enum | What to do with FCPXML elements that the upstream adapter does not read (transitions, filters, titles, retimes, collections and so on). |
| [`FcpxUnsupportedException`](#fcpxunsupportedexception) | sealed class | The FCPXML or the timeline contains a construct this adapter does not model; upstream drops it silently or fails, this port names it and refuses. |
| [`FcpxWriteOptions`](#fcpxwriteoptions) | sealed class | Options for writing FCPXML. Immutable; `Default` is a shared read-only instance. |

## `Fcpx`

```csharp
public static class Fcpx
```

Reads and writes Final Cut Pro X (FCPXML) documents as OtioSharp objects. A port of the OpenTimelineIO fcpx_xml adapter.

### Methods

- `static OtioObject ReadFile(string path, FcpxReadOptions options = null)` - Reads an FCPXML file. The file is opened once and read with a bounded buffer. Media URLs inside the document are data and are never opened.
- `static OtioObject ReadFile(string path, FcpxReadOptions options, out IReadOnlyList<FcpxDroppedElement> dropped)` - Reads an FCPXML file and reports the element names skipped in drop mode.
- `static OtioObject ReadStream(Stream stream, FcpxReadOptions options = null)` - Reads FCPXML from a stream, at most `MaxBytes` bytes, which must be UTF-8 or UTF-16 with a byte order mark.
- `static OtioObject ReadStream(Stream stream, FcpxReadOptions options, out IReadOnlyList<FcpxDroppedElement> dropped)` - Reads FCPXML from a stream and reports the element names skipped in drop mode.
- `static OtioObject ReadString(string text, FcpxReadOptions options = null)` - Reads FCPXML text. A document with a library or event yields a `SerializableCollection` of timelines, one with a project yields a `Timeline`, and a document with only clips yields a `SerializableCollection` of clips and compound clips, as upstream does. Every failure of the document or of its limits is an `FcpxException`; a null argument throws `ArgumentNullException` and an option outside its valid range throws `ArgumentOutOfRangeException`.
- `static OtioObject ReadString(string text, FcpxReadOptions options, out IReadOnlyList<FcpxDroppedElement> dropped)` - Reads FCPXML text and reports the element names skipped when `UnsupportedElements` is `Drop`.
- `static Timeline AsTimeline(OtioObject root)` - The single `Timeline` in the result of a read: the root itself, or the only timeline inside a collection. Throws `FcpxParseException` when there is none or several.
- `static string Write(OtioObject root, FcpxWriteOptions options = null)` - Writes a `Timeline`, or every timeline inside a `SerializableCollection`, as FCPXML version 1.8, laid out as upstream does. Constructs the format cannot express are refused with an `FcpxUnsupportedException`, never dropped silently. The timeline is not modified and no media is opened.
- `static void WriteFile(OtioObject root, string path, FcpxWriteOptions options = null)` - Writes FCPXML to a file as UTF-8 without a byte order mark, through a temporary file in the same directory that replaces the destination when the write completes. Nothing is written when the timeline is refused, and a refused write leaves the destination and the directory unchanged. The destination is replaced, not written through: a symbolic link at the path is replaced by the new file. The new file takes the permissions of the file it replaces without the set-user-ID, set-group-ID and sticky bits and without group or other write permission, or owner-only (0600) when there was none or the path is a symbolic link; on Windows it inherits the permissions of the directory.


## `FcpxDroppedElement`

```csharp
public sealed class FcpxDroppedElement : IEquatable<FcpxDroppedElement>
```

An element name the reader skipped because upstream does not read it, with the path of its first occurrence and how often it occurred.

### Constructors

- `FcpxDroppedElement(string Name, string FirstPath, int Count)` - An element name the reader skipped because upstream does not read it, with the path of its first occurrence and how often it occurred.

### Properties

- `int Count { get; init; }`
- `string FirstPath { get; init; }`
- `string Name { get; init; }`


## `FcpxException`

```csharp
public abstract class FcpxException : Exception
```

The base type of every error the FCPXML adapter raises for its own reasons. `Code` is a stable, machine-readable name for the reason.

### Properties

- `string Code { get; }` - A stable kebab-case name for the reason, such as "dtd-refused" or "unsupported-element".


## `FcpxLimitException`

```csharp
public sealed class FcpxLimitException : FcpxException
```

A configured limit was exceeded: input size, nesting depth, element or attribute counts, string lengths, object counts or number ranges.

### Constructors

- `FcpxLimitException(string code, string message, Exception inner = null)` - Creates the exception.


## `FcpxParseException`

```csharp
public sealed class FcpxParseException : FcpxException
```

The FCPXML text is malformed, or refers to something it does not define (upstream: an uncaught Python error). Code `io-error` means the file could not be opened, or a caller-supplied stream could not be read (an `IOException`, `ObjectDisposedException` or `NotSupportedException` is wrapped, with the original as the inner exception).

### Constructors

- `FcpxParseException(string code, string message, Exception inner = null)` - Creates the exception.


## `FcpxReadOptions`

```csharp
public sealed class FcpxReadOptions : IEquatable<FcpxReadOptions>
```

Options for reading FCPXML. Immutable; `Default` is a shared read-only instance. Each limit is checked while the document is read, and the size limit is checked before the text is loaded when the size is known up front. The work and copy limits (`MaxWork`, `MaxCopiedChars`) are counted as the conversion runs, and `MaxBytes` on a stream that cannot seek is enforced while reading, so some memory is spent before they trigger.

### Constructors

- `FcpxReadOptions()`

### Properties

- `static FcpxReadOptions Default { get; }` - The default options.
- `bool ExactRates { get; init; }` - Read frame rates and times exactly. A frameDuration of 1001/30000s gives the rate 30000/1001 (stored as the double 30000.0/1001), times are kept as exact frame counts instead of being truncated at an integer rate, and offsets in different formats are compared in seconds, so no spurious gaps appear. Default false, which reads as upstream does (29.97 reads as 29).
- `int MaxAttributeLength { get; init; }` - The longest attribute value accepted, in characters. Default 65,536. Exceeding it throws `FcpxLimitException` with code `attribute-too-long`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxAttributes { get; init; }` - The most attributes accepted in the whole document, namespace declarations included. Default 3,000,000: real Final Cut exports hold about 2.1 to 2.3 million attributes per 64 MiB, so a 64 MiB export fits, and a larger count is refused before it is stored. Raise it together with `MaxBytes` only for denser documents. Exceeding it throws `FcpxLimitException` with code `too-many-attributes`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxAttributesPerElement { get; init; }` - The most attributes accepted on one element. Default 256. Exceeding it throws `FcpxLimitException` with code `too-many-attributes`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `long MaxBytes { get; init; }` - The largest input accepted, in bytes of UTF-8. Default 64 MiB. Larger input throws `FcpxLimitException` with code `input-too-large`: before it is loaded for text and for seekable streams, and while it is read for other streams. Must be between 1 and 1 GiB, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxCompoundDepth { get; init; }` - The deepest nesting of compound clips (ref-clip inside media inside ref-clip). Default 64. Exceeding it throws `FcpxLimitException` with code `compound-too-deep`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `long MaxCopiedChars { get; init; }` - The total characters copied into OtioSharp objects (URLs, names, metadata, marker values), counted again for every reference that copies them. Default 134,217,728. Exceeding it throws `FcpxLimitException` with code `copy-limit-exceeded`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxDepth { get; init; }` - The deepest element nesting accepted. Default 256. Exceeding it throws `FcpxLimitException` with code `too-deep`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxDistinctNames { get; init; }` - The most distinct element and attribute names (namespace and local name pairs) accepted. Each distinct name is stored once and shared by every use. Default 10,000. Exceeding it throws `FcpxLimitException` with code `too-many-names`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxElements { get; init; }` - The most elements accepted. Default 1,000,000. Exceeding it throws `FcpxLimitException` with code `too-many-elements`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxFrameRate { get; init; }` - The highest integer frame rate accepted from a frameDuration. Default 100,000. A frameDuration giving a rate outside 1 to this value throws `FcpxParseException` with code `invalid-frame-duration`, not a limit exception. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `long MaxFrames { get; init; }` - The largest frame count accepted for any time value, in either direction, including a gap computed in exact mode. Default 1,000,000,000,000. Exceeding it throws `FcpxLimitException` with code `number-out-of-range`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxNameLength { get; init; }` - The longest element or attribute name accepted, in characters. Default 256. Exceeding it throws `FcpxLimitException` with code `name-too-long`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxObjects { get; init; }` - The most OtioSharp objects (clips, gaps, stacks, tracks, markers) built from one document. Stops compound clips that reference each other from multiplying. Default 1,000,000. Exceeding it throws `FcpxLimitException` with code `too-many-objects`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `int MaxTextLength { get; init; }` - The longest text content of one element accepted, in characters. Default 65,536. Exceeding it throws `FcpxLimitException` with code `text-too-long`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `long MaxWork { get; init; }` - The total work allowed for one read, counted in visited elements, metadata entries and built objects, with every repeat visit charged again. Stops a small document that references one large asset or compound clip many times. Default 20,000,000. Exceeding it throws `FcpxLimitException` with code `work-limit-exceeded`. Must be positive, otherwise the read throws `ArgumentOutOfRangeException`.
- `FcpxUnsupportedElements UnsupportedElements { get; init; }` - What to do with elements upstream does not read. Default `Refuse`.


## `FcpxSecurityException`

```csharp
public sealed class FcpxSecurityException : FcpxException
```

The input uses an XML feature that is refused outright because it is a vector for attacks: a DOCTYPE with an internal subset or external identifier (entities, external DTDs).

### Constructors

- `FcpxSecurityException(string code, string message, Exception inner = null)` - Creates the exception.


## `FcpxUnsupportedElements`

```csharp
public enum FcpxUnsupportedElements
```

What to do with FCPXML elements that the upstream adapter does not read (transitions, filters, titles, retimes, collections and so on).

### Values

- `Refuse = 0` - Throw `FcpxUnsupportedException` naming the first such element. The default.
- `Drop = 1` - Skip them as the upstream adapter does, and list the skipped element names (at most 1000, then one summary entry) in the report returned by the read overloads that take an `out` parameter.


## `FcpxUnsupportedException`

```csharp
public sealed class FcpxUnsupportedException : FcpxException
```

The FCPXML or the timeline contains a construct this adapter does not model; upstream drops it silently or fails, this port names it and refuses.

### Constructors

- `FcpxUnsupportedException(string code, string message, Exception inner = null)` - Creates the exception.


## `FcpxWriteOptions`

```csharp
public sealed class FcpxWriteOptions : IEquatable<FcpxWriteOptions>
```

Options for writing FCPXML. Immutable; `Default` is a shared read-only instance.

### Constructors

- `FcpxWriteOptions()`

### Properties

- `static FcpxWriteOptions Default { get; }` - The default options.
- `string DefaultEventName { get; init; }` - The event name used when several timelines are written and the container has no name. Upstream uses today's date as month-day-year; null keeps that.
- `bool ExactRates { get; init; }` - Write the exact NTSC rates 24000/1001, 30000/1001, 60000/1001 and 120000/1001 (a rate within a relative 1e-9 of them), as the frameDuration 1001/24000s, 1001/30000s, 1001/60000s and 1001/120000s, with frame counts written as exact rationals of seconds. Default false: such rates are refused with `unsupported-frame-rate`, as before. The legacy values 23.98, 29.97 and 59.94 are accepted in both modes.
- `long MaxFrames { get; init; }` - The largest magnitude of a time value written, in frames and in seconds. Default 1,000,000,000,000. Exceeding it throws `FcpxLimitException` with code `number-out-of-range`. Must be positive, otherwise the write throws `ArgumentOutOfRangeException`.
- `int MaxItems { get; init; }` - The most items (clips, gaps, stacks, markers) written. Default 1,000,000. Exceeding it throws `FcpxLimitException` with code `too-many-items`. Must be positive, otherwise the write throws `ArgumentOutOfRangeException`.
- `int MaxNesting { get; init; }` - The deepest nesting of stacks written as compound clips. Default 64. Exceeding it throws `FcpxLimitException` with code `nesting-too-deep`. Must be positive, otherwise the write throws `ArgumentOutOfRangeException`.
- `long MaxOutputChars { get; init; }` - The most characters the written document may hold, counted as the element tree is built: every element name, attribute name, attribute value and text, once for each time it is written (an item inside a compound clip is written again at every level above it). Default 67,108,864 (64 Mi). Exceeding it throws `FcpxLimitException` with code `output-limit-exceeded`; the limit is checked on an early estimate while the tree is built and again on the characters actually written, including entities, markup and indentation. Must be positive, otherwise the write throws `ArgumentOutOfRangeException`.
- `int MaxStringLength { get; init; }` - The longest name, URL, metadata key or metadata value written, in characters. Default 1,048,576. Exceeding it throws `FcpxLimitException` with code `value-too-long`. Must be positive, otherwise the write throws `ArgumentOutOfRangeException`.
- `long MaxWork { get; init; }` - The total work allowed for one write, counted in written items, descendants visited, parent-chain steps, the size of every stack whose duration is computed, one unit per 64 characters written, and, one unit per hundred children for each range looked up natively, which happens for a track with more than 16 distinct frame rates and for an item very close to the boundary of its track's source range. Stops a timeline that is cheap to build but costly to write. Default 10,000,000. Exceeding it throws `FcpxLimitException` with code `work-limit-exceeded`. Must be positive, otherwise the write throws `ArgumentOutOfRangeException`.

