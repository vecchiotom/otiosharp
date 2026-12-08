using System.Runtime.InteropServices;

namespace OtioSharp;

/// <summary>A retained handle to an OpenTimelineIO serializable object. Every wrapper owns one native reference.</summary>
/// <remarks>
/// <para>Ownership: a wrapper holds one reference to a reference-counted native object. Dispose it, or let the finalizer run, to release that reference; a child that a parent still holds stays alive. Two wrappers can refer to the same native object, so compare with <see cref="IsSameObject(OtioObject?)"/> (same native object) or <see cref="IsEquivalentTo(OtioObject)"/> (deep structural equality), not with reference equality.</para>
/// <para>Thread safety: the object graph is not thread-safe. The native library serializes every entry point, including release on the finalizer thread, with one process-wide lock, so independent objects can be used from several threads. A graph shared between threads needs your own synchronization.</para>
/// </remarks>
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

    /// <summary>Whether the wrapper holds no native pointer. It stays false after <see cref="SafeHandle.Dispose()"/>, because the pointer is not cleared; use <see cref="SafeHandle.IsClosed"/> to detect a disposed wrapper. Using a disposed wrapper throws <see cref="ObjectDisposedException"/>.</summary>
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

    /// <summary>The version of this object's schema in the native core, as reported by the native library.</summary>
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
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new OtioException(OtioReadOptions.FileOpenFailedCode, OtioReadOptions.TruncatedMessage("FILE_OPEN_FAILED: " + path));
        }

        using (stream)
        {
            var effective = options ?? OtioReadOptions.Default;
            return ReadCheckedBuffer(effective.ReadChecked(stream, out _), effective);
        }
    }

    /// <summary>Reads an OTIO JSON document from a stream, at most <see cref="OtioReadOptions.MaxBytes"/> bytes, checks it, and parses it.</summary>
    public static OtioObject ReadStream(Stream stream, OtioReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var effective = options ?? OtioReadOptions.Default;
        return ReadCheckedBuffer(effective.ReadChecked(stream, out _), effective);
    }

    /// <summary>Parses an OTIO JSON document and returns the root object as its typed wrapper. The text is checked against <paramref name="options"/> (default <see cref="OtioReadOptions.Default"/>) first. A NUL character in the text is not rejected; the native parser stops there and ignores what follows.</summary>
    public static unsafe OtioObject ReadString(string json, OtioReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var effective = options ?? OtioReadOptions.Default;
        return ReadCheckedBuffer(effective.EncodeChecked(json, out _), effective);
    }

    private static unsafe OtioObject ReadCheckedBuffer(byte[] terminated, OtioReadOptions options)
    {
        NativeError error = default;
        var limits = options.ToNativeLimits();
        fixed (byte* json = terminated)
        {
            return Wrap(NativeMethods.ReadStringLimited(json, &limits, &error), error);
        }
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

    /// <summary>Serializes the object to OTIO JSON as UTF-8 bytes (no byte order mark) and streams it to the stream in chunks of at most 64 KiB, so neither a managed nor a native copy of the whole document exists. The bytes are identical to the UTF-8 encoding of <see cref="ToJson(int)"/>. The stream is not flushed or closed. A document that exceeds the write limits is refused before anything is written. The native library is locked against every other OtioSharp call in the process for the whole write, so use a fast stream, never call OtioSharp from the stream (that throws <see cref="InvalidOperationException"/>), and do not wait on another thread that uses OtioSharp from inside it; prefer <see cref="WriteFile(string, int)"/> for a slow destination. If the stream throws, the write stops and the same exception is rethrown; bytes already handed to the stream stay there.</summary>
    public void WriteTo(Stream destination, int indent = 4)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The stream does not support writing.", nameof(destination));
        }

        NativeSink.Write(this, destination, ClampIndent(indent));
    }

    /// <summary>Serializes the object to OTIO JSON and writes it to the file as UTF-8 (no byte order mark), identical to the UTF-8 encoding of <see cref="ToJson(int)"/>, without a managed or native copy of the whole document. The bytes are streamed to a temporary file in the destination folder, which is flushed and moved over the destination only when the whole document was written, so a refusal or a failure (including a full disk) leaves any existing file unchanged. The native library is locked against other OtioSharp calls while the temporary file is written, which is local disk I/O only. A symbolic link at the path is replaced, not followed, and on Unix the new file is created owner-only (0600) and takes the permissions of the regular file it replaces without set-user-ID, set-group-ID, sticky or group and other write bits, or stays 0600 when there is none or the path is a link.</summary>
    public void WriteFile(string path, int indent = 4) => WriteFile(path, indent, null);

    internal void WriteFile(string path, int indent, Func<Stream, Stream>? wrap, string? temporaryName = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath) ?? throw new ArgumentException("The path has no directory.", nameof(path));
        var temporary = Path.Combine(directory, temporaryName ?? $".{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            var create = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 1 };
            if (!OperatingSystem.IsWindows())
            {
                create.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(temporary, create))
            {
                created = true;
                NativeSink.Write(this, wrap?.Invoke(stream) ?? stream, ClampIndent(indent));
                stream.Flush(true);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, ReplacementMode(fullPath));
            }

            File.Move(temporary, fullPath, true);
            created = false;
        }
        finally
        {
            if (created)
            {
                File.Delete(temporary);
            }
        }
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static UnixFileMode ReplacementMode(string path)
    {
        const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        const UnixFileMode Ceiling = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        var info = new FileInfo(path);
        if (info.LinkTarget is not null || !info.Exists)
        {
            return OwnerOnly;
        }

        return File.GetUnixFileMode(path) & Ceiling;
    }

    /// <summary>Serializes the object, downgrading each named schema to the given version. A name that is not a registered schema (for example the upstream family names Adapter, HookScript, MediaLinker, PluginManifest, SchemaDef and Test) is ignored.</summary>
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

    /// <summary>Whether the core considers both objects equivalent (deep structural equality). Returns <c>false</c> when a limit refuses the comparison: a tree nested deeper than 64 levels, or more than 300,000 visits.</summary>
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

    /// <summary>Releases the native object; called once by the safe handle machinery when the wrapper is disposed or finalized. The native object is reference counted, so a child still held by a parent stays alive.</summary>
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

    internal Pinned Pin()
    {
        NativeSink.ThrowIfReceiving();
        return new Pinned(this);
    }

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
