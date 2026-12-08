#pragma once

#include "opentimelineio/serialization.h"

#include <any>
#include <cstddef>

namespace opentimelineio { namespace OPENTIMELINEIO_VERSION {

using json_sink = bool (*)(void* context, const char* data, std::size_t size);

enum class json_sink_outcome
{
    completed,
    sink_refused,
    core_error
};

json_sink_outcome serialize_json_to_sink(
    const std::any&           value,
    const schema_version_map* schema_version_targets,
    ErrorStatus*              error_status,
    int                       indent,
    json_sink                 sink,
    void*                     context);

}} // namespace opentimelineio::OPENTIMELINEIO_VERSION
