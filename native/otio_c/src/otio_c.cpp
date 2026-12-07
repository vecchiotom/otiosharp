#include "otio_c.h"

#include <atomic>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <exception>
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

namespace {

void set_error(otio_error* error, int32_t code, const char* message)
{
    if (!error)
        return;
    error->code = code;
    std::snprintf(error->message, sizeof(error->message), "%s", message ? message : "");
}

void clear_error(otio_error* error)
{
    set_error(error, OTIO_OK, "");
}

void set_core_error(otio_error* error, const otio::ErrorStatus& status)
{
    set_error(error, OTIO_ERR_CORE_BASE + static_cast<int32_t>(status.outcome), status.full_description.c_str());
}

void set_current_exception(otio_error* error)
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

otio_object* retained_handle(otio::SerializableObject* core)
{
    return new otio_object(core);
}

char* duplicate_string(const std::string& text)
{
    char* copy = static_cast<char*>(std::malloc(text.size() + 1));
    if (!copy)
        throw std::bad_alloc();
    std::memcpy(copy, text.c_str(), text.size() + 1);
    return copy;
}

otio_object* finish_read(otio::SerializableObject* core, const otio::ErrorStatus& status, otio_error* error)
{
    if (!core || status.outcome != otio::ErrorStatus::OK)
    {
        set_core_error(error, status);
        return nullptr;
    }
    return retained_handle(core);
}

}

extern "C" {

const char* otio_version(void)
{
    return "0.18.1";
}

int32_t otio_abi_version(void)
{
    return OTIO_C_ABI_VERSION;
}

otio_object* otio_read_file(const char* utf8_path, otio_error* error)
{
    clear_error(error);
    if (!utf8_path)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "path is null");
        return nullptr;
    }
    try
    {
        otio::ErrorStatus status;
        auto* core = otio::SerializableObject::from_json_file(utf8_path, &status);
        return finish_read(core, status, error);
    }
    catch (...)
    {
        set_current_exception(error);
        return nullptr;
    }
}

otio_object* otio_read_string(const char* utf8_json, otio_error* error)
{
    clear_error(error);
    if (!utf8_json)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "json is null");
        return nullptr;
    }
    try
    {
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

char* otio_write_string(const otio_object* object, int32_t indent, otio_error* error)
{
    clear_error(error);
    if (!object)
    {
        set_error(error, OTIO_ERR_INVALID_ARGUMENT, "object is null");
        return nullptr;
    }
    try
    {
        otio::ErrorStatus status;
        std::string json = object->core.value->to_json_string(&status, nullptr, indent);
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
    if (object->references.fetch_sub(1, std::memory_order_acq_rel) == 1)
        delete object;
}

}
