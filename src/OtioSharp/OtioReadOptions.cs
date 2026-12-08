using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace OtioSharp;

/// <summary>Limits applied to untrusted text before it reaches the native parser.</summary>
public sealed record OtioReadOptions
{
    /// <summary>The error code raised when the nesting limit is exceeded.</summary>
    public const int NestingTooDeepCode = 7;
    /// <summary>The error code raised when the size limit is exceeded.</summary>
    public const int DocumentTooLargeCode = 8;
    /// <summary>The error code raised when the document holds more OTIO objects than <see cref="MaxObjects"/>.</summary>
    public const int TooManyObjectsCode = 9;
    /// <summary>The error code raised when OTIO objects nest deeper than <see cref="MaxObjectDepth"/>.</summary>
    public const int ObjectsTooDeepCode = 10;
    /// <summary>The error code raised when the document holds more JSON values than <see cref="MaxValues"/>.</summary>
    public const int TooManyValuesCode = 11;
    /// <summary>The error code raised when the document costs more to parse than <see cref="MaxWork"/>.</summary>
    public const int TooMuchWorkCode = 12;
    /// <summary>The error code raised when a document uses object references (an <c>OTIO_REF_ID</c> key), which this library never writes and refuses to read.</summary>
    public const int ObjectReferencesCode = 13;
    /// <summary>The error code raised when a native file read targets something other than a regular file.</summary>
    public const int NotRegularFileCode = 14;
    /// <summary>The error code raised when a file cannot be opened.</summary>
    public const int FileOpenFailedCode = 1007;
    /// <summary>The largest nesting depth that can be configured.</summary>
    public const int MaxSupportedDepth = 1024;

    private readonly int maxDepth = DefaultMaxDepth;
    private readonly long maxBytes = 64L * 1024 * 1024;
    private readonly long maxObjects = DefaultMaxObjects;
    private readonly long maxValues = DefaultMaxValues;
    private readonly long maxWork = DefaultMaxWork;
    private readonly int maxObjectDepth = DefaultMaxObjectDepth;

    /// <summary>The OTIO object count accepted by <see cref="Default"/>.</summary>
    public const long DefaultMaxObjects = 200_000;
    /// <summary>The JSON value count accepted by <see cref="Default"/>.</summary>
    public const long DefaultMaxValues = 3_000_000;
    /// <summary>The parse work accepted by <see cref="Default"/>.</summary>
    public const long DefaultMaxWork = 33_554_432;
    /// <summary>The OTIO object nesting accepted by <see cref="Default"/>.</summary>
    public const int DefaultMaxObjectDepth = 64;
    /// <summary>The largest OTIO object nesting that can be configured.</summary>
    public const int MaxSupportedObjectDepth = 64;

    /// <summary>The nesting depth accepted by <see cref="Default"/>, and by metadata conversion.</summary>
    public const int DefaultMaxDepth = 256;

    private static readonly OtioReadOptions SharedDefault = new();

    /// <summary>The options used when a read call does not pass its own: 256 levels, 64 MiB, 200,000 OTIO objects, 3,000,000 values, 33,554,432 units of parse work and 64 levels of object nesting. It is an immutable shared instance; pass a different <see cref="OtioReadOptions"/> to a call, or derive one with <c>Default with { MaxDepth = 64 }</c>.</summary>
    public static OtioReadOptions Default => SharedDefault;

    /// <summary>The deepest object and array nesting accepted. Default 256 (<see cref="DefaultMaxDepth"/>); valid values are 1 to <see cref="MaxSupportedDepth"/>, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. A document nested deeper raises <see cref="OtioException"/> with code <see cref="NestingTooDeepCode"/>.</summary>
    public int MaxDepth
    {
        get => maxDepth;
        init => maxDepth = value is > 0 and <= MaxSupportedDepth
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxDepth), value, $"MaxDepth must be between 1 and {MaxSupportedDepth}.");
    }

    /// <summary>The largest document accepted, in bytes; a document of exactly this size is accepted. Default 64 MiB; valid values are 1 to <see cref="int.MaxValue"/>, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. A larger document raises <see cref="OtioException"/> with code <see cref="DocumentTooLargeCode"/>.</summary>
    public long MaxBytes
    {
        get => maxBytes;
        init => maxBytes = value is > 0 and <= int.MaxValue
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxBytes), value, "MaxBytes must be between 1 and Int32.MaxValue.");
    }

    /// <summary>The most OTIO objects (JSON objects that carry an <c>OTIO_SCHEMA</c> key, at any depth) a document may hold. Default 200,000 (<see cref="DefaultMaxObjects"/>); valid values are 1 to <see cref="long.MaxValue"/>, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Objects whose schema is exactly one of the value schemas RationalTime.1, TimeRange.1, TimeTransform.1, Color.1, V2d.1 or Box2d.1 are not counted, so a clip with a source range and a media reference counts as two objects. Each counted object costs the native parser about 0.7 to 2.1 KiB, so the default keeps that part under about 420 MiB. A larger document raises <see cref="OtioException"/> with code <see cref="TooManyObjectsCode"/>.</summary>
    public long MaxObjects
    {
        get => maxObjects;
        init => maxObjects = value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxObjects), value, "MaxObjects must be greater than zero.");
    }

    /// <summary>The most JSON values (every object, array, string, number, boolean and null, at any depth) a document may hold. Default 3,000,000 (<see cref="DefaultMaxValues"/>); valid values are 1 to <see cref="long.MaxValue"/>, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Each value costs the native parser up to about 230 bytes (about 650 MiB for 3,000,000 values; with the object limit also reached, about 1.1 GiB in all). A larger document raises <see cref="OtioException"/> with code <see cref="TooManyValuesCode"/>.</summary>
    public long MaxValues
    {
        get => maxValues;
        init => maxValues = value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxValues), value, "MaxValues must be greater than zero.");
    }

    /// <summary>The most parse work a document may cost: the sum, over every JSON value, of its nesting depth, plus the nesting depth for every 64 bytes of each string or key. The native parser copies each finished subtree into its parent at every nesting level, so deeply nested documents cost far more CPU than their size suggests, at about 0.1 to 0.25 microseconds per unit. Default 33,554,432 (<see cref="DefaultMaxWork"/>), about 8 seconds in the worst case (measured 5 to 8 seconds for nested dictionaries; byte-heavy strings are cheaper); valid values are 1 to <see cref="long.MaxValue"/>, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. A larger document raises <see cref="OtioException"/> with code <see cref="TooMuchWorkCode"/>.</summary>
    public long MaxWork
    {
        get => maxWork;
        init => maxWork = value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxWork), value, "MaxWork must be greater than zero.");
    }

    /// <summary>The deepest nesting of OTIO objects inside one another, counted apart from JSON nesting (a clip in a track in a stack in a timeline is four levels). Default 64 (<see cref="DefaultMaxObjectDepth"/>); real timelines nest about 5 to 10 levels. The maximum equals the default because the native core recurses once per level on write, clone and compare, and 64 levels is the depth proven on a default 1 MiB Windows stack. Valid values are 1 to <see cref="MaxSupportedObjectDepth"/>, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. A deeper document raises <see cref="OtioException"/> with code <see cref="ObjectsTooDeepCode"/>.</summary>
    public int MaxObjectDepth
    {
        get => maxObjectDepth;
        init => maxObjectDepth = value is > 0 and <= MaxSupportedObjectDepth
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxObjectDepth), value, $"MaxObjectDepth must be between 1 and {MaxSupportedObjectDepth}.");
    }

    internal NativeReadLimits ToNativeLimits() => new()
    {
        MaxObjects = maxObjects,
        MaxValues = maxValues,
        MaxWork = maxWork,
        MaxObjectDepth = maxObjectDepth,
    };

    internal static string TruncatedMessage(string message)
    {
        const int Limit = NativeError.MessageCapacity - 1;
        if (Encoding.UTF8.GetByteCount(message) <= Limit)
        {
            return message;
        }

        var builder = new StringBuilder();
        var bytes = 0;
        foreach (var rune in message.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > Limit)
            {
                break;
            }

            builder.Append(rune.ToString());
        }

        return builder.ToString();
    }

    private static readonly SearchValues<byte> StructuralBytes = SearchValues.Create("\"[]{}"u8);
    private static readonly SearchValues<byte> StringEndBytes = SearchValues.Create("\"\\"u8);

    internal NativeDocument FillText(string json, out int length)
    {
        var count = Encoding.UTF8.GetByteCount(json);
        if (count > MaxBytes)
        {
            throw new OtioException(DocumentTooLargeCode, $"The document exceeds {MaxBytes} bytes.");
        }

        var document = NativeDocument.Allocate(count);
        try
        {
            var content = document.AsSpan(count);
            Encoding.UTF8.GetBytes(json, content);
            CheckDepth(content);
            length = count;
            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    internal NativeDocument FillStream(Stream stream, out int length)
    {
        const int InitialCapacity = 65536;
        const long TrustedHintCeiling = 1024 * 1024;
        const int ReadChunk = 65536;
        var limit = Math.Min(MaxBytes + 1, Array.MaxLength - 1);
        long hint = InitialCapacity;
        if (stream.CanSeek)
        {
            var remaining = Math.Max(0, stream.Length - stream.Position);
            hint = stream is FileStream ? remaining : Math.Min(remaining, TrustedHintCeiling);
        }

        var capacity = (int)Math.Min(hint, limit);
        var document = NativeDocument.Allocate(capacity);
        try
        {
            var filled = 0;
            while (true)
            {
                while (filled < capacity)
                {
                    var read = stream.Read(document.AsSpan(filled, Math.Min(capacity - filled, ReadChunk)));
                    if (read == 0)
                    {
                        return Seal(document, filled, out length);
                    }

                    filled += read;
                }

                if (filled > MaxBytes || filled >= limit)
                {
                    throw new OtioException(DocumentTooLargeCode, $"The document exceeds {MaxBytes} bytes.");
                }

                var probe = stream.ReadByte();
                if (probe < 0)
                {
                    return Seal(document, filled, out length);
                }

                capacity = (int)Math.Min(limit, Math.Max((long)filled * 2, (long)filled + 1));
                document.Resize(capacity);
                document.AsSpan(filled, 1)[0] = (byte)probe;
                filled++;
                if (filled > MaxBytes)
                {
                    throw new OtioException(DocumentTooLargeCode, $"The document exceeds {MaxBytes} bytes.");
                }
            }
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    private NativeDocument Seal(NativeDocument document, int filled, out int length)
    {
        length = filled;
        document.Resize(filled);
        var content = document.AsSpan(filled);
        if (!Utf8.IsValid(content))
        {
            throw new OtioException(1005, "The document is not valid UTF-8.");
        }

        if (content.IndexOf((byte)0) >= 0)
        {
            throw new OtioException(1005, "The document contains a NUL character.");
        }

        CheckDepth(content);
        return document;
    }

    private void CheckDepth(ReadOnlySpan<byte> text)
    {
        var depth = 0;
        var index = 0;
        while (index < text.Length)
        {
            var found = text[index..].IndexOfAny(StructuralBytes);
            if (found < 0)
            {
                return;
            }

            index += found;
            var current = text[index];
            if (current == (byte)'"')
            {
                index++;
                while (true)
                {
                    var end = index < text.Length ? text[index..].IndexOfAny(StringEndBytes) : -1;
                    if (end < 0)
                    {
                        return;
                    }

                    index += end;
                    if (text[index] == (byte)'\\')
                    {
                        index += 2;
                        continue;
                    }

                    index++;
                    break;
                }

                continue;
            }

            if (current is (byte)'[' or (byte)'{')
            {
                if (++depth > MaxDepth)
                {
                    throw new OtioException(NestingTooDeepCode, $"The document nests deeper than {MaxDepth} levels.");
                }
            }
            else if (depth > 0)
            {
                depth--;
            }

            index++;
        }
    }
}

internal sealed unsafe class NativeDocument : IDisposable
{
    private IntPtr handle;

    private NativeDocument(IntPtr handle)
    {
        this.handle = handle;
    }

    internal IntPtr Handle => handle;

    internal long Capacity => NativeMethods.DocumentCapacity(handle);

    internal static NativeDocument Allocate(long capacity)
    {
        NativeError error = default;
        var handle = NativeMethods.DocumentAlloc(capacity, &error);
        if (handle == IntPtr.Zero)
        {
            throw new OtioException(error.Code, error.GetMessage());
        }

        return new NativeDocument(handle);
    }

    internal Span<byte> AsSpan(int length) => new(NativeMethods.DocumentData(handle), length);

    internal Span<byte> AsSpan(int start, int length) => new(NativeMethods.DocumentData(handle) + start, length);

    internal void Resize(long capacity)
    {
        NativeError error = default;
        if (NativeMethods.DocumentResize(handle, capacity, &error) == 0)
        {
            throw new OtioException(error.Code, error.GetMessage());
        }
    }

    internal OtioObject Parse(int length, OtioReadOptions options)
    {
        NativeError error = default;
        var limits = options.ToNativeLimits();
        var native = NativeMethods.DocumentParse(handle, length, &limits, &error);
        handle = IntPtr.Zero;
        return OtioObject.Wrap(native, error);
    }

    public void Dispose()
    {
        if (handle != IntPtr.Zero)
        {
            NativeMethods.DocumentFree(handle);
            handle = IntPtr.Zero;
        }
    }
}
