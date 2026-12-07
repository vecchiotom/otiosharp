using System.Runtime.InteropServices;

namespace OtioSharp;

/// <summary>A retained handle to an OpenTimelineIO serializable object. Every wrapper owns one native reference.</summary>
public abstract class OtioObject : SafeHandle
{
    private protected OtioObject(string schemaName)
        : base(IntPtr.Zero, true)
    {
        SetHandle(CreateNative(schemaName));
    }

    private protected OtioObject(IntPtr existingHandle)
        : base(IntPtr.Zero, true)
    {
        SetHandle(existingHandle);
    }

    public override bool IsInvalid => handle == IntPtr.Zero;

    /// <summary>The OpenTimelineIO core version the native library was built against.</summary>
    public static string NativeVersion => Marshal.PtrToStringUTF8(NativeMethods.Version()) ?? string.Empty;

    /// <summary>The current schema version of every registered schema, keyed by schema name.</summary>
    public static unsafe IReadOnlyDictionary<string, int> SchemaVersions
    {
        get
        {
            NativeError error = default;
            var text = NativeMethods.SchemaVersionMap(&error);
            var map = TakeString(text, error);
            return map.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(entry => entry.Split('='))
                .ToDictionary(parts => parts[0], parts => int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The schema name without the version, for example "Clip".</summary>
    public string SchemaName
    {
        get
        {
            using var pin = Pin();
            return TakeString(NativeMethods.SchemaName(pin.Handle), default);
        }
    }

    public int SchemaVersion
    {
        get
        {
            using var pin = Pin();
            return NativeMethods.SchemaVersion(pin.Handle);
        }
    }

    /// <summary>Reads an .otio file and returns the root object as its typed wrapper. The file content is read once, checked against <paramref name="options"/> (default <see cref="OtioReadOptions.Default"/>), and that same content is parsed.</summary>
    public static OtioObject ReadFile(string path, OtioReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        string text;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            text = (options ?? OtioReadOptions.Default).ReadChecked(stream);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ReadFileNatively(path);
        }

        return ReadCheckedString(text);
    }

    /// <summary>Reads an OTIO JSON document from a stream, at most <see cref="OtioReadOptions.MaxBytes"/> bytes, checks it, and parses it.</summary>
    public static OtioObject ReadStream(Stream stream, OtioReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return ReadCheckedString((options ?? OtioReadOptions.Default).ReadChecked(stream));
    }

    /// <summary>Parses an OTIO JSON document and returns the root object as its typed wrapper. The text is checked against <paramref name="options"/> (default <see cref="OtioReadOptions.Default"/>) first.</summary>
    public static unsafe OtioObject ReadString(string json, OtioReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        (options ?? OtioReadOptions.Default).CheckText(json);
        return ReadCheckedString(json);
    }

    private static unsafe OtioObject ReadCheckedString(string json)
    {
        NativeError error = default;
        return Wrap(NativeMethods.ReadString(json, &error), error);
    }

    private static unsafe OtioObject ReadFileNatively(string path)
    {
        NativeError error = default;
        return Wrap(NativeMethods.ReadFile(path, &error), error);
    }

    /// <summary>The largest indent accepted by <see cref="ToJson(int)"/>; larger values are clamped.</summary>
    public const int MaxIndent = 32;

    /// <summary>Serializes the object to OTIO JSON. The indent is clamped to 0..<see cref="MaxIndent"/>.</summary>
    public unsafe string ToJson(int indent = 4)
    {
        using var pin = Pin();
        NativeError error = default;
        return TakeString(NativeMethods.WriteString(pin.Handle, ClampIndent(indent), &error), error);
    }

    /// <summary>Serializes the object, downgrading each named schema to the given version.</summary>
    public unsafe string ToJson(IReadOnlyDictionary<string, int> targetVersions, int indent = 4)
    {
        ArgumentNullException.ThrowIfNull(targetVersions);
        var manifest = string.Join(';', targetVersions.Select(entry => FormattableString.Invariant($"{entry.Key}={entry.Value}")));
        using var pin = Pin();
        NativeError error = default;
        return TakeString(NativeMethods.WriteStringDowngraded(pin.Handle, ClampIndent(indent), manifest, &error), error);
    }

    /// <summary>Makes a deep copy.</summary>
    public unsafe OtioObject Clone()
    {
        using var pin = Pin();
        NativeError error = default;
        return Wrap(NativeMethods.Clone(pin.Handle, &error), error);
    }

    /// <summary>Whether the core considers both objects equivalent (deep structural equality).</summary>
    public bool IsEquivalentTo(OtioObject other)
    {
        ArgumentNullException.ThrowIfNull(other);
        using var left = Pin();
        using var right = other.Pin();
        return NativeMethods.IsEquivalent(left.Handle, right.Handle) != 0;
    }

    /// <summary>Whether both wrappers refer to the same native object.</summary>
    public bool IsSameObject(OtioObject? other)
    {
        if (other is null)
        {
            return false;
        }

        using var left = Pin();
        using var right = other.Pin();
        return NativeMethods.IsSameObject(left.Handle, right.Handle) != 0;
    }

    protected override bool ReleaseHandle()
    {
        NativeMethods.Release(handle);
        return true;
    }

    internal static OtioObject? WrapOrNull(IntPtr native)
    {
        return native == IntPtr.Zero ? null : Wrap(native, default);
    }

    internal static OtioObject Wrap(IntPtr native, NativeError error)
    {
        if (native == IntPtr.Zero)
        {
            throw new OtioException(error.Code, error.GetMessage());
        }

        var schema = TakeString(NativeMethods.SchemaName(native), default);
        return SchemaRegistry.Create(schema, native);
    }

    private static int ClampIndent(int indent) => Math.Clamp(indent, 0, MaxIndent);

    internal Pinned Pin() => new(this);

    internal static string TakeString(IntPtr text, NativeError error)
    {
        if (text == IntPtr.Zero)
        {
            throw new OtioException(error.Code, error.GetMessage());
        }

        try
        {
            return Marshal.PtrToStringUTF8(text) ?? string.Empty;
        }
        finally
        {
            NativeMethods.StringFree(text);
        }
    }

    internal unsafe string GetString(string key)
    {
        using var pin = Pin();
        NativeError error = default;
        return TakeString(NativeMethods.GetString(pin.Handle, key, &error), error);
    }

    internal unsafe void SetString(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        using var pin = Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.SetString(pin.Handle, key, value, &error));
    }

    internal unsafe double GetDouble(string key)
    {
        using var pin = Pin();
        NativeError error = default;
        double value;
        error.ThrowIfFailed(NativeMethods.GetDouble(pin.Handle, key, &value, &error));
        return value;
    }

    internal unsafe void SetDouble(string key, double value)
    {
        using var pin = Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.SetDouble(pin.Handle, key, value, &error));
    }

    internal unsafe long GetInt(string key)
    {
        using var pin = Pin();
        NativeError error = default;
        long value;
        error.ThrowIfFailed(NativeMethods.GetInt(pin.Handle, key, &value, &error));
        return value;
    }

    internal unsafe void SetInt(string key, long value)
    {
        using var pin = Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.SetInt(pin.Handle, key, value, &error));
    }

    internal unsafe bool GetBool(string key)
    {
        using var pin = Pin();
        NativeError error = default;
        int value;
        error.ThrowIfFailed(NativeMethods.GetBool(pin.Handle, key, &value, &error));
        return value != 0;
    }

    internal unsafe void SetBool(string key, bool value)
    {
        using var pin = Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.SetBool(pin.Handle, key, value ? 1 : 0, &error));
    }

    internal unsafe RationalTime? GetTime(string key)
    {
        using var pin = Pin();
        NativeError error = default;
        RationalTime value = default;
        int present;
        error.ThrowIfFailed(NativeMethods.GetTime(pin.Handle, key, &value, &present, &error));
        return present != 0 ? value : null;
    }

    internal unsafe void SetTime(string key, RationalTime? value)
    {
        using var pin = Pin();
        NativeError error = default;
        var local = value.GetValueOrDefault();
        error.ThrowIfFailed(NativeMethods.SetTime(pin.Handle, key, value.HasValue ? &local : null, &error));
    }

    internal unsafe TimeRange? GetRange(string key)
    {
        using var pin = Pin();
        NativeError error = default;
        TimeRange value = default;
        int present;
        error.ThrowIfFailed(NativeMethods.GetRange(pin.Handle, key, &value, &present, &error));
        return present != 0 ? value : null;
    }

    internal unsafe void SetRange(string key, TimeRange? value)
    {
        using var pin = Pin();
        NativeError error = default;
        var local = value.GetValueOrDefault();
        error.ThrowIfFailed(NativeMethods.SetRange(pin.Handle, key, value.HasValue ? &local : null, &error));
    }

    internal unsafe T? GetObject<T>(string key)
        where T : OtioObject
    {
        using var pin = Pin();
        NativeError error = default;
        var native = NativeMethods.GetObject(pin.Handle, key, &error);
        if (native == IntPtr.Zero)
        {
            if (error.Code != 0)
            {
                throw new OtioException(error.Code, error.GetMessage());
            }

            return null;
        }

        return (T)Wrap(native, error);
    }

    internal unsafe void SetObject(string key, OtioObject? value)
    {
        using var pin = Pin();
        using var child = value?.Pin();
        NativeError error = default;
        error.ThrowIfFailed(NativeMethods.SetObject(pin.Handle, key, child?.Handle ?? IntPtr.Zero, &error));
    }

    internal unsafe IReadOnlyList<Clip> FindClipsCore(TimeRange? searchRange, bool shallow)
    {
        using var pin = Pin();
        NativeError error = default;
        var range = searchRange.GetValueOrDefault();
        IntPtr* handles;
        int count;
        error.ThrowIfFailed(NativeMethods.FindClips(pin.Handle, searchRange.HasValue ? &range : null, shallow ? 1 : 0, &handles, &count, &error));
        try
        {
            var result = new List<Clip>(count);
            for (var i = 0; i < count; i++)
            {
                result.Add((Clip)Wrap(handles[i], default));
            }

            return result;
        }
        finally
        {
            NativeMethods.HandlesFree(handles);
        }
    }

    private static unsafe IntPtr CreateNative(string schemaName)
    {
        NativeError error = default;
        var native = NativeMethods.Create(schemaName, &error);
        if (native == IntPtr.Zero)
        {
            throw new OtioException(error.Code, error.GetMessage());
        }

        return native;
    }

    internal readonly struct Pinned : IDisposable
    {
        private readonly SafeHandle owner;
        private readonly bool added;

        internal Pinned(SafeHandle owner)
        {
            this.owner = owner;
            var success = false;
            owner.DangerousAddRef(ref success);
            added = success;
        }

        internal IntPtr Handle => owner.DangerousGetHandle();

        public void Dispose()
        {
            if (added)
            {
                owner.DangerousRelease();
            }
        }
    }
}
