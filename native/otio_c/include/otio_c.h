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

#define OTIO_C_ABI_VERSION 1
#define OTIO_ERROR_MESSAGE_CAPACITY 512

typedef enum otio_error_code {
    OTIO_OK = 0,
    OTIO_ERR_INVALID_ARGUMENT = 1,
    OTIO_ERR_OUT_OF_MEMORY = 2,
    OTIO_ERR_UNKNOWN = 3,
    OTIO_ERR_CORE_BASE = 1000
} otio_error_code;

typedef struct otio_error {
    int32_t code;
    char message[OTIO_ERROR_MESSAGE_CAPACITY];
} otio_error;

typedef struct otio_object otio_object;

OTIO_C_API const char* otio_version(void);
OTIO_C_API int32_t otio_abi_version(void);

OTIO_C_API otio_object* otio_read_file(const char* utf8_path, otio_error* error);
OTIO_C_API otio_object* otio_read_string(const char* utf8_json, otio_error* error);

OTIO_C_API char* otio_write_string(const otio_object* object, int32_t indent, otio_error* error);
OTIO_C_API char* otio_to_json_string(const otio_object* object, int32_t indent, otio_error* error);
OTIO_C_API void otio_string_free(char* string);

OTIO_C_API otio_object* otio_retain(otio_object* object);
OTIO_C_API void otio_release(otio_object* object);

#ifdef __cplusplus
}
#endif

#endif
