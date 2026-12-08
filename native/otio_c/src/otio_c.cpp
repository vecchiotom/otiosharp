#include "otio_internal.h"
#include "serialization_sink.h"

#if !defined(_WIN32)
#include <fcntl.h>
#include <sys/stat.h>
#include <unistd.h>
#include <cerrno>
#endif

using namespace otio_internal;

#define OTIO_STRINGIFY_VALUE(value) #value
#define OTIO_STRINGIFY(value) OTIO_STRINGIFY_VALUE(value)
#define OTIO_VERSION_TEXT \
    OTIO_STRINGIFY(OPENTIMELINEIO_VERSION_MAJOR) "." OTIO_STRINGIFY(OPENTIMELINEIO_VERSION_MINOR) "." OTIO_STRINGIFY(OPENTIMELINEIO_VERSION_PATCH)

namespace {

bool append_bounded(std::string& content, const char* data, size_t size, otio_error* error)
{
    content.append(data, size);
    if (content.size() > static_cast<size_t>(OTIO_MAX_FILE_BYTES))
    {
        set_error(error, OTIO_ERR_TOO_LARGE, "file exceeds the maximum document size");
        return false;
    }
    return true;
}

#if defined(_WIN32)

bool read_bounded_file(const char* utf8_path, std::string& content, otio_error* error)
{
    const std::filesystem::path path = std::filesystem::u8path(utf8_path);
    std::error_code status_error;
    const auto status = std::filesystem::status(path, status_error);
    if (status_error || status.type() == std::filesystem::file_type::not_found)
    {
        set_core_error(error, otio::ErrorStatus(otio::ErrorStatus::FILE_OPEN_FAILED, utf8_path));
        return false;
    }
    if (status.type() != std::filesystem::file_type::regular)
    {
        set_error(error, OTIO_ERR_NOT_REGULAR_FILE, "path is not a regular file");
        return false;
    }
    std::ifstream input(path, std::ios::binary);
    if (!input)
    {
        set_core_error(error, otio::ErrorStatus(otio::ErrorStatus::FILE_OPEN_FAILED, utf8_path));
        return false;
    }
    char buffer[65536];
    while (input.read(buffer, sizeof(buffer)) || input.gcount() > 0)
    {
        if (!append_bounded(content, buffer, static_cast<size_t>(input.gcount()), error))
            return false;
    }
    return true;
}

#else

bool read_bounded_file(const char* utf8_path, std::string& content, otio_error* error)
{
    const int descriptor = ::open(utf8_path, O_RDONLY | O_NONBLOCK | O_CLOEXEC);
    if (descriptor < 0)
    {
        set_core_error(error, otio::ErrorStatus(otio::ErrorStatus::FILE_OPEN_FAILED, utf8_path));
        return false;
    }
    struct stat information;
    if (::fstat(descriptor, &information) != 0 || !S_ISREG(information.st_mode))
    {
        ::close(descriptor);
        set_error(error, OTIO_ERR_NOT_REGULAR_FILE, "path is not a regular file");
        return false;
    }
    struct descriptor_guard
    {
        int value;
        ~descriptor_guard() { ::close(value); }
    } guard{descriptor};
    char buffer[65536];
    for (;;)
    {
        const ssize_t count = ::read(descriptor, buffer, sizeof(buffer));
        if (count < 0 && errno == EINTR)
            continue;
        if (count <= 0)
            break;
        if (!append_bounded(content, buffer, static_cast<size_t>(count), error))
            return false;
    }
    return true;
}

#endif

otio_object* read_file_with(const char* utf8_path, const otio_read_limits& limits, otio_error* error)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    clear_error(error);
    if (!utf8_path)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "path is null");
        return nullptr;
    }
    if (!valid_read_limits(limits))
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "read limits are out of range");
        return nullptr;
    }
    try
    {
        std::string content;
        if (!read_bounded_file(utf8_path, content, error))
            return nullptr;
        if (!within_read_limits(content.data(), content.size(), limits, error))
            return nullptr;
        otio::ErrorStatus status;
        auto* core = otio::SerializableObject::from_json_string(content, &status);
        return finish_read(core, status, error);
    }
    catch (...)
    {
        set_current_exception(error);
        return nullptr;
    }
}

otio_object* read_string_with(const char* utf8_json, const otio_read_limits& limits, otio_error* error)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    clear_error(error);
    if (!utf8_json)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "json is null");
        return nullptr;
    }
    if (!valid_read_limits(limits))
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "read limits are out of range");
        return nullptr;
    }
    try
    {
        if (!within_read_limits(utf8_json, std::strlen(utf8_json), limits, error))
            return nullptr;
        otio::ErrorStatus status;
        auto* core = otio::SerializableObject::from_json_string(utf8_json, &status);
        return finish_read(core, status, error);
    }
    catch (...)
    {
        set_current_exception(error);
        return nullptr;
    }
}

}

struct otio_document
{
    std::string content;
};

namespace {

otio_document* document_alloc(int64_t capacity, otio_error* error)
{
    clear_error(error);
    if (capacity < 0)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "capacity is negative");
        return nullptr;
    }
    try
    {
        std::unique_ptr<otio_document> document(new otio_document);
        document->content.resize(static_cast<size_t>(capacity));
        return document.release();
    }
    catch (...)
    {
        set_current_exception(error);
        return nullptr;
    }
}

int32_t document_resize(otio_document* document, int64_t capacity, otio_error* error)
{
    clear_error(error);
    if (!document)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "document is null");
        return 0;
    }
    if (capacity < 0)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "capacity is negative");
        return 0;
    }
    try
    {
        document->content.resize(static_cast<size_t>(capacity));
        return 1;
    }
    catch (...)
    {
        set_current_exception(error);
        return 0;
    }
}

}

extern "C" {

const char* otio_version(void)
{
    return OTIO_VERSION_TEXT;
}

int32_t otio_abi_version(void)
{
    return OTIO_C_ABI_VERSION;
}

otio_object* otio_read_file(const char* utf8_path, otio_error* error)
{
    return read_file_with(utf8_path, default_read_limits(), error);
}

otio_object* otio_read_string(const char* utf8_json, otio_error* error)
{
    return read_string_with(utf8_json, default_read_limits(), error);
}

otio_object* otio_read_file_limited(const char* utf8_path, const otio_read_limits* limits, otio_error* error)
{
    return read_file_with(utf8_path, limits ? *limits : default_read_limits(), error);
}

otio_object* otio_read_string_limited(const char* utf8_json, const otio_read_limits* limits, otio_error* error)
{
    return read_string_with(utf8_json, limits ? *limits : default_read_limits(), error);
}

otio_document* otio_document_alloc(int64_t capacity, otio_error* error)
{
    return document_alloc(capacity, error);
}

unsigned char* otio_document_data(otio_document* document)
{
    if (!document)
        return nullptr;
    return reinterpret_cast<unsigned char*>(document->content.data());
}

int64_t otio_document_capacity(const otio_document* document)
{
    if (!document)
        return -1;
    return static_cast<int64_t>(document->content.size());
}

int32_t otio_document_resize(otio_document* document, int64_t capacity, otio_error* error)
{
    return document_resize(document, capacity, error);
}

otio_object* otio_document_parse(otio_document* document, int64_t length, const otio_read_limits* limits, otio_error* error)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    clear_error(error);
    if (!document)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "document is null");
        return nullptr;
    }
    std::unique_ptr<otio_document> owned(document);
    const otio_read_limits effective = limits ? *limits : default_read_limits();
    if (!valid_read_limits(effective))
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "read limits are out of range");
        return nullptr;
    }
    if (length < 0 || length > static_cast<int64_t>(owned->content.size()))
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "length is out of range");
        return nullptr;
    }
    try
    {
        owned->content.resize(static_cast<size_t>(length));
        const size_t scan_length = std::strlen(owned->content.c_str());
        if (!within_read_limits(owned->content.data(), scan_length, effective, error))
            return nullptr;
        otio::ErrorStatus status;
        auto* core = otio::SerializableObject::from_json_string(owned->content, &status);
        return finish_read(core, status, error);
    }
    catch (...)
    {
        set_current_exception(error);
        return nullptr;
    }
}

void otio_document_free(otio_document* document)
{
    delete document;
}

char* otio_write_string(const otio_object* object, int32_t indent, otio_error* error)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    clear_error(error);
    if (!object)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "object is null");
        return nullptr;
    }
    try
    {
        if (!tree_within_limits(object->core.value, error))
            return nullptr;
        otio::ErrorStatus status;
        std::string json = object->core.value->to_json_string(&status, nullptr, clamp_indent(indent));
        if (status.outcome != otio::ErrorStatus::OK)
        {
            set_core_error(error, status);
            return nullptr;
        }
        return duplicate_string(json);
    }
    catch (...)
    {
        set_current_exception(error);
        return nullptr;
    }
}

namespace
{
struct SinkAdapter
{
    otio_write_sink sink;
    void* context;
};

bool forward_to_sink(void* adapter, const char* data, std::size_t size)
{
    const auto* target = static_cast<const SinkAdapter*>(adapter);
    return target->sink(target->context, data, static_cast<int64_t>(size)) == 0;
}
}

int32_t otio_write_stream(const otio_object* object, int32_t indent, otio_write_sink sink, void* context, otio_error* error)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    clear_error(error);
    if (!object || !sink)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, !object ? "object is null" : "sink is null");
        return 0;
    }
    try
    {
        if (!tree_within_limits(object->core.value, error))
            return 0;
        otio::ErrorStatus status;
        SinkAdapter adapter{sink, context};
        switch (otio::serialize_json_to_sink(std::any(otio::SerializableObject::Retainer<>(object->core.value)), nullptr, &status, clamp_indent(indent), forward_to_sink, &adapter))
        {
        case otio::json_sink_outcome::completed:
            return 1;
        case otio::json_sink_outcome::sink_refused:
            set_error(error, OTIO_ERR_UNKNOWN, "the output sink stopped the write");
            return 0;
        default:
            set_core_error(error, status);
            return 0;
        }
    }
    catch (...)
    {
        set_current_exception(error);
        return 0;
    }
}

char* otio_to_json_string(const otio_object* object, int32_t indent, otio_error* error)
{
    return otio_write_string(object, indent, error);
}

void otio_string_free(char* string)
{
    std::free(string);
}

otio_object* otio_retain(otio_object* object)
{
    if (!object)
        return nullptr;
    object->references.fetch_add(1, std::memory_order_relaxed);
    return object;
}

void otio_release(otio_object* object)
{
    if (!object)
        return;
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    if (object->references.fetch_sub(1, std::memory_order_acq_rel) == 1)
        delete object;
}

}
