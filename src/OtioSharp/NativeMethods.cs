using System.Runtime.InteropServices;

namespace OtioSharp;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NativeError
{
    internal const int MessageCapacity = 512;

    internal int Code;
    internal fixed byte Message[MessageCapacity];

    internal readonly string GetMessage()
    {
        fixed (byte* message = Message)
        {
            return Marshal.PtrToStringUTF8((IntPtr)message) ?? string.Empty;
        }
    }

    internal readonly void ThrowIfFailed(int status)
    {
        if (status != 0)
        {
            throw new OtioException(Code != 0 ? Code : status, GetMessage());
        }
    }
}

internal static class NativeAbi
{
    internal const int Expected = 5;

    internal static void Verify(int actual)
    {
        if (actual != Expected)
        {
            throw new OtioException(
                -1,
                $"The native library reports ABI version {actual} but this build of OtioSharp requires {Expected}.");
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeReadLimits
{
    internal long MaxObjects;
    internal long MaxValues;
    internal long MaxWork;
    internal int MaxObjectDepth;
    internal int Reserved;
}

internal static unsafe partial class NativeMethods
{
    private const string Library = NativeLibraryResolver.LibraryName;

    static NativeMethods()
    {
        NativeLibraryResolver.EnsureRegistered();
        NativeAbi.Verify(AbiVersion());
    }

    [LibraryImport(Library, EntryPoint = "otio_version")]
    internal static partial IntPtr Version();

    [LibraryImport(Library, EntryPoint = "otio_abi_version")]
    internal static partial int AbiVersion();

    [LibraryImport(Library, EntryPoint = "otio_read_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr ReadFile(string path, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_read_string", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr ReadString(string json, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_read_string_limited")]
    internal static partial IntPtr ReadStringLimited(byte* json, NativeReadLimits* limits, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_document_alloc")]
    internal static partial IntPtr DocumentAlloc(long capacity, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_document_data")]
    internal static partial byte* DocumentData(IntPtr document);

    [LibraryImport(Library, EntryPoint = "otio_document_capacity")]
    internal static partial long DocumentCapacity(IntPtr document);

    [LibraryImport(Library, EntryPoint = "otio_document_resize")]
    internal static partial int DocumentResize(IntPtr document, long capacity, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_document_parse")]
    internal static partial IntPtr DocumentParse(IntPtr document, long length, NativeReadLimits* limits, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_document_free")]
    internal static partial void DocumentFree(IntPtr document);

    [LibraryImport(Library, EntryPoint = "otio_write_string")]
    internal static partial IntPtr WriteString(IntPtr handle, int indent, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_write_stream")]
    internal static partial int WriteStream(IntPtr handle, int indent, delegate* unmanaged[Cdecl]<IntPtr, byte*, long, int> sink, IntPtr context, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_write_string_downgraded", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr WriteStringDowngraded(IntPtr handle, int indent, string manifest, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_schema_version_map")]
    internal static partial IntPtr SchemaVersionMap(NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_string_free")]
    internal static partial void StringFree(IntPtr text);

    [LibraryImport(Library, EntryPoint = "otio_retain")]
    internal static partial IntPtr Retain(IntPtr handle);

    [LibraryImport(Library, EntryPoint = "otio_release")]
    internal static partial void Release(IntPtr handle);

    [LibraryImport(Library, EntryPoint = "otio_create", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr Create(string schemaName, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_clone")]
    internal static partial IntPtr Clone(IntPtr handle, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_schema_name")]
    internal static partial IntPtr SchemaName(IntPtr handle);

    [LibraryImport(Library, EntryPoint = "otio_schema_version")]
    internal static partial int SchemaVersion(IntPtr handle);

    [LibraryImport(Library, EntryPoint = "otio_is_unknown_schema")]
    internal static partial int IsUnknownSchema(IntPtr handle);

    [LibraryImport(Library, EntryPoint = "otio_is_equivalent")]
    internal static partial int IsEquivalent(IntPtr left, IntPtr right);

    [LibraryImport(Library, EntryPoint = "otio_is_same_object")]
    internal static partial int IsSameObject(IntPtr left, IntPtr right);

    [LibraryImport(Library, EntryPoint = "otio_get_string", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr GetString(IntPtr handle, string key, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_set_string", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetString(IntPtr handle, string key, string value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_get_double", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int GetDouble(IntPtr handle, string key, double* value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_set_double", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetDouble(IntPtr handle, string key, double value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_get_int", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int GetInt(IntPtr handle, string key, long* value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_set_int", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetInt(IntPtr handle, string key, long value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_get_bool", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int GetBool(IntPtr handle, string key, int* value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_set_bool", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetBool(IntPtr handle, string key, int value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_get_time", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int GetTime(IntPtr handle, string key, RationalTime* value, int* present, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_set_time", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetTime(IntPtr handle, string key, RationalTime* value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_get_range", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int GetRange(IntPtr handle, string key, TimeRange* value, int* present, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_set_range", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetRange(IntPtr handle, string key, TimeRange* value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_get_dict_json", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr GetDictJson(IntPtr handle, string key, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_set_dict_json", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetDictJson(IntPtr handle, string key, string json, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_get_object", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr GetObject(IntPtr handle, string key, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_set_object", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetObject(IntPtr handle, string key, IntPtr value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_list_count", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int ListCount(IntPtr handle, string key, int* count, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_list_get", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr ListGet(IntPtr handle, string key, int index, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_list_insert", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int ListInsert(IntPtr handle, string key, int index, IntPtr child, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_list_remove", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int ListRemove(IntPtr handle, string key, int index, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_list_clear", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int ListClear(IntPtr handle, string key, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_range_of_child_at_index")]
    internal static partial int RangeOfChildAtIndex(IntPtr handle, int index, TimeRange* value, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_find_clips")]
    internal static partial int FindClips(IntPtr handle, TimeRange* searchRange, int shallow, IntPtr** handles, int* count, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_handles_free")]
    internal static partial void HandlesFree(IntPtr* handles);

    [LibraryImport(Library, EntryPoint = "otio_rt_rescaled_to")]
    internal static partial int RtRescaledTo(RationalTime time, double rate, RationalTime* result);

    [LibraryImport(Library, EntryPoint = "otio_rt_add")]
    internal static partial int RtAdd(RationalTime left, RationalTime right, RationalTime* result);

    [LibraryImport(Library, EntryPoint = "otio_rt_subtract")]
    internal static partial int RtSubtract(RationalTime left, RationalTime right, RationalTime* result);

    [LibraryImport(Library, EntryPoint = "otio_rt_to_timecode")]
    internal static partial IntPtr RtToTimecode(RationalTime time, double rate, int dropFrame, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_rt_from_timecode", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RtFromTimecode(string timecode, double rate, RationalTime* result, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_tr_extended_by")]
    internal static partial int TrExtendedBy(TimeRange range, TimeRange other, TimeRange* result);

    [LibraryImport(Library, EntryPoint = "otio_tr_intersects")]
    internal static partial int TrIntersects(TimeRange range, TimeRange other);

    [LibraryImport(Library, EntryPoint = "otio_rt_equal")]
    internal static partial int RtEqual(RationalTime left, RationalTime right);

    [LibraryImport(Library, EntryPoint = "otio_tr_equal")]
    internal static partial int TrEqual(TimeRange left, TimeRange right);

    [LibraryImport(Library, EntryPoint = "otio_tr_contains_range")]
    internal static partial int TrContainsRange(TimeRange range, TimeRange other);

    [LibraryImport(Library, EntryPoint = "otio_tr_overlaps")]
    internal static partial int TrOverlaps(TimeRange range, TimeRange other);

    [LibraryImport(Library, EntryPoint = "otio_media_reference_count")]
    internal static partial int MediaReferenceCount(IntPtr clip, int* count, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_media_reference_key")]
    internal static partial IntPtr MediaReferenceKey(IntPtr clip, int index, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_media_reference_get", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr MediaReferenceGet(IntPtr clip, string key, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_media_reference_set", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MediaReferenceSet(IntPtr clip, string key, IntPtr reference, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_media_reference_remove", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MediaReferenceRemove(IntPtr clip, string key, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_tr_contains_time")]
    internal static partial int TrContainsTime(TimeRange range, RationalTime time);

    [LibraryImport(Library, EntryPoint = "otio_tt_applied_to_time")]
    internal static partial int TtAppliedToTime(RationalTime offset, double scale, double rate, RationalTime time, RationalTime* result);
}
