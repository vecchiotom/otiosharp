#ifndef OTIO_INTERNAL_H
#define OTIO_INTERNAL_H

#include "otio_c.h"

#include <atomic>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <exception>
#include <filesystem>
#include <fstream>
#include <mutex>
#include <new>
#include <string>

#include "opentimelineio/errorStatus.h"
#include "opentimelineio/serializableObject.h"
#include "opentimelineio/version.h"

namespace otio = opentimelineio::OPENTIMELINEIO_VERSION;

struct otio_object
{
    explicit otio_object(otio::SerializableObject* object)
        : core(object)
        , references(1)
    {}

    otio::SerializableObject::Retainer<otio::SerializableObject> core;
    std::atomic<int> references;
};

namespace otio_internal {

inline void set_error(otio_error* error, int32_t code, const char* message)
{
    if (!error)
        return;
    error->code = code;
    const char* text = message ? message : "";
    size_t length = std::strlen(text);
    size_t limit = sizeof(error->message) - 1;
    if (length > limit)
    {
        length = limit;
        while (length > 0 && (static_cast<unsigned char>(text[length]) & 0xC0) == 0x80)
            --length;
    }
    std::memcpy(error->message, text, length);
    error->message[length] = '\0';
}

inline int32_t clamp_indent(int32_t indent)
{
    return indent < 0 ? 0 : (indent > OTIO_MAX_INDENT ? OTIO_MAX_INDENT : indent);
}

inline void clear_error(otio_error* error)
{
    set_error(error, OTIO_OK, "");
}

inline void set_core_error(otio_error* error, const otio::ErrorStatus& status)
{
    set_error(error, OTIO_ERR_CORE_BASE + static_cast<int32_t>(status.outcome), status.full_description.c_str());
}

inline void set_current_exception(otio_error* error)
{
    try
    {
        throw;
    }
    catch (const std::bad_alloc&)
    {
        set_error(error, OTIO_ERR_OUT_OF_MEMORY, "out of memory");
    }
    catch (const std::exception& e)
    {
        set_error(error, OTIO_ERR_UNKNOWN, e.what());
    }
    catch (...)
    {
        set_error(error, OTIO_ERR_UNKNOWN, "unknown native exception");
    }
}

inline otio_object* retained_handle(otio::SerializableObject* core)
{
    return new otio_object(core);
}

inline char* duplicate_string(const std::string& text)
{
    char* copy = static_cast<char*>(std::malloc(text.size() + 1));
    if (!copy)
        throw std::bad_alloc();
    std::memcpy(copy, text.c_str(), text.size() + 1);
    return copy;
}

inline otio_object* finish_read(otio::SerializableObject* core, const otio::ErrorStatus& status, otio_error* error)
{
    if (!core || status.outcome != otio::ErrorStatus::OK)
    {
        set_core_error(error, status);
        return nullptr;
    }
    return retained_handle(core);
}


inline std::recursive_mutex& shim_mutex()
{
    static std::recursive_mutex mutex;
    return mutex;
}

int32_t object_tree_status(otio::SerializableObject* root);

inline bool tree_within_limits(otio::SerializableObject* root, otio_error* error)
{
    const int32_t status = object_tree_status(root);
    if (status == OTIO_OK)
        return true;
    set_error(error, status, status == OTIO_ERR_TOO_DEEP ? "object tree is nested too deeply" : "object tree is too large");
    return false;
}

inline otio_read_limits default_read_limits()
{
    otio_read_limits limits;
    limits.max_objects = OTIO_DEFAULT_MAX_OBJECTS;
    limits.max_values = OTIO_DEFAULT_MAX_VALUES;
    limits.max_work = OTIO_DEFAULT_MAX_WORK;
    limits.max_object_depth = OTIO_DEFAULT_MAX_OBJECT_DEPTH;
    limits.reserved = 0;
    return limits;
}

inline bool valid_read_limits(const otio_read_limits& limits)
{
    return limits.max_objects > 0 && limits.max_values > 0 && limits.max_work > 0 && limits.max_object_depth > 0
        && limits.max_object_depth <= OTIO_MAX_OBJECT_DEPTH && limits.reserved == 0;
}

inline int hex_digit_value(unsigned char digit)
{
    if (digit >= '0' && digit <= '9')
        return digit - '0';
    if (digit >= 'a' && digit <= 'f')
        return digit - 'a' + 10;
    if (digit >= 'A' && digit <= 'F')
        return digit - 'A' + 10;
    return 0;
}

inline char decoded_simple_escape(unsigned char letter)
{
    switch (letter)
    {
    case 'b': return '\b';
    case 'f': return '\f';
    case 'n': return '\n';
    case 'r': return '\r';
    case 't': return '\t';
    case '"': case '\\': case '/': return static_cast<char>(letter);
    default: return 0x7f;
    }
}

inline bool is_value_schema(const char* text, int size)
{
    static const char* const names[] = {"RationalTime", "TimeRange", "TimeTransform", "Color", "V2d", "Box2d"};
    int name_length = 0;
    while (name_length < size && text[name_length] != '.')
        ++name_length;
    for (const char* name : names)
    {
        if (std::strlen(name) == static_cast<size_t>(name_length) && std::memcmp(text, name, name_length) == 0)
            return true;
    }
    return false;
}

inline int32_t scan_read_limits(const char* text, size_t length, const otio_read_limits& limits)
{
    constexpr int words = OTIO_MAX_JSON_DEPTH / 64;
    constexpr int schema_key_length = 11;
    constexpr int key_capacity = 16;
    static const char schema_key[] = "OTIO_SCHEMA";
    static const char reference_key[] = "OTIO_REF_ID";
    uint64_t object_flags[words] = {};
    uint64_t dictionary_flags[words] = {};
    char key[key_capacity] = {};
    int key_size = 0;
    int depth = 0;
    int object_depth = 0;
    int64_t objects = 0;
    int64_t values = 0;
    int64_t work = 0;
    int escape = 0;
    unsigned code = 0;
    bool in_string = false;
    bool in_scalar = false;
    bool expect_key = false;
    bool string_is_key = false;
    bool string_is_schema = false;
    bool pending_object = false;
    int64_t string_bytes = 0;

    auto count_value = [&]() -> int32_t {
        ++values;
        work += depth + 1;
        if (values > limits.max_values)
            return OTIO_ERR_TOO_MANY_VALUES;
        if (work > limits.max_work)
            return OTIO_ERR_TOO_MUCH_WORK;
        return OTIO_OK;
    };

    auto settle_pending = [&]() -> int32_t {
        if (!pending_object)
            return OTIO_OK;
        pending_object = false;
        return ++objects > limits.max_objects ? OTIO_ERR_TOO_MANY_OBJECTS : OTIO_OK;
    };

    for (size_t index = 0; index < length; ++index)
    {
        const unsigned char current = static_cast<unsigned char>(text[index]);
        if (in_string)
        {
            ++string_bytes;
            char decoded = 0;
            if (escape == -1)
            {
                escape = 0;
                if (current == 'u')
                {
                    escape = 4;
                    code = 0;
                    continue;
                }
                decoded = decoded_simple_escape(current);
            }
            else if (escape > 0)
            {
                code = code * 16 + static_cast<unsigned>(hex_digit_value(current));
                if (--escape > 0)
                    continue;
                decoded = code != 0 && code < 0x80 ? static_cast<char>(code) : static_cast<char>(0x7f);
            }
            else if (current == '\\')
            {
                escape = -1;
                continue;
            }
            else if (current == '"')
            {
                in_string = false;
                work += static_cast<int64_t>(depth) * (string_bytes / 64);
                if (work > limits.max_work)
                    return OTIO_ERR_TOO_MUCH_WORK;
                if (string_is_schema)
                {
                    string_is_schema = false;
                    pending_object = false;
                    if (!is_value_schema(key, key_size) && ++objects > limits.max_objects)
                        return OTIO_ERR_TOO_MANY_OBJECTS;
                    continue;
                }
                if (!string_is_key)
                    continue;
                string_is_key = false;
                expect_key = false;
                if (key_size == schema_key_length && std::memcmp(key, reference_key, schema_key_length) == 0)
                    return OTIO_ERR_OBJECT_REFERENCE;
                if (key_size == schema_key_length && std::memcmp(key, schema_key, schema_key_length) == 0 && depth > 0)
                {
                    const int level = depth - 1;
                    const uint64_t bit = uint64_t{1} << (level % 64);
                    if ((object_flags[level / 64] & bit) == 0)
                    {
                        object_flags[level / 64] |= bit;
                        pending_object = true;
                        if (++object_depth > limits.max_object_depth)
                            return OTIO_ERR_OBJECTS_TOO_DEEP;
                    }
                }
                continue;
            }
            else
                decoded = current < 0x80 ? static_cast<char>(current) : static_cast<char>(0x7f);

            if ((string_is_key || string_is_schema) && key_size < key_capacity)
                key[key_size++] = decoded;
            continue;
        }

        int32_t status = OTIO_OK;
        switch (current)
        {
        case ' ': case '\t': case '\n': case '\r':
        case ':':
            in_scalar = false;
            if (current == ':')
                expect_key = false;
            break;
        case '"':
            in_scalar = false;
            in_string = true;
            string_is_key = expect_key;
            string_is_schema = !string_is_key && pending_object;
            key_size = 0;
            string_bytes = 0;
            if (!string_is_key)
                status = count_value();
            break;
        case '{': case '[':
        {
            in_scalar = false;
            status = settle_pending();
            if (status != OTIO_OK)
                return status;
            status = count_value();
            if (status != OTIO_OK)
                return status;
            if (++depth > OTIO_MAX_JSON_DEPTH)
                return OTIO_ERR_TOO_DEEP;
            const int level = depth - 1;
            const uint64_t bit = uint64_t{1} << (level % 64);
            object_flags[level / 64] &= ~bit;
            if (current == '{')
                dictionary_flags[level / 64] |= bit;
            else
                dictionary_flags[level / 64] &= ~bit;
            expect_key = current == '{';
            break;
        }
        case '}': case ']':
            in_scalar = false;
            status = settle_pending();
            if (status != OTIO_OK)
                return status;
            if (depth > 0)
            {
                const int level = depth - 1;
                const uint64_t bit = uint64_t{1} << (level % 64);
                if ((object_flags[level / 64] & bit) != 0)
                    --object_depth;
                --depth;
            }
            expect_key = false;
            break;
        case ',':
        {
            in_scalar = false;
            expect_key = false;
            status = settle_pending();
            if (status != OTIO_OK)
                return status;
            if (depth > 0)
            {
                const int level = depth - 1;
                expect_key = (dictionary_flags[level / 64] & (uint64_t{1} << (level % 64))) != 0;
            }
            break;
        }
        default:
            if (!in_scalar)
            {
                in_scalar = true;
                status = settle_pending();
                if (status != OTIO_OK)
                    return status;
                status = count_value();
            }
            break;
        }
        if (status != OTIO_OK)
            return status;
    }
    return settle_pending();
}

inline const char* read_limit_message(int32_t code)
{
    switch (code)
    {
    case OTIO_ERR_TOO_DEEP: return "json nesting is too deep";
    case OTIO_ERR_TOO_MANY_OBJECTS: return "document holds too many OTIO objects";
    case OTIO_ERR_OBJECTS_TOO_DEEP: return "OTIO objects are nested too deeply";
    case OTIO_ERR_TOO_MANY_VALUES: return "document holds too many json values";
    case OTIO_ERR_OBJECT_REFERENCE: return "object references (OTIO_REF_ID) are not supported";
    case OTIO_ERR_TOO_MUCH_WORK: return "document is too costly to parse";
    default: return "document exceeds a read limit";
    }
}

inline bool within_read_limits(const char* text, size_t length, const otio_read_limits& limits, otio_error* error)
{
    const int32_t status = scan_read_limits(text, length, limits);
    if (status == OTIO_OK)
        return true;
    set_error(error, status, read_limit_message(status));
    return false;
}

template <typename Result, typename Function>
Result guarded(otio_error* error, Result failure, Function function)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    clear_error(error);
    try
    {
        return function();
    }
    catch (...)
    {
        set_current_exception(error);
        return failure;
    }
}

}

#endif
