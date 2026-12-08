# Namespace OtioSharp.Adapters.Cmx3600

| Type | Kind | Summary |
| --- | --- | --- |
| [`Cmx3600`](#cmx3600) | static class | Reads and writes CMX 3600 edit decision lists as OtioSharp timelines. A port of the OpenTimelineIO cmx_3600 adapter. |
| [`Cmx3600ReadOptions`](#cmx3600readoptions) | sealed class | Options for reading an EDL. Names follow the upstream adapter arguments. |
| [`Cmx3600Style`](#cmx3600style) | enum | The comment style written for media references. It mirrors the upstream `style` argument. |
| [`Cmx3600Styles`](#cmx3600styles) | static class | Maps between `Cmx3600Style` and the upstream style names. |
| [`Cmx3600WriteOptions`](#cmx3600writeoptions) | sealed class | Options for writing an EDL. Names follow the upstream adapter arguments. |
| [`EdlException`](#edlexception) | abstract class | The base type of every error the CMX 3600 adapter raises for its own reasons. |
| [`EdlInvalidBytes`](#edlinvalidbytes) | enum | What the reader does with bytes that are not valid text. |
| [`EdlLimit`](#edllimit) | enum | The read limits of `Cmx3600ReadOptions`, reported by `Limit`. |
| [`EdlNotSupportedException`](#edlnotsupportedexception) | sealed class | The timeline or the options cannot be expressed as a CMX 3600 EDL (upstream NotSupportedError). |
| [`EdlParseException`](#edlparseexception) | sealed class | The EDL text is malformed or inconsistent (upstream EDLParseError), it exceeds a read limit, or a caller-supplied stream or reader could not be read: an `IOException`, `ObjectDisposedException` or `NotSupportedException` (a disposed stream, or one that cannot be read) is wrapped as this exception, with the original as the inner exception. |
| [`EdlTimecodeException`](#edltimecodeexception) | sealed class | A timecode or frame number in the EDL is invalid for the rate in use (upstream raises ValueError from opentime). |

## `Cmx3600`

```csharp
public static class Cmx3600
```

Reads and writes CMX 3600 edit decision lists as OtioSharp timelines. A port of the OpenTimelineIO cmx_3600 adapter.

### Methods

- `static Timeline Read(TextReader reader, Cmx3600ReadOptions options = null)` - Reads EDL text from a reader, refusing more than `MaxBytes` characters.
- `static Timeline ReadFile(string path, Cmx3600ReadOptions options = null)` - Reads an EDL file, decoded as UTF-8 (a byte order mark selects the matching encoding; invalid bytes are refused unless `InvalidBytes` says otherwise). The size is checked against `MaxBytes` while reading, never loading more than the limit.
- `static Timeline ReadStream(Stream stream, Cmx3600ReadOptions options = null)` - Reads EDL text from a stream, decoded as UTF-8, reading at most `MaxBytes` bytes.
- `static Timeline ReadString(string edl, Cmx3600ReadOptions options = null)` - Reads EDL text. An `EdlParseException`, `EdlTimecodeException` or `OtioException` is thrown when the text cannot be read or exceeds a read limit (see `Limit`). Text larger than `MaxBytes` is refused before it is split.
- `static string Write(Timeline timeline, Cmx3600WriteOptions options = null)` - Writes the first track of the timeline as EDL text. The timeline passed in is not modified. Every child of `Tracks` must be a `Track`, and the timeline must hold exactly one enabled Video track and at most two enabled Audio tracks; otherwise `EdlNotSupportedException` is thrown. Only the first child of `Tracks` is written, so put the video track first. A null timeline throws `ArgumentNullException`. The writer reads the timeline directly and makes no copy unless the style is Premiere or the first track holds a transition, so the caller must not modify the timeline from another thread during the call: the native lock keeps that memory-safe, but the output may mix old and new values or an exception may be raised.
- `static void WriteFile(Timeline timeline, string path, Cmx3600WriteOptions options = null)` - Writes the timeline as EDL text to a file, encoded as UTF-8 without a byte order mark, through a temporary file in the same directory that replaces the destination when the write completes. The text is rendered into the temporary file as it is produced; every refusal and limit is checked before the temporary file is created, so a refused write leaves the destination and the directory unchanged. The destination is replaced, not written through: a symbolic link at the path is replaced by the new file and its target is left alone. The new file takes the permissions of the file it replaces without the set-user-ID, set-group-ID and sticky bits and without group or other write permission, or owner-only (0600) when there was none or the path is a symbolic link; on Windows it inherits the permissions of the directory. An `IOException` or `UnauthorizedAccessException` is thrown when the destination cannot be replaced, for example when it is a directory or is locked, and the original is then left as it was. The writer reads the timeline directly and makes no copy unless the style is Premiere or the first track holds a transition, so the caller must not modify the timeline from another thread during the call: the native lock keeps that memory-safe, but the output may mix old and new values or an exception may be raised.


## `Cmx3600ReadOptions`

```csharp
public sealed class Cmx3600ReadOptions : IEquatable<Cmx3600ReadOptions>
```

Options for reading an EDL. Names follow the upstream adapter arguments.

### Constructors

- `Cmx3600ReadOptions()`

### Properties

- `bool IgnoreTimecodeMismatch { get; init; }` - When true, record timecode that overlaps or disagrees with the source duration is repaired instead of raising `EdlParseException`.
- `EdlInvalidBytes InvalidBytes { get; init; }` - What to do with bytes that are not valid UTF-8 (or UTF-16 or UTF-32 when a byte order mark selects them), and with unpaired surrogates in a string. Default `Refuse`.
- `long MaxBytes { get; init; }` - The largest input accepted, in bytes of UTF-8. Larger input throws `EdlParseException` before it is split into lines. Default 64 MiB.
- `int MaxCommentLines { get; init; }` - The largest number of comment lines accepted in the whole EDL, counting every line between events (locators included). More comment lines throw `EdlParseException` with `MaxCommentLines`. Default 1,000,000.
- `int MaxCommentLinesPerEvent { get; init; }` - The largest number of comment lines accepted for one event (the two events of a SPLIT share one group of comments). More comment lines throw `EdlParseException` with `MaxCommentLinesPerEvent`. Locator lines count as comment lines. Default 100,000.
- `int MaxEvents { get; init; }` - The largest number of event lines accepted. More events throw `EdlParseException`. Default 1,000,000.
- `int MaxMarkers { get; init; }` - The largest number of markers the read may create in total, counting the copies made for every track of a multi-track channel code such as AA/V and for each event of a SPLIT. More markers throw `EdlParseException` with `MaxMarkers`. Default 250,000.
- `int MaxMarkersPerEvent { get; init; }` - The largest number of locator (LOC) lines accepted for one event. More locators throw `EdlParseException` with `MaxMarkersPerEvent`. Default 10,000.
- `long MaxObjects { get; init; }` - The work budget of the read: the largest number of native objects (clips, references, gaps, transitions, tracks, markers, effects), metadata dictionaries and metadata entries the read may create, counting every copy made for multi-track channel codes and SPLIT events; long names, URLs and comments count one more unit per 256 characters. More throw `EdlParseException` with `MaxObjects`. Default 2,000,000.
- `double Rate { get; init; }` - The frame rate of the EDL, which carries none itself. Default 24.


## `Cmx3600Style`

```csharp
public enum Cmx3600Style
```

The comment style written for media references. It mirrors the upstream `style` argument.

### Values

- `Avid = 0` - "* FROM CLIP:" comments (upstream "avid", the default).
- `Nucoda = 1` - "* FROM FILE:" comments (upstream "nucoda").
- `Premiere = 2` - No FROM comment; the reel is AX and the clip is named after the media file (upstream "premiere").


## `Cmx3600Styles`

```csharp
public static class Cmx3600Styles
```

Maps between `Cmx3600Style` and the upstream style names.

### Methods

- `static Cmx3600Style Parse(string name)` - Parses "avid", "nucoda" or "premiere"; any other name throws `EdlNotSupportedException`.
- `static string Name(Cmx3600Style style)` - The upstream name of a style; an undefined value throws `EdlNotSupportedException`.


## `Cmx3600WriteOptions`

```csharp
public sealed class Cmx3600WriteOptions : IEquatable<Cmx3600WriteOptions>
```

Options for writing an EDL. Names follow the upstream adapter arguments.

### Constructors

- `Cmx3600WriteOptions()`

### Properties

- `int MaxEvents { get; init; }` - The largest number of children the track to write may hold. More throw `EdlNotSupportedException`. Default 1,000,000.
- `int MaxFallbackChildren { get; init; }` - The largest number of children of the track to write that may take the slow path, which walks the track once per event. A track takes it only when its clips and gaps use more than 16 distinct rates. More children throw `EdlNotSupportedException`. Default 5,000.
- `double? Rate { get; init; }` - The frame rate of the timecode written. When null, zero or negative, the rate of the first track's duration is used.
- `int? ReelNameLength { get; init; }` - The reel name width, truncating and padding names. Null or 0 keeps full names (upstream reelname_len). Default 8.
- `Cmx3600Style Style { get; init; }` - The comment style. Default `Avid`.


## `EdlException`

```csharp
public abstract class EdlException : Exception
```

The base type of every error the CMX 3600 adapter raises for its own reasons.


## `EdlInvalidBytes`

```csharp
public enum EdlInvalidBytes
```

What the reader does with bytes that are not valid text.

### Values

- `Refuse = 0` - Refuse the input with `EdlParseException` and `InvalidText` (the default).
- `Replace = 1` - Replace each invalid sequence with U+FFFD. Distinct names can then collapse into one.


## `EdlLimit`

```csharp
public enum EdlLimit
```

The read limits of `Cmx3600ReadOptions`, reported by `Limit`.

### Values

- `None = 0` - The error is not a limit.
- `MaxBytes = 1` - The input is larger than `MaxBytes`.
- `MaxEvents = 2` - The EDL has more events than `MaxEvents`.
- `MaxLineLength = 3` - A line is longer than the fixed line length limit of 8,192 characters.
- `MaxCommentLines = 4` - The EDL has more comment lines than `MaxCommentLines`.
- `MaxCommentLinesPerEvent = 5` - An event has more comment lines than `MaxCommentLinesPerEvent`.
- `MaxMarkers = 6` - The EDL would create more markers than `MaxMarkers`.
- `MaxMarkersPerEvent = 7` - An event has more locator lines than `MaxMarkersPerEvent`.
- `MaxObjects = 8` - The EDL would create more objects and metadata entries than `MaxObjects`.
- `InvalidText = 9` - The input holds bytes that are not valid UTF-8, or an unpaired surrogate, and `InvalidBytes` is `Refuse`.


## `EdlNotSupportedException`

```csharp
public sealed class EdlNotSupportedException : EdlException
```

The timeline or the options cannot be expressed as a CMX 3600 EDL (upstream NotSupportedError).

### Constructors

- `EdlNotSupportedException(string message, Exception inner = null)` - Creates the exception for the case where the timeline or options cannot be expressed as an EDL.


## `EdlParseException`

```csharp
public sealed class EdlParseException : EdlException
```

The EDL text is malformed or inconsistent (upstream EDLParseError), it exceeds a read limit, or a caller-supplied stream or reader could not be read: an `IOException`, `ObjectDisposedException` or `NotSupportedException` (a disposed stream, or one that cannot be read) is wrapped as this exception, with the original as the inner exception.

### Constructors

- `EdlParseException(string message, EdlLimit limit, Exception inner = null)` - Creates the exception for the case where a read limit was exceeded.
- `EdlParseException(string message, Exception inner = null)` - Creates the exception for the case where the EDL text is malformed.

### Properties

- `EdlLimit Limit { get; }` - The read limit that was exceeded, or `None` when the text is malformed rather than too large.


## `EdlTimecodeException`

```csharp
public sealed class EdlTimecodeException : EdlException
```

A timecode or frame number in the EDL is invalid for the rate in use (upstream raises ValueError from opentime).

### Constructors

- `EdlTimecodeException(string message, Exception inner = null)` - Creates the exception for the case where a timecode or frame number is invalid for the rate.

