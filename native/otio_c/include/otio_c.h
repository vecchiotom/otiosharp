#ifndef OTIO_C_H
#define OTIO_C_H

#include <stddef.h>
#include <stdint.h>

#if defined(_WIN32)
#if defined(OTIO_C_BUILDING)
#define OTIO_C_API __declspec(dllexport)
#else
#define OTIO_C_API __declspec(dllimport)
#endif
#elif defined(__GNUC__) || defined(__clang__)
#define OTIO_C_API __attribute__((visibility("default")))
#else
#define OTIO_C_API
#endif

#ifdef __cplusplus
extern "C" {
#endif

#define OTIO_C_ABI_VERSION 5
#define OTIO_ERROR_MESSAGE_CAPACITY 512
#define OTIO_MAX_INDENT 32
#define OTIO_MAX_JSON_DEPTH 1024
#define OTIO_MAX_FILE_BYTES 67108864
#define OTIO_MAX_OBJECT_DEPTH 64
#define OTIO_MAX_TREE_VISITS 1000000
#define OTIO_MAX_COMPARE_VISITS 300000
#define OTIO_DEFAULT_MAX_OBJECTS 200000
#define OTIO_DEFAULT_MAX_VALUES 3000000
#define OTIO_DEFAULT_MAX_WORK 33554432
#define OTIO_DEFAULT_MAX_OBJECT_DEPTH 64

typedef enum otio_error_code {
    OTIO_OK = 0,
    OTIO_ERR_INVALID_ARGUMENT = 1,
    OTIO_ERR_OUT_OF_MEMORY = 2,
    OTIO_ERR_UNKNOWN = 3,
    OTIO_ERR_UNSUPPORTED_KEY = 4,
    OTIO_ERR_CYCLE = 5,
    OTIO_ERR_OUT_OF_RANGE = 6,
    OTIO_ERR_TOO_DEEP = 7,
    OTIO_ERR_TOO_LARGE = 8,
    OTIO_ERR_TOO_MANY_OBJECTS = 9,
    OTIO_ERR_OBJECTS_TOO_DEEP = 10,
    OTIO_ERR_TOO_MANY_VALUES = 11,
    OTIO_ERR_TOO_MUCH_WORK = 12,
    OTIO_ERR_OBJECT_REFERENCE = 13,
    OTIO_ERR_NOT_REGULAR_FILE = 14,
    OTIO_ERR_CORE_BASE = 1000
} otio_error_code;

typedef struct otio_error {
    int32_t code;
    char message[OTIO_ERROR_MESSAGE_CAPACITY];
} otio_error;

typedef struct otio_object otio_object;

typedef struct otio_document otio_document;

typedef struct otio_read_limits {
    int64_t max_objects;
    int64_t max_values;
    int64_t max_work;
    int32_t max_object_depth;
    int32_t reserved;
} otio_read_limits;

typedef struct otio_rational_time {
    double value;
    double rate;
} otio_rational_time;

typedef struct otio_time_range {
    otio_rational_time start_time;
    otio_rational_time duration;
} otio_time_range;

OTIO_C_API const char* otio_version(void);
OTIO_C_API int32_t otio_abi_version(void);

OTIO_C_API otio_object* otio_read_file(const char* utf8_path, otio_error* error);
OTIO_C_API otio_object* otio_read_string(const char* utf8_json, otio_error* error);
OTIO_C_API otio_object* otio_read_file_limited(const char* utf8_path, const otio_read_limits* limits, otio_error* error);
OTIO_C_API otio_object* otio_read_string_limited(const char* utf8_json, const otio_read_limits* limits, otio_error* error);

OTIO_C_API otio_document* otio_document_alloc(int64_t capacity, otio_error* error);
OTIO_C_API unsigned char* otio_document_data(otio_document* document);
OTIO_C_API int64_t otio_document_capacity(const otio_document* document);
OTIO_C_API int32_t otio_document_resize(otio_document* document, int64_t capacity, otio_error* error);
OTIO_C_API otio_object* otio_document_parse(otio_document* document, int64_t length, const otio_read_limits* limits, otio_error* error);
OTIO_C_API void otio_document_free(otio_document* document);

OTIO_C_API char* otio_write_string(const otio_object* object, int32_t indent, otio_error* error);
typedef int32_t (*otio_write_sink)(void* context, const char* data, int64_t size);

OTIO_C_API int32_t otio_write_stream(const otio_object* object, int32_t indent, otio_write_sink sink, void* context, otio_error* error);
OTIO_C_API char* otio_to_json_string(const otio_object* object, int32_t indent, otio_error* error);
OTIO_C_API void otio_string_free(char* string);

OTIO_C_API char* otio_write_string_downgraded(const otio_object* object, int32_t indent, const char* manifest, otio_error* error);
OTIO_C_API char* otio_schema_version_map(otio_error* error);

OTIO_C_API otio_object* otio_create(const char* schema_name, otio_error* error);
OTIO_C_API otio_object* otio_clone(const otio_object* object, otio_error* error);
OTIO_C_API char* otio_schema_name(const otio_object* object);
OTIO_C_API int32_t otio_schema_version(const otio_object* object);
OTIO_C_API int32_t otio_is_unknown_schema(const otio_object* object);
OTIO_C_API int32_t otio_is_equivalent(const otio_object* left, const otio_object* right);
OTIO_C_API int32_t otio_is_same_object(const otio_object* left, const otio_object* right);

OTIO_C_API char* otio_get_string(const otio_object* object, const char* key, otio_error* error);
OTIO_C_API int32_t otio_set_string(otio_object* object, const char* key, const char* value, otio_error* error);
OTIO_C_API int32_t otio_get_double(const otio_object* object, const char* key, double* value, otio_error* error);
OTIO_C_API int32_t otio_set_double(otio_object* object, const char* key, double value, otio_error* error);
OTIO_C_API int32_t otio_get_int(const otio_object* object, const char* key, int64_t* value, otio_error* error);
OTIO_C_API int32_t otio_set_int(otio_object* object, const char* key, int64_t value, otio_error* error);
OTIO_C_API int32_t otio_get_bool(const otio_object* object, const char* key, int32_t* value, otio_error* error);
OTIO_C_API int32_t otio_set_bool(otio_object* object, const char* key, int32_t value, otio_error* error);
OTIO_C_API int32_t otio_get_time(const otio_object* object, const char* key, otio_rational_time* value, int32_t* present, otio_error* error);
OTIO_C_API int32_t otio_set_time(otio_object* object, const char* key, const otio_rational_time* value, otio_error* error);
OTIO_C_API int32_t otio_get_range(const otio_object* object, const char* key, otio_time_range* value, int32_t* present, otio_error* error);
OTIO_C_API int32_t otio_set_range(otio_object* object, const char* key, const otio_time_range* value, otio_error* error);
OTIO_C_API char* otio_get_dict_json(const otio_object* object, const char* key, otio_error* error);
OTIO_C_API int32_t otio_set_dict_json(otio_object* object, const char* key, const char* json, otio_error* error);

OTIO_C_API otio_object* otio_get_object(const otio_object* object, const char* key, otio_error* error);
OTIO_C_API int32_t otio_set_object(otio_object* object, const char* key, otio_object* value, otio_error* error);

OTIO_C_API int32_t otio_list_count(const otio_object* object, const char* key, int32_t* count, otio_error* error);
OTIO_C_API otio_object* otio_list_get(const otio_object* object, const char* key, int32_t index, otio_error* error);
OTIO_C_API int32_t otio_list_insert(otio_object* object, const char* key, int32_t index, otio_object* child, otio_error* error);
OTIO_C_API int32_t otio_list_remove(otio_object* object, const char* key, int32_t index, otio_error* error);
OTIO_C_API int32_t otio_list_clear(otio_object* object, const char* key, otio_error* error);

OTIO_C_API int32_t otio_media_reference_count(const otio_object* clip, int32_t* count, otio_error* error);
OTIO_C_API char* otio_media_reference_key(const otio_object* clip, int32_t index, otio_error* error);
OTIO_C_API otio_object* otio_media_reference_get(const otio_object* clip, const char* key, otio_error* error);
OTIO_C_API int32_t otio_media_reference_set(otio_object* clip, const char* key, otio_object* reference, otio_error* error);
OTIO_C_API int32_t otio_media_reference_remove(otio_object* clip, const char* key, otio_error* error);

OTIO_C_API int32_t otio_range_of_child_at_index(const otio_object* object, int32_t index, otio_time_range* value, otio_error* error);
OTIO_C_API int32_t otio_find_clips(const otio_object* object, const otio_time_range* search_range, int32_t shallow, otio_object*** handles, int32_t* count, otio_error* error);
OTIO_C_API void otio_handles_free(otio_object** handles);

OTIO_C_API int32_t otio_rt_rescaled_to(otio_rational_time time, double rate, otio_rational_time* result);
OTIO_C_API int32_t otio_rt_add(otio_rational_time left, otio_rational_time right, otio_rational_time* result);
OTIO_C_API int32_t otio_rt_subtract(otio_rational_time left, otio_rational_time right, otio_rational_time* result);
OTIO_C_API char* otio_rt_to_timecode(otio_rational_time time, double rate, int32_t drop_frame, otio_error* error);
OTIO_C_API int32_t otio_rt_from_timecode(const char* timecode, double rate, otio_rational_time* result, otio_error* error);
OTIO_C_API int32_t otio_tr_extended_by(otio_time_range range, otio_time_range other, otio_time_range* result);
OTIO_C_API int32_t otio_tr_intersects(otio_time_range range, otio_time_range other);
OTIO_C_API int32_t otio_rt_equal(otio_rational_time left, otio_rational_time right);
OTIO_C_API int32_t otio_tr_equal(otio_time_range left, otio_time_range right);
OTIO_C_API int32_t otio_tr_contains_range(otio_time_range range, otio_time_range other);
OTIO_C_API int32_t otio_tr_overlaps(otio_time_range range, otio_time_range other);
OTIO_C_API int32_t otio_tr_contains_time(otio_time_range range, otio_rational_time time);
OTIO_C_API int32_t otio_tt_applied_to_time(otio_rational_time offset, double scale, double rate, otio_rational_time time, otio_rational_time* result);

OTIO_C_API otio_object* otio_retain(otio_object* object);
OTIO_C_API void otio_release(otio_object* object);

#ifdef __cplusplus
}
#endif

#endif
