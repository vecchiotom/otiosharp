#ifndef OTIO_INTERNAL_H
#define OTIO_INTERNAL_H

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

namespace otio_internal {

inline void set_error(otio_error* error, int32_t code, const char* message)
{
    if (!error)
        return;
    error->code = code;
    std::snprintf(error->message, sizeof(error->message), "%s", message ? message : "");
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


template <typename Result, typename Function>
Result guarded(otio_error* error, Result failure, Function function)
{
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
