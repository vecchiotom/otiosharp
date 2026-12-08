# Namespace OtioSharp

| Type | Kind | Summary |
| --- | --- | --- |
| [`Clip`](#clip) | sealed class | A segment of media in a track. |
| [`Composable`](#composable) | abstract class | Anything that can be a child of a composition. |
| [`Composition`](#composition) | abstract class | A composition of children laid out in time. |
| [`DropFrameMode`](#dropframemode) | enum | Controls drop-frame handling when formatting timecode. |
| [`Effect`](#effect) | class | An effect applied to an item. |
| [`ExternalReference`](#externalreference) | sealed class | Media that lives at a URL. |
| [`FreezeFrame`](#freezeframe) | sealed class | Holds a single frame. |
| [`Gap`](#gap) | sealed class | Empty time in a track. |
| [`GeneratorReference`](#generatorreference) | sealed class | Media made by a generator, such as color bars. |
| [`ImageSequenceReference`](#imagesequencereference) | sealed class | A numbered sequence of image files. |
| [`Item`](#item) | abstract class | A composable with a source range, effects and markers. |
| [`LinearTimeWarp`](#lineartimewarp) | class | A constant speed change. |
| [`Marker`](#marker) | sealed class | A named range with a color and comment. |
| [`MediaReference`](#mediareference) | abstract class | A reference to the media a clip plays. |
| [`MetadataObject`](#metadataobject) | abstract class | An object with a name and a metadata dictionary. |
| [`MissingFramePolicy`](#missingframepolicy) | enum | What to do when a frame of an image sequence is missing. |
| [`MissingReference`](#missingreference) | sealed class | Media that is not available. |
| [`OtioDictionary`](#otiodictionary) | sealed class | A live IDictionary view over a native any-dictionary (metadata or generator parameters). |
| [`OtioException`](#otioexception) | sealed class | Raised when the native OpenTimelineIO core reports an error, and when a managed check of this library refuses its input before or after the native call. |
| [`OtioList<T>`](#otiolistt) | sealed class | A live list over a native child, effect or marker collection. |
| [`OtioMediaReferences`](#otiomediareferences) | sealed class | A live dictionary view over the named media references of a clip. |
| [`OtioObject`](#otioobject) | abstract class | A retained handle to an OpenTimelineIO serializable object. Every wrapper owns one native reference. |
| [`OtioReadOptions`](#otioreadoptions) | sealed class | Limits applied to untrusted text before it reaches the native parser. |
| [`RationalTime`](#rationaltime) | struct | A point in time as a value counted at a rate, matching opentime's RationalTime. |
| [`SerializableCollection`](#serializablecollection) | sealed class | A plain collection of objects. |
| [`Stack`](#stack) | sealed class | A composition whose children play at the same time. |
| [`TimeEffect`](#timeeffect) | class | The base schema of effects that change timing. It cannot be created from managed code; it appears when a document that contains one is read. |
| [`TimeRange`](#timerange) | struct | A span of time: a start and a duration, matching opentime's TimeRange. |
| [`TimeTransform`](#timetransform) | struct | An offset and scale applied to times, matching opentime's TimeTransform. |
| [`Timeline`](#timeline) | sealed class | The root of an edit: a stack of tracks with an optional global start time. |
| [`Track`](#track) | sealed class | A composition whose children play one after another. |
| [`Transition`](#transition) | sealed class | A transition between two neighbouring items. |
| [`UnknownSchema`](#unknownschema) | sealed class | An object whose schema is not registered; it is preserved verbatim on write. |

## `Clip`

```csharp
public sealed class Clip : Item
```

A segment of media in a track.

### Constructors

- `Clip()` - Creates a clip with no media reference.

### Properties

- `string ActiveMediaReferenceKey { get; set; }` - The key of the active entry in `MediaReferences`.
- `MediaReference MediaReference { get; set; }` - The media the clip points at.
- `OtioMediaReferences MediaReferences { get; }` - The named media references of this clip (Clip.2). Setting `ActiveMediaReferenceKey` to a key outside the map throws.


## `Composable`

```csharp
public abstract class Composable : MetadataObject
```

Anything that can be a child of a composition.

### Properties

- `RationalTime Duration { get; }` - The duration of the object.
- `Composition Parent { get; }` - The composition that holds this object, or null.
- `TimeRange RangeInParent { get; }` - The range this object covers in its parent.
- `TimeRange? TrimmedRangeInParent { get; }` - The trimmed range in the parent, or null when it has no parent.


## `Composition`

```csharp
public abstract class Composition : Item
```

A composition of children laid out in time.

### Properties

- `OtioList<Composable> Children { get; }` - The children, in order.

### Methods

- `IEnumerable<Clip> EachClip()` - Every clip below this object.
- `IReadOnlyList<Clip> FindClips(TimeRange? searchRange = null, bool shallowSearch = false)` - Every clip below this object, optionally limited to a search range and to direct children.
- `TimeRange RangeOfChildAtIndex(int index)` - The range the child at `index` covers inside this composition.


## `DropFrameMode`

```csharp
public enum DropFrameMode
```

Controls drop-frame handling when formatting timecode.

### Values

- `InferFromRate = -1` - Use drop-frame for 29.97 and 59.94 rates, non-drop otherwise.
- `ForceNo = 0` - Never use drop-frame.
- `ForceYes = 1` - Always use drop-frame.


## `Effect`

```csharp
public class Effect : MetadataObject
```

An effect applied to an item.

### Constructors

- `Effect()` - Creates an effect.

### Properties

- `string EffectName { get; set; }` - The name of the effect.
- `bool Enabled { get; set; }` - Whether the object takes part in playback and rendering.


## `ExternalReference`

```csharp
public sealed class ExternalReference : MediaReference
```

Media that lives at a URL.

### Constructors

- `ExternalReference()` - Creates a reference with no target URL and no available range.

### Properties

- `string TargetUrl { get; set; }` - The URL of the media.


## `FreezeFrame`

```csharp
public sealed class FreezeFrame : LinearTimeWarp
```

Holds a single frame.

### Constructors

- `FreezeFrame()` - Creates a freeze frame.


## `Gap`

```csharp
public sealed class Gap : Item
```

Empty time in a track.

### Constructors

- `Gap()` - Creates an empty gap.


## `GeneratorReference`

```csharp
public sealed class GeneratorReference : MediaReference
```

Media made by a generator, such as color bars.

### Constructors

- `GeneratorReference()` - Creates a generator reference.

### Properties

- `string GeneratorKind { get; set; }` - The kind of generator.
- `IDictionary<string, object> Parameters { get; }` - The generator parameters.


## `ImageSequenceReference`

```csharp
public sealed class ImageSequenceReference : MediaReference
```

A numbered sequence of image files.

### Constructors

- `ImageSequenceReference()` - Creates an image sequence reference.

### Properties

- `int FrameStep { get; set; }` - The step between frame numbers.
- `int FrameZeroPadding { get; set; }` - The number of digits the frame number is padded to.
- `MissingFramePolicy MissingFramePolicy { get; set; }` - What to do when a frame of an image sequence is missing.
- `string NamePrefix { get; set; }` - The text before the frame number in a file name.
- `string NameSuffix { get; set; }` - The text after the frame number in a file name, including the extension.
- `double Rate { get; set; }` - The frame rate of the sequence.
- `int StartFrame { get; set; }` - The frame number of the first image.
- `string TargetUrlBase { get; set; }` - The URL of the directory that holds the images.


## `Item`

```csharp
public abstract class Item : Composable
```

A composable with a source range, effects and markers.

### Properties

- `TimeRange AvailableRange { get; }` - The range of media available.
- `OtioList<Effect> Effects { get; }` - The effects applied to the item.
- `bool Enabled { get; set; }` - Whether the object takes part in playback and rendering.
- `OtioList<Marker> Markers { get; }` - The markers on the item.
- `TimeRange? SourceRange { get; set; }` - The part of the media used, or null to use the whole available range.
- `TimeRange TrimmedRange { get; }` - The source range when set, otherwise the available range.
- `TimeRange VisibleRange { get; }` - The trimmed range including transition overlaps.


## `LinearTimeWarp`

```csharp
public class LinearTimeWarp : TimeEffect
```

A constant speed change.

### Constructors

- `LinearTimeWarp()` - Creates a time warp.

### Properties

- `double TimeScalar { get; set; }` - The speed factor; 2 plays twice as fast.


## `Marker`

```csharp
public sealed class Marker : MetadataObject
```

A named range with a color and comment.

### Constructors

- `Marker()` - Creates a marker.

### Properties

- `string Color { get; set; }` - The marker color name.
- `string Comment { get; set; }` - The marker comment.
- `TimeRange MarkedRange { get; set; }` - The range the marker covers.


## `MediaReference`

```csharp
public abstract class MediaReference : MetadataObject
```

A reference to the media a clip plays.

### Properties

- `TimeRange? AvailableRange { get; set; }` - The range of media available.


## `MetadataObject`

```csharp
public abstract class MetadataObject : OtioObject
```

An object with a name and a metadata dictionary.

### Properties

- `IDictionary<string, object> Metadata { get; }` - The free-form metadata dictionary of the object.
- `string Name { get; set; }` - The name of the object.


## `MissingFramePolicy`

```csharp
public enum MissingFramePolicy
```

What to do when a frame of an image sequence is missing.

### Values

- `Error = 0` - Fail.
- `Hold = 1` - Repeat the previous frame.
- `Black = 2` - Use a black frame.


## `MissingReference`

```csharp
public sealed class MissingReference : MediaReference
```

Media that is not available.

### Constructors

- `MissingReference()` - Creates a missing reference.


## `OtioDictionary`

```csharp
public sealed class OtioDictionary : ICollection<KeyValuePair<string, object>>, IDictionary<string, object>, IEnumerable, IEnumerable<KeyValuePair<string, object>>
```

A live IDictionary view over a native any-dictionary (metadata or generator parameters).

### Properties

- `int Count { get; }` - The number of entries.
- `bool IsReadOnly { get; }` - Always false.
- `object this[string name] { get; set; }`
- `ICollection<string> Keys { get; }` - The keys.
- `ICollection<object> Values { get; }` - The values.

### Methods

- `IEnumerator<KeyValuePair<string, object>> GetEnumerator()` - Enumerates the entries.
- `bool Contains(KeyValuePair<string, object> item)` - Whether the dictionary holds the key with a value equal to the item's value, compared with `Equals`.
- `bool ContainsKey(string name)` - Whether the key exists.
- `bool Remove(KeyValuePair<string, object> item)` - Removes an entry.
- `bool Remove(string name)` - Removes an entry.
- `bool TryGetValue(string name, out object value)` - Gets the value for a key if it exists.
- `void Add(KeyValuePair<string, object> item)` - Adds an entry.
- `void Add(string name, object value)` - Adds an entry.
- `void Clear()` - Removes every entry.
- `void CopyTo(KeyValuePair<string, object>[] array, int arrayIndex)` - Copies the entries to an array.


## `OtioException`

```csharp
public sealed class OtioException : Exception
```

Raised when the native OpenTimelineIO core reports an error, and when a managed check of this library refuses its input before or after the native call.

### Constructors

- `OtioException(int code, string message)` - Creates the exception.

### Properties

- `int Code { get; }` - The error code. 1 is a bad argument (a null or invalid input), 2 out of memory, 3 an unknown native failure, 4 a key the object does not support, 5 an insert that would create a cycle, 6 a value out of range (for example a number that does not fit 32 bits). 1000 plus the core outcome is an error reported by the OpenTimelineIO core. 7 is nesting too deep (also malformed metadata JSON, and cyclic or too deeply nested metadata writes). 8 is a document that is too large. 9 is a document with too many OTIO objects (also an object tree walked more than 1,000,000 nodes, or 300,000 when comparing, by a write, clone or search), 10 OTIO objects nested too deeply, 11 too many JSON values and 12 too much parse work (see `OtioReadOptions`), also object trees nested too deeply to write or clone (7). 13 is a document that uses object references (an OTIO_REF_ID key), which are refused. 14 is a native file read of something other than a regular file. 1005 is text that is not valid UTF-8 or holds a NUL character. 1007 is a file that cannot be opened. -1 is a native library whose ABI version does not match.


## `OtioList<T>`

```csharp
public sealed class OtioList<T> : ICollection<T>, IEnumerable, IEnumerable<T>, IList<T>
```

A live list over a native child, effect or marker collection.

### Properties

- `int Count { get; }` - The number of entries.
- `bool IsReadOnly { get; }` - Always false.
- `T this[int index] { get; set; }`

### Methods

- `IEnumerator<T> GetEnumerator()` - Enumerates the entries.
- `bool Contains(T item)` - Whether the list holds the same native object as `item` (`IsSameObject`); an equal but separate object does not match.
- `bool Remove(T item)` - Removes an entry.
- `int IndexOf(T item)` - The index of an entry, or -1.
- `void Add(T item)` - Adds an entry.
- `void Clear()` - Removes every entry.
- `void CopyTo(T[] array, int arrayIndex)` - Copies the entries to an array.
- `void Insert(int index, T item)` - Inserts an entry at an index.
- `void RemoveAt(int index)` - Removes the entry at an index.


## `OtioMediaReferences`

```csharp
public sealed class OtioMediaReferences : ICollection<KeyValuePair<string, MediaReference>>, IDictionary<string, MediaReference>, IEnumerable, IEnumerable<KeyValuePair<string, MediaReference>>
```

A live dictionary view over the named media references of a clip.

### Properties

- `int Count { get; }` - The number of entries.
- `bool IsReadOnly { get; }` - Always false.
- `MediaReference this[string key] { get; set; }`
- `ICollection<string> Keys { get; }` - The keys.
- `ICollection<MediaReference> Values { get; }` - The values.

### Methods

- `IEnumerator<KeyValuePair<string, MediaReference>> GetEnumerator()` - Enumerates the entries.
- `bool Contains(KeyValuePair<string, MediaReference> item)` - Whether the key exists and its value is the same native object as the item's value (`IsSameObject`); equal but separate references do not match.
- `bool ContainsKey(string key)` - Whether the key exists.
- `bool Remove(KeyValuePair<string, MediaReference> item)` - Removes an entry.
- `bool Remove(string key)` - Removes an entry.
- `bool TryGetValue(string key, out MediaReference value)` - Gets the value for a key if it exists.
- `void Add(KeyValuePair<string, MediaReference> item)` - Adds an entry.
- `void Add(string key, MediaReference value)` - Adds an entry.
- `void Clear()` - Removes every entry except the one stored under the clip's `ActiveMediaReferenceKey`, which stays. The count after the call is therefore at least 1 when an active reference exists.
- `void CopyTo(KeyValuePair<string, MediaReference>[] array, int arrayIndex)` - Copies the entries to an array.


## `OtioObject`

```csharp
public abstract class OtioObject : SafeHandle
```

A retained handle to an OpenTimelineIO serializable object. Every wrapper owns one native reference.

Ownership: a wrapper holds one reference to a reference-counted native object. Dispose it, or let the finalizer run, to release that reference; a child that a parent still holds stays alive. Two wrappers can refer to the same native object, so compare with `IsSameObject` (same native object) or `IsEquivalentTo` (deep structural equality), not with reference equality.Thread safety: the object graph is not thread-safe. The native library serializes every entry point, including release on the finalizer thread, with one process-wide lock, so independent objects can be used from several threads. A graph shared between threads needs your own synchronization.

### Properties

- `bool IsInvalid { get; }` - Whether the wrapper holds no native pointer. It stays false after `Dispose`, because the pointer is not cleared; use `IsClosed` to detect a disposed wrapper. Using a disposed wrapper throws `ObjectDisposedException`.
- `static string NativeVersion { get; }` - The OpenTimelineIO core version the native library was built against.
- `string SchemaName { get; }` - The schema name without the version, for example "Clip".
- `int SchemaVersion { get; }` - The version of this object's schema in the native core, as reported by the native library.
- `static IReadOnlyDictionary<string, int> SchemaVersions { get; }` - The current schema version of every registered schema, keyed by schema name.

### Methods

- `OtioObject Clone()` - Makes a deep copy.
- `bool IsEquivalentTo(OtioObject other)` - Whether the core considers both objects equivalent (deep structural equality). Returns `false` when a limit refuses the comparison: a tree nested deeper than 64 levels, or more than 300,000 visits.
- `bool IsSameObject(OtioObject other)` - Whether both wrappers refer to the same native object.
- `static OtioObject ReadFile(string path, OtioReadOptions options = null)` - Reads an .otio file and returns the root object as its typed wrapper. The file content is read once, checked against `options` (default `Default`), and that same content is parsed.
- `static OtioObject ReadStream(Stream stream, OtioReadOptions options = null)` - Reads an OTIO JSON document from a stream, at most `MaxBytes` bytes, checks it, and parses it.
- `static OtioObject ReadString(string json, OtioReadOptions options = null)` - Parses an OTIO JSON document and returns the root object as its typed wrapper. The text is checked against `options` (default `Default`) first. A NUL character in the text is not rejected; the native parser stops there and ignores what follows.
- `string ToJson(IReadOnlyDictionary<string, int> targetVersions, int indent = 4)` - Serializes the object, downgrading each named schema to the given version. A name that is not a registered schema (for example the upstream family names Adapter, HookScript, MediaLinker, PluginManifest, SchemaDef and Test) is ignored.
- `string ToJson(int indent = 4)` - Serializes the object to OTIO JSON. The indent is clamped to 0..`MaxIndent`.
- `void WriteFile(string path, int indent = 4)` - Serializes the object to OTIO JSON and writes it to the file as UTF-8 (no byte order mark), identical to the UTF-8 encoding of `ToJson`, without a managed or native copy of the whole document. The bytes are streamed to a temporary file in the destination folder, which is flushed and moved over the destination only when the whole document was written, so a refusal or a failure (including a full disk) leaves any existing file unchanged. The native library is locked against other OtioSharp calls while the temporary file is written, which is local disk I/O only. A symbolic link at the path is replaced, not followed, and on Unix the new file is created owner-only (0600) and takes the permissions of the regular file it replaces without set-user-ID, set-group-ID, sticky or group and other write bits, or stays 0600 when there is none or the path is a link.
- `void WriteTo(Stream destination, int indent = 4)` - Serializes the object to OTIO JSON as UTF-8 bytes (no byte order mark) and streams it to the stream in chunks of at most 64 KiB, so neither a managed nor a native copy of the whole document exists. The bytes are identical to the UTF-8 encoding of `ToJson`. The stream is not flushed or closed. A document that exceeds the write limits is refused before anything is written. The native library is locked against every other OtioSharp call in the process for the whole write, so use a fast stream, never call OtioSharp from the stream (that throws `InvalidOperationException`), and do not wait on another thread that uses OtioSharp from inside it; prefer `WriteFile` for a slow destination. If the stream throws, the write stops and the same exception is rethrown; bytes already handed to the stream stay there.

### Fields

- `const int MaxIndent = 32` - The largest indent accepted by `ToJson`; larger values are clamped.


## `OtioReadOptions`

```csharp
public sealed class OtioReadOptions : IEquatable<OtioReadOptions>
```

Limits applied to untrusted text before it reaches the native parser.

### Constructors

- `OtioReadOptions()`

### Properties

- `static OtioReadOptions Default { get; }` - The options used when a read call does not pass its own: 256 levels, 64 MiB, 200,000 OTIO objects, 3,000,000 values, 33,554,432 units of parse work and 64 levels of object nesting. It is an immutable shared instance; pass a different `OtioReadOptions` to a call, or derive one with `Default with { MaxDepth = 64 }`.
- `long MaxBytes { get; init; }` - The largest document accepted, in bytes; a document of exactly this size is accepted. Default 64 MiB; valid values are 1 to `MaxValue`, otherwise the setter throws `ArgumentOutOfRangeException`. A larger document raises `OtioException` with code `DocumentTooLargeCode`.
- `int MaxDepth { get; init; }` - The deepest object and array nesting accepted. Default 256 (`DefaultMaxDepth`); valid values are 1 to `MaxSupportedDepth`, otherwise the setter throws `ArgumentOutOfRangeException`. A document nested deeper raises `OtioException` with code `NestingTooDeepCode`.
- `int MaxObjectDepth { get; init; }` - The deepest nesting of OTIO objects inside one another, counted apart from JSON nesting (a clip in a track in a stack in a timeline is four levels). Default 64 (`DefaultMaxObjectDepth`); real timelines nest about 5 to 10 levels. The maximum equals the default because the native core recurses once per level on write, clone and compare, and 64 levels is the depth proven on a default 1 MiB Windows stack. Valid values are 1 to `MaxSupportedObjectDepth`, otherwise the setter throws `ArgumentOutOfRangeException`. A deeper document raises `OtioException` with code `ObjectsTooDeepCode`.
- `long MaxObjects { get; init; }` - The most OTIO objects (JSON objects that carry an `OTIO_SCHEMA` key, at any depth) a document may hold. Default 200,000 (`DefaultMaxObjects`); valid values are 1 to `MaxValue`, otherwise the setter throws `ArgumentOutOfRangeException`. Objects whose schema is exactly one of the value schemas RationalTime.1, TimeRange.1, TimeTransform.1, Color.1, V2d.1 or Box2d.1 are not counted, so a clip with a source range and a media reference counts as two objects. Each counted object costs the native parser about 0.7 to 2.1 KiB, so the default keeps that part under about 420 MiB. A larger document raises `OtioException` with code `TooManyObjectsCode`.
- `long MaxValues { get; init; }` - The most JSON values (every object, array, string, number, boolean and null, at any depth) a document may hold. Default 3,000,000 (`DefaultMaxValues`); valid values are 1 to `MaxValue`, otherwise the setter throws `ArgumentOutOfRangeException`. Each value costs the native parser up to about 230 bytes (about 650 MiB for 3,000,000 values; with the object limit also reached, about 1.1 GiB in all). A larger document raises `OtioException` with code `TooManyValuesCode`.
- `long MaxWork { get; init; }` - The most parse work a document may cost: the sum, over every JSON value, of its nesting depth, plus the nesting depth for every 64 bytes of each string or key. The native parser copies each finished subtree into its parent at every nesting level, so deeply nested documents cost far more CPU than their size suggests, at about 0.1 to 0.25 microseconds per unit. Default 33,554,432 (`DefaultMaxWork`), about 8 seconds in the worst case (measured 5 to 8 seconds for nested dictionaries; byte-heavy strings are cheaper); valid values are 1 to `MaxValue`, otherwise the setter throws `ArgumentOutOfRangeException`. A larger document raises `OtioException` with code `TooMuchWorkCode`.

### Fields

- `const int DefaultMaxDepth = 256` - The nesting depth accepted by `Default`, and by metadata conversion.
- `const int DefaultMaxObjectDepth = 64` - The OTIO object nesting accepted by `Default`.
- `const long DefaultMaxObjects = 200000` - The OTIO object count accepted by `Default`.
- `const long DefaultMaxValues = 3000000` - The JSON value count accepted by `Default`.
- `const long DefaultMaxWork = 33554432` - The parse work accepted by `Default`.
- `const int DocumentTooLargeCode = 8` - The error code raised when the size limit is exceeded.
- `const int FileOpenFailedCode = 1007` - The error code raised when a file cannot be opened.
- `const int MaxSupportedDepth = 1024` - The largest nesting depth that can be configured.
- `const int MaxSupportedObjectDepth = 64` - The largest OTIO object nesting that can be configured.
- `const int NestingTooDeepCode = 7` - The error code raised when the nesting limit is exceeded.
- `const int NotRegularFileCode = 14` - The error code raised when a native file read targets something other than a regular file.
- `const int ObjectReferencesCode = 13` - The error code raised when a document uses object references (an `OTIO_REF_ID` key), which this library never writes and refuses to read.
- `const int ObjectsTooDeepCode = 10` - The error code raised when OTIO objects nest deeper than `MaxObjectDepth`.
- `const int TooManyObjectsCode = 9` - The error code raised when the document holds more OTIO objects than `MaxObjects`.
- `const int TooManyValuesCode = 11` - The error code raised when the document holds more JSON values than `MaxValues`.
- `const int TooMuchWorkCode = 12` - The error code raised when the document costs more to parse than `MaxWork`.


## `RationalTime`

```csharp
public struct RationalTime : IComparable<RationalTime>, IEquatable<RationalTime>
```

A point in time as a value counted at a rate, matching opentime's RationalTime.

Equality follows opentime and ignores the representation: `new RationalTime(1, 24)` equals `new RationalTime(2, 48)`, because one time rescaled to the other's rate has the same value. The comparison is exact on doubles, so times computed by different routes can differ in the last bit; use `AlmostEqual` for those, remembering that its delta is in units of the other time's rate. The hash code is computed from the time in seconds rounded to microseconds.

### Constructors

- `RationalTime(double Value, double Rate)` - A point in time as a value counted at a rate, matching opentime's RationalTime.

### Properties

- `double Rate { get; init; }`
- `double Value { get; init; }`
- `static RationalTime Zero { get; }` - The time 0 at a rate of 1.

### Methods

- `RationalTime RescaledTo(RationalTime other)` - This time expressed at another rate.
- `RationalTime RescaledTo(double newRate)` - This time expressed at another rate.
- `bool AlmostEqual(RationalTime other, double delta = 0)` - Whether this time, rescaled to the rate of `other`, differs from `other`'s value by no more than `delta`. The delta is in units of the other time's rate (frames at 24 means 1/24 s), not in seconds, as in opentime.
- `bool Equals(RationalTime other)` - Equality as in opentime: this time rescaled to the other's rate has the other's value, so 1/24 equals 2/48.
- `double ToSeconds()` - The time in seconds.
- `double ValueRescaledTo(double newRate)` - The value expressed at `newRate`.
- `int CompareTo(RationalTime other)` - Orders two times by their value in seconds, regardless of rate; consistent with the comparison operators, not with `Equals`, which also compares exact rescaled values.
- `int GetHashCode()` - Hash of the time in seconds rounded to microseconds; values that compare equal hash alike except at rounding boundaries.
- `int ToFrames()` - The value truncated to a whole frame number.
- `static RationalTime DurationFromStartEndTime(RationalTime start, RationalTime endExclusive)` - The duration between a start and an exclusive end time.
- `static RationalTime FromFrames(double frame, double rate)` - Creates a time from a frame number at a rate.
- `static RationalTime FromSeconds(double seconds)` - Creates a time from seconds.
- `static RationalTime FromTimecode(string timecode, double rate)` - Parses a SMPTE timecode string at `rate`.
- `string ToTimecode(double rate, DropFrameMode dropFrame = InferFromRate)` - Formats the time as a SMPTE timecode string at `rate`.

### Operators

- `static RationalTime op_Addition(RationalTime left, RationalTime right)` - The sum of two times, expressed at the higher of the two rates.
- `static RationalTime op_Subtraction(RationalTime left, RationalTime right)` - The difference of two times, expressed at the higher of the two rates.
- `static bool op_GreaterThan(RationalTime left, RationalTime right)` - Whether `left` is later than `right`, compared in seconds regardless of rate.
- `static bool op_GreaterThanOrEqual(RationalTime left, RationalTime right)` - Whether `left` is later than or the same as `right`, compared in seconds regardless of rate.
- `static bool op_LessThan(RationalTime left, RationalTime right)` - Whether `left` is earlier than `right`, compared in seconds regardless of rate.
- `static bool op_LessThanOrEqual(RationalTime left, RationalTime right)` - Whether `left` is earlier than or the same as `right`, compared in seconds regardless of rate.


## `SerializableCollection`

```csharp
public sealed class SerializableCollection : MetadataObject
```

A plain collection of objects.

### Constructors

- `SerializableCollection()` - Creates an empty collection.

### Properties

- `OtioList<OtioObject> Children { get; }` - The children, in order.

### Methods

- `IEnumerable<Clip> EachClip()` - Every clip below this object.
- `IReadOnlyList<Clip> FindClips(TimeRange? searchRange = null, bool shallowSearch = false)` - Every clip below this object, optionally limited to a search range and to direct children.


## `Stack`

```csharp
public sealed class Stack : Composition
```

A composition whose children play at the same time.

### Constructors

- `Stack()` - Creates an empty stack.


## `TimeEffect`

```csharp
public class TimeEffect : Effect
```

The base schema of effects that change timing. It cannot be created from managed code; it appears when a document that contains one is read.


## `TimeRange`

```csharp
public struct TimeRange : IEquatable<TimeRange>
```

A span of time: a start and a duration, matching opentime's TimeRange.

Equality is tolerant, as in opentime: two ranges are equal when their starts and their durations each differ by less than `DefaultEpsilonSeconds`. A tolerant equality cannot have a matching hash, so `GetHashCode` is constant and a `TimeRange` is a poor dictionary key or set member.

### Constructors

- `TimeRange(RationalTime StartTime, RationalTime Duration)` - A span of time: a start and a duration, matching opentime's TimeRange.

### Properties

- `RationalTime Duration { get; init; }`
- `RationalTime EndTimeExclusive { get; }` - The first time after the range.
- `RationalTime EndTimeInclusive { get; }` - The last time inside the range.
- `RationalTime StartTime { get; init; }`

### Methods

- `TimeRange ExtendedBy(TimeRange other)` - The smallest range that contains this range and `other`.
- `bool Contains(RationalTime time)` - Whether the time or range lies inside this range.
- `bool Contains(TimeRange other, double epsilonSeconds = 2.6041666666666666E-06)` - Whether `other` lies strictly inside this range: it must start at least `epsilonSeconds` after this range starts and end at least that much before this range ends, so with the default epsilon a range does not contain itself or a range that shares an edge with it. With an epsilon of 0 a range contains itself.
- `bool Equals(TimeRange other)` - Equality as in opentime: start and duration each differ by less than `DefaultEpsilonSeconds`.
- `bool Intersects(TimeRange other, double epsilonSeconds = 2.6041666666666666E-06)` - Whether the range intersects `other`.
- `bool Overlaps(TimeRange other, double epsilonSeconds = 2.6041666666666666E-06)` - Whether `other` starts inside this range and ends after it ends, each by at least `epsilonSeconds`. It is one-sided: it is false when `other` ends before or at this range's end, so use `Intersects` for a symmetric test.
- `int GetHashCode()` - A constant: the tolerant equality cannot be paired with a finer hash.
- `static TimeRange FromStartEndTime(RationalTime start, RationalTime endExclusive)` - Creates a range from a start and an exclusive end time.

### Fields

- `const double DefaultEpsilonSeconds = 2.6041666666666666E-06` - The tolerance opentime uses when comparing ranges, in seconds.


## `TimeTransform`

```csharp
public struct TimeTransform : IEquatable<TimeTransform>
```

An offset and scale applied to times, matching opentime's TimeTransform.

### Constructors

- `TimeTransform(RationalTime Offset, double Scale = 1, double Rate = -1)` - An offset and scale applied to times, matching opentime's TimeTransform.

### Properties

- `RationalTime Offset { get; init; }`
- `double Rate { get; init; }`
- `double Scale { get; init; }`

### Methods

- `RationalTime AppliedTo(RationalTime time)` - Applies the offset and scale to a time.


## `Timeline`

```csharp
public sealed class Timeline : MetadataObject
```

The root of an edit: a stack of tracks with an optional global start time.

### Constructors

- `Timeline()` - Creates an empty timeline.

### Properties

- `RationalTime Duration { get; }` - The duration of the object.
- `RationalTime? GlobalStartTime { get; set; }` - The timecode of the first frame, or null.
- `Stack Tracks { get; set; }` - The stack of tracks.

### Methods

- `IEnumerable<Clip> EachClip()` - Every clip below this object.
- `IReadOnlyList<Clip> FindClips(TimeRange? searchRange = null, bool shallowSearch = false)` - Every clip below this object, optionally limited to a search range and to direct children.


## `Track`

```csharp
public sealed class Track : Composition
```

A composition whose children play one after another.

### Constructors

- `Track()` - Creates an empty track.

### Properties

- `string Kind { get; set; }` - The kind of track, such as "Video" or "Audio".


## `Transition`

```csharp
public sealed class Transition : Composable
```

A transition between two neighbouring items.

### Constructors

- `Transition()` - Creates a transition with zero in and out offsets.

### Properties

- `RationalTime InOffset { get; set; }` - The time the transition extends before the cut.
- `RationalTime OutOffset { get; set; }` - The time the transition extends after the cut.
- `string TransitionType { get; set; }` - The kind of transition, such as "SMPTE_Dissolve".


## `UnknownSchema`

```csharp
public sealed class UnknownSchema : OtioObject
```

An object whose schema is not registered; it is preserved verbatim on write.

### Properties

- `string OriginalSchemaName { get; }` - The schema name found in the document.
- `int OriginalSchemaVersion { get; }` - The schema version found in the document.

