#include "otio_internal.h"

#include <map>
#include <optional>
#include <sstream>
#include <unordered_set>
#include <vector>

#include "opentime/rationalTime.h"
#include "opentime/timeRange.h"
#include "opentime/timeTransform.h"
#include "opentimelineio/clip.h"
#include "opentimelineio/composition.h"
#include "opentimelineio/deserialization.h"
#include "opentimelineio/effect.h"
#include "opentimelineio/externalReference.h"
#include "opentimelineio/stack.h"
#include "opentimelineio/missingReference.h"
#include "opentimelineio/gap.h"
#include "opentimelineio/freezeFrame.h"
#include "opentimelineio/generatorReference.h"
#include "opentimelineio/imageSequenceReference.h"
#include "opentimelineio/item.h"
#include "opentimelineio/linearTimeWarp.h"
#include "opentimelineio/marker.h"
#include "opentimelineio/mediaReference.h"
#include "opentimelineio/serializableCollection.h"
#include "opentimelineio/serialization.h"
#include "opentimelineio/timeEffect.h"
#include "opentimelineio/timeline.h"
#include "opentimelineio/track.h"
#include "opentimelineio/transition.h"
#include "opentimelineio/typeRegistry.h"
#include "opentimelineio/unknownSchema.h"

using namespace otio_internal;
namespace opentime_ns = opentime::OPENTIME_VERSION;

namespace {

using SO = otio::SerializableObject;

template <typename T>
T* as(const otio_object* object)
{
    return dynamic_cast<T*>(object->core.value);
}

otio_rational_time to_c(opentime_ns::RationalTime time)
{
    return {time.value(), time.rate()};
}

opentime_ns::RationalTime to_cpp(const otio_rational_time& time)
{
    return opentime_ns::RationalTime(time.value, time.rate);
}

otio_time_range to_c(opentime_ns::TimeRange range)
{
    return {to_c(range.start_time()), to_c(range.duration())};
}

opentime_ns::TimeRange to_cpp(const otio_time_range& range)
{
    return opentime_ns::TimeRange(to_cpp(range.start_time), to_cpp(range.duration));
}

int32_t unsupported(otio_error* error, const char* key)
{
    std::string message = std::string("unsupported key for this object: ") + (key ? key : "(null)");
    set_error(error, OTIO_ERR_UNSUPPORTED_KEY, message.c_str());
    return OTIO_ERR_UNSUPPORTED_KEY;
}

int32_t invalid(otio_error* error, const char* message)
{
    set_error(error, OTIO_ERR_INVALID_ARGUMENT, message);
    return OTIO_ERR_INVALID_ARGUMENT;
}

int32_t core_status(otio_error* error, const otio::ErrorStatus& status)
{
    if (status.outcome == otio::ErrorStatus::OK)
        return OTIO_OK;
    set_core_error(error, status);
    return error ? error->code : OTIO_ERR_CORE_BASE + static_cast<int32_t>(status.outcome);
}

bool is(const char* key, const char* expected)
{
    return key && std::strcmp(key, expected) == 0;
}

otio_object* handle_for(SO* object)
{
    return object ? new otio_object(object) : nullptr;
}

std::string any_to_json(const std::any& value, otio::ErrorStatus* status, const otio::schema_version_map* targets = nullptr, int indent = 4)
{
    return otio::serialize_json_to_string(value, targets, status, indent);
}

otio::AnyDictionary* dictionary_of(otio_object* object, const char* key)
{
    if (is(key, "metadata"))
    {
        if (auto* target = as<otio::SerializableObjectWithMetadata>(object))
            return &target->metadata();
    }
    else if (is(key, "parameters"))
    {
        if (auto* target = as<otio::GeneratorReference>(object))
            return &target->parameters();
    }
    return nullptr;
}

bool subtree_contains(SO* root, const SO* target)
{
    std::vector<SO*> pending{root};
    std::unordered_set<const SO*> seen;
    while (!pending.empty())
    {
        SO* current = pending.back();
        pending.pop_back();
        if (current == target)
            return true;
        if (!seen.insert(current).second)
            continue;
        if (auto* composition = dynamic_cast<otio::Composition*>(current))
        {
            for (auto& child : composition->children())
                pending.push_back(child.value);
        }
        else if (auto* collection = dynamic_cast<otio::SerializableCollection*>(current))
        {
            for (auto& child : collection->children())
                pending.push_back(child.value);
        }
        else if (auto* timeline = dynamic_cast<otio::Timeline*>(current))
        {
            if (timeline->tracks())
                pending.push_back(timeline->tracks());
        }
    }
    return false;
}

bool would_create_cycle(SO* container, SO* child)
{
    if (container == child)
        return true;
    for (auto* ancestor = dynamic_cast<otio::Composable*>(container) ? dynamic_cast<otio::Composable*>(container)->parent() : nullptr;
         ancestor;
         ancestor = ancestor->parent())
    {
        if (ancestor == child)
            return true;
    }
    return subtree_contains(child, container);
}

}

int32_t otio_internal::object_tree_status(otio::SerializableObject* root, int64_t budget)
{
    int64_t visits = 0;
    std::vector<std::pair<SO*, int>> pending{{root, 1}};
    while (!pending.empty())
    {
        auto [current, level] = pending.back();
        pending.pop_back();
        if (level > OTIO_MAX_OBJECT_DEPTH)
            return OTIO_ERR_TOO_DEEP;
        if (++visits > budget)
            return OTIO_ERR_TOO_MANY_OBJECTS;
        auto push = [&](SO* child) {
            if (child)
                pending.emplace_back(child, level + 1);
        };
        if (auto* composition = dynamic_cast<otio::Composition*>(current))
        {
            for (auto& child : composition->children())
                push(child.value);
        }
        else if (auto* collection = dynamic_cast<otio::SerializableCollection*>(current))
        {
            for (auto& child : collection->children())
                push(child.value);
        }
        else if (auto* timeline = dynamic_cast<otio::Timeline*>(current))
            push(timeline->tracks());
        if (auto* item = dynamic_cast<otio::Item*>(current))
        {
            for (auto& effect : item->effects())
                push(effect.value);
            for (auto& marker : item->markers())
                push(marker.value);
        }
        if (auto* clip = dynamic_cast<otio::Clip*>(current))
        {
            for (auto& reference : clip->media_references())
                push(reference.second);
        }
    }
    return OTIO_OK;
}

namespace {

std::vector<SO*> child_pointers(otio::SerializableCollection* collection)
{
    std::vector<SO*> result;
    for (auto& child : collection->children())
        result.push_back(child.value);
    return result;
}

}

extern "C" {

char* otio_write_string_downgraded(const otio_object* object, int32_t indent, const char* manifest, otio_error* error)
{
    return guarded<char*>(error, nullptr, [&]() -> char* {
        if (!object || !manifest)
        {
            invalid(error, "object or manifest is null");
            return nullptr;
        }
        otio::schema_version_map registered;
        otio::TypeRegistry::instance().type_version_map(registered);
        otio::schema_version_map targets;
        std::stringstream stream(manifest);
        std::string entry;
        while (std::getline(stream, entry, ';'))
        {
            auto split = entry.find('=');
            if (split == std::string::npos)
            {
                invalid(error, "manifest entries must look like Name=version");
                return nullptr;
            }
            const std::string name = entry.substr(0, split);
            try
            {
                const int version = std::stoi(entry.substr(split + 1));
                if (registered.find(name) != registered.end())
                    targets[name] = version;
            }
            catch (const std::logic_error&)
            {
                invalid(error, "manifest versions must be integers");
                return nullptr;
            }
        }
        if (!tree_within_limits(object->core.value, error))
            return nullptr;
        otio::ErrorStatus status;
        std::string json = object->core.value->to_json_string(&status, &targets, clamp_indent(indent));
        if (core_status(error, status) != OTIO_OK)
            return nullptr;
        return duplicate_string(json);
    });
}

char* otio_schema_version_map(otio_error* error)
{
    return guarded<char*>(error, nullptr, [&]() -> char* {
        otio::schema_version_map versions;
        otio::TypeRegistry::instance().type_version_map(versions);
        std::string text;
        for (auto& entry : versions)
        {
            if (!text.empty())
                text += ";";
            text += entry.first + "=" + std::to_string(entry.second);
        }
        return duplicate_string(text);
    });
}

otio_object* otio_create(const char* schema_name, otio_error* error)
{
    return guarded<otio_object*>(error, nullptr, [&]() -> otio_object* {
        if (!schema_name)
        {
            invalid(error, "schema name is null");
            return nullptr;
        }
        std::string name(schema_name);
        SO* created = nullptr;
        if (name == "Timeline") created = new otio::Timeline();
        else if (name == "Stack") created = new otio::Stack();
        else if (name == "Track") created = new otio::Track();
        else if (name == "Clip") created = new otio::Clip();
        else if (name == "Gap") created = new otio::Gap();
        else if (name == "Transition") created = new otio::Transition();
        else if (name == "Marker") created = new otio::Marker();
        else if (name == "Effect") created = new otio::Effect();
        else if (name == "LinearTimeWarp") created = new otio::LinearTimeWarp();
        else if (name == "FreezeFrame") created = new otio::FreezeFrame();
        else if (name == "ExternalReference") created = new otio::ExternalReference();
        else if (name == "MissingReference") created = new otio::MissingReference();
        else if (name == "GeneratorReference") created = new otio::GeneratorReference();
        else if (name == "ImageSequenceReference") created = new otio::ImageSequenceReference();
        else if (name == "SerializableCollection") created = new otio::SerializableCollection();
        if (!created)
        {
            set_error(error, OTIO_ERR_INVALID_ARGUMENT, "schema cannot be created");
            return nullptr;
        }
        return handle_for(created);
    });
}

otio_object* otio_clone(const otio_object* object, otio_error* error)
{
    return guarded<otio_object*>(error, nullptr, [&]() -> otio_object* {
        if (!object)
        {
            invalid(error, "object is null");
            return nullptr;
        }
        if (!tree_within_limits(object->core.value, error))
            return nullptr;
        otio::ErrorStatus status;
        SO* copy = object->core.value->clone(&status);
        if (!copy || core_status(error, status) != OTIO_OK)
            return nullptr;
        return handle_for(copy);
    });
}

char* otio_schema_name(const otio_object* object)
{
    return guarded<char*>(nullptr, nullptr, [&]() -> char* {
        return object ? duplicate_string(object->core.value->schema_name()) : nullptr;
    });
}

int32_t otio_schema_version(const otio_object* object)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    return object ? object->core.value->schema_version() : 0;
}

int32_t otio_is_unknown_schema(const otio_object* object)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    return object && object->core.value->is_unknown_schema() ? 1 : 0;
}

int32_t otio_is_equivalent(const otio_object* left, const otio_object* right)
{
    std::lock_guard<std::recursive_mutex> lock(shim_mutex());
    if (!left || !right)
        return 0;
    try
    {
        if (object_tree_status(left->core.value, OTIO_MAX_COMPARE_VISITS) != OTIO_OK || object_tree_status(right->core.value, OTIO_MAX_COMPARE_VISITS) != OTIO_OK)
            return 0;
        return left->core.value->is_equivalent_to(*right->core.value) ? 1 : 0;
    }
    catch (...)
    {
        return 0;
    }
}

int32_t otio_is_same_object(const otio_object* left, const otio_object* right)
{
    return left && right && left->core.value == right->core.value ? 1 : 0;
}

char* otio_get_string(const otio_object* object, const char* key, otio_error* error)
{
    return guarded<char*>(error, nullptr, [&]() -> char* {
        if (!object || !key)
        {
            invalid(error, "object or key is null");
            return nullptr;
        }
        std::string value;
        if (is(key, "name") && as<otio::SerializableObjectWithMetadata>(object))
            value = as<otio::SerializableObjectWithMetadata>(object)->name();
        else if (is(key, "effect_name") && as<otio::Effect>(object))
            value = as<otio::Effect>(object)->effect_name();
        else if (is(key, "target_url") && as<otio::ExternalReference>(object))
            value = as<otio::ExternalReference>(object)->target_url();
        else if (is(key, "generator_kind") && as<otio::GeneratorReference>(object))
            value = as<otio::GeneratorReference>(object)->generator_kind();
        else if (is(key, "kind") && as<otio::Track>(object))
            value = as<otio::Track>(object)->kind();
        else if (is(key, "transition_type") && as<otio::Transition>(object))
            value = as<otio::Transition>(object)->transition_type();
        else if (is(key, "color") && as<otio::Marker>(object))
            value = as<otio::Marker>(object)->color();
        else if (is(key, "comment") && as<otio::Marker>(object))
            value = as<otio::Marker>(object)->comment();
        else if (is(key, "target_url_base") && as<otio::ImageSequenceReference>(object))
            value = as<otio::ImageSequenceReference>(object)->target_url_base();
        else if (is(key, "name_prefix") && as<otio::ImageSequenceReference>(object))
            value = as<otio::ImageSequenceReference>(object)->name_prefix();
        else if (is(key, "name_suffix") && as<otio::ImageSequenceReference>(object))
            value = as<otio::ImageSequenceReference>(object)->name_suffix();
        else if (is(key, "active_media_reference_key") && as<otio::Clip>(object))
            value = as<otio::Clip>(object)->active_media_reference_key();
        else if (is(key, "original_schema_name") && as<otio::UnknownSchema>(object))
            value = as<otio::UnknownSchema>(object)->original_schema_name();
        else
        {
            unsupported(error, key);
            return nullptr;
        }
        return duplicate_string(value);
    });
}

int32_t otio_set_string(otio_object* object, const char* key, const char* value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !value)
            return invalid(error, "object, key or value is null");
        std::string text(value);
        if (is(key, "name") && as<otio::SerializableObjectWithMetadata>(object))
            as<otio::SerializableObjectWithMetadata>(object)->set_name(text);
        else if (is(key, "effect_name") && as<otio::Effect>(object))
            as<otio::Effect>(object)->set_effect_name(text);
        else if (is(key, "target_url") && as<otio::ExternalReference>(object))
            as<otio::ExternalReference>(object)->set_target_url(text);
        else if (is(key, "generator_kind") && as<otio::GeneratorReference>(object))
            as<otio::GeneratorReference>(object)->set_generator_kind(text);
        else if (is(key, "kind") && as<otio::Track>(object))
            as<otio::Track>(object)->set_kind(text);
        else if (is(key, "transition_type") && as<otio::Transition>(object))
            as<otio::Transition>(object)->set_transition_type(text);
        else if (is(key, "color") && as<otio::Marker>(object))
            as<otio::Marker>(object)->set_color(text);
        else if (is(key, "comment") && as<otio::Marker>(object))
            as<otio::Marker>(object)->set_comment(text);
        else if (is(key, "target_url_base") && as<otio::ImageSequenceReference>(object))
            as<otio::ImageSequenceReference>(object)->set_target_url_base(text);
        else if (is(key, "name_prefix") && as<otio::ImageSequenceReference>(object))
            as<otio::ImageSequenceReference>(object)->set_name_prefix(text);
        else if (is(key, "name_suffix") && as<otio::ImageSequenceReference>(object))
            as<otio::ImageSequenceReference>(object)->set_name_suffix(text);
        else if (is(key, "active_media_reference_key") && as<otio::Clip>(object))
        {
            otio::ErrorStatus status;
            as<otio::Clip>(object)->set_active_media_reference_key(text, &status);
            return core_status(error, status);
        }
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_get_double(const otio_object* object, const char* key, double* value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !value)
            return invalid(error, "object, key or value is null");
        if (is(key, "time_scalar") && as<otio::LinearTimeWarp>(object))
            *value = as<otio::LinearTimeWarp>(object)->time_scalar();
        else if (is(key, "rate") && as<otio::ImageSequenceReference>(object))
            *value = as<otio::ImageSequenceReference>(object)->rate();
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_set_double(otio_object* object, const char* key, double value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key)
            return invalid(error, "object or key is null");
        if (is(key, "time_scalar") && as<otio::LinearTimeWarp>(object))
            as<otio::LinearTimeWarp>(object)->set_time_scalar(value);
        else if (is(key, "rate") && as<otio::ImageSequenceReference>(object))
            as<otio::ImageSequenceReference>(object)->set_rate(value);
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_get_int(const otio_object* object, const char* key, int64_t* value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !value)
            return invalid(error, "object, key or value is null");
        auto* sequence = as<otio::ImageSequenceReference>(object);
        if (is(key, "start_frame") && sequence)
            *value = sequence->start_frame();
        else if (is(key, "frame_step") && sequence)
            *value = sequence->frame_step();
        else if (is(key, "frame_zero_padding") && sequence)
            *value = sequence->frame_zero_padding();
        else if (is(key, "missing_frame_policy") && sequence)
            *value = static_cast<int64_t>(sequence->missing_frame_policy());
        else if (is(key, "original_schema_version") && as<otio::UnknownSchema>(object))
            *value = as<otio::UnknownSchema>(object)->original_schema_version();
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_set_int(otio_object* object, const char* key, int64_t value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key)
            return invalid(error, "object or key is null");
        auto* sequence = as<otio::ImageSequenceReference>(object);
        if (value < INT32_MIN || value > INT32_MAX)
        {
            set_error(error, OTIO_ERR_OUT_OF_RANGE, "value does not fit a 32-bit integer");
            return OTIO_ERR_OUT_OF_RANGE;
        }
        if (is(key, "frame_zero_padding") && value < 0)
        {
            set_error(error, OTIO_ERR_OUT_OF_RANGE, "frame_zero_padding cannot be negative");
            return OTIO_ERR_OUT_OF_RANGE;
        }
        if (is(key, "missing_frame_policy") && (value < 0 || value > 2))
        {
            set_error(error, OTIO_ERR_OUT_OF_RANGE, "missing_frame_policy must be 0, 1 or 2");
            return OTIO_ERR_OUT_OF_RANGE;
        }
        if (is(key, "start_frame") && sequence)
            sequence->set_start_frame(static_cast<int>(value));
        else if (is(key, "frame_step") && sequence)
            sequence->set_frame_step(static_cast<int>(value));
        else if (is(key, "frame_zero_padding") && sequence)
            sequence->set_frame_zero_padding(static_cast<int>(value));
        else if (is(key, "missing_frame_policy") && sequence)
            sequence->set_missing_frame_policy(static_cast<otio::ImageSequenceReference::MissingFramePolicy>(value));
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_get_bool(const otio_object* object, const char* key, int32_t* value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !value)
            return invalid(error, "object, key or value is null");
        if (is(key, "enabled") && as<otio::Item>(object))
            *value = as<otio::Item>(object)->enabled() ? 1 : 0;
        else if (is(key, "enabled") && as<otio::Effect>(object))
            *value = as<otio::Effect>(object)->enabled() ? 1 : 0;
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_set_bool(otio_object* object, const char* key, int32_t value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key)
            return invalid(error, "object or key is null");
        if (is(key, "enabled") && as<otio::Item>(object))
            as<otio::Item>(object)->set_enabled(value != 0);
        else if (is(key, "enabled") && as<otio::Effect>(object))
            as<otio::Effect>(object)->set_enabled(value != 0);
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_get_time(const otio_object* object, const char* key, otio_rational_time* value, int32_t* present, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !value || !present)
            return invalid(error, "object, key, value or present is null");
        otio::ErrorStatus status;
        *present = 1;
        if (is(key, "global_start_time") && as<otio::Timeline>(object))
        {
            auto start = as<otio::Timeline>(object)->global_start_time();
            *present = start ? 1 : 0;
            if (start)
                *value = to_c(*start);
        }
        else if (is(key, "in_offset") && as<otio::Transition>(object))
            *value = to_c(as<otio::Transition>(object)->in_offset());
        else if (is(key, "out_offset") && as<otio::Transition>(object))
            *value = to_c(as<otio::Transition>(object)->out_offset());
        else if (is(key, "duration") && as<otio::Composable>(object))
            *value = to_c(as<otio::Composable>(object)->duration(&status));
        else if (is(key, "duration") && as<otio::Timeline>(object))
            *value = to_c(as<otio::Timeline>(object)->duration(&status));
        else
            return unsupported(error, key);
        return core_status(error, status);
    });
}

int32_t otio_set_time(otio_object* object, const char* key, const otio_rational_time* value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key)
            return invalid(error, "object or key is null");
        if (is(key, "global_start_time") && as<otio::Timeline>(object))
        {
            std::optional<opentime_ns::RationalTime> start;
            if (value)
                start = to_cpp(*value);
            as<otio::Timeline>(object)->set_global_start_time(start);
            return OTIO_OK;
        }
        if (!value)
            return invalid(error, "value is null");
        if (is(key, "in_offset") && as<otio::Transition>(object))
            as<otio::Transition>(object)->set_in_offset(to_cpp(*value));
        else if (is(key, "out_offset") && as<otio::Transition>(object))
            as<otio::Transition>(object)->set_out_offset(to_cpp(*value));
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_get_range(const otio_object* object, const char* key, otio_time_range* value, int32_t* present, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !value || !present)
            return invalid(error, "object, key, value or present is null");
        otio::ErrorStatus status;
        *present = 1;
        auto item = as<otio::Item>(object);
        auto reference = as<otio::MediaReference>(object);
        auto transition = as<otio::Transition>(object);
        std::optional<opentime_ns::TimeRange> optional_range;
        bool optional_result = false;
        opentime_ns::TimeRange range;
        if (is(key, "source_range") && item)
        {
            optional_result = true;
            optional_range = item->source_range();
        }
        else if (is(key, "available_range") && reference)
        {
            optional_result = true;
            optional_range = reference->available_range();
        }
        else if (is(key, "available_range") && item)
            range = item->available_range(&status);
        else if (is(key, "trimmed_range") && item)
            range = item->trimmed_range(&status);
        else if (is(key, "visible_range") && item)
            range = item->visible_range(&status);
        else if (is(key, "range_in_parent") && item)
            range = item->range_in_parent(&status);
        else if (is(key, "range_in_parent") && transition)
        {
            optional_result = true;
            optional_range = transition->range_in_parent(&status);
        }
        else if (is(key, "trimmed_range_in_parent") && item)
        {
            optional_result = true;
            optional_range = item->trimmed_range_in_parent(&status);
        }
        else if (is(key, "trimmed_range_in_parent") && transition)
        {
            optional_result = true;
            optional_range = transition->trimmed_range_in_parent(&status);
        }
        else if (is(key, "marked_range") && as<otio::Marker>(object))
            range = as<otio::Marker>(object)->marked_range();
        else
            return unsupported(error, key);
        if (core_status(error, status) != OTIO_OK)
            return error ? error->code : OTIO_ERR_UNKNOWN;
        if (optional_result)
        {
            *present = optional_range ? 1 : 0;
            if (optional_range)
                *value = to_c(*optional_range);
        }
        else
            *value = to_c(range);
        return OTIO_OK;
    });
}

int32_t otio_set_range(otio_object* object, const char* key, const otio_time_range* value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key)
            return invalid(error, "object or key is null");
        std::optional<opentime_ns::TimeRange> range;
        if (value)
            range = to_cpp(*value);
        if (is(key, "source_range") && as<otio::Item>(object))
            as<otio::Item>(object)->set_source_range(range);
        else if (is(key, "available_range") && as<otio::MediaReference>(object))
            as<otio::MediaReference>(object)->set_available_range(range);
        else if (is(key, "marked_range") && as<otio::Marker>(object))
        {
            if (!range)
                return invalid(error, "marked_range cannot be empty");
            as<otio::Marker>(object)->set_marked_range(*range);
        }
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

char* otio_get_dict_json(const otio_object* object, const char* key, otio_error* error)
{
    return guarded<char*>(error, nullptr, [&]() -> char* {
        if (!object || !key)
        {
            invalid(error, "object or key is null");
            return nullptr;
        }
        auto* dictionary = dictionary_of(const_cast<otio_object*>(object), key);
        if (!dictionary)
        {
            unsupported(error, key);
            return nullptr;
        }
        otio::ErrorStatus status;
        std::string json = any_to_json(std::any(*dictionary), &status, nullptr, 0);
        if (core_status(error, status) != OTIO_OK)
            return nullptr;
        return duplicate_string(json);
    });
}

int32_t otio_set_dict_json(otio_object* object, const char* key, const char* json, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !json)
            return invalid(error, "object, key or json is null");
        auto* dictionary = dictionary_of(object, key);
        if (!dictionary)
            return unsupported(error, key);
        if (!within_read_limits(json, std::strlen(json), default_read_limits(), error))
            return error ? error->code : OTIO_ERR_TOO_DEEP;
        std::any parsed;
        otio::ErrorStatus status;
        if (!otio::deserialize_json_from_string(json, &parsed, &status))
            return core_status(error, status);
        if (parsed.type() != typeid(otio::AnyDictionary))
            return invalid(error, "json must be an object");
        *dictionary = std::any_cast<otio::AnyDictionary>(parsed);
        return OTIO_OK;
    });
}

otio_object* otio_get_object(const otio_object* object, const char* key, otio_error* error)
{
    return guarded<otio_object*>(error, nullptr, [&]() -> otio_object* {
        if (!object || !key)
        {
            invalid(error, "object or key is null");
            return nullptr;
        }
        if (is(key, "media_reference") && as<otio::Clip>(object))
            return handle_for(as<otio::Clip>(object)->media_reference());
        if (is(key, "tracks") && as<otio::Timeline>(object))
            return handle_for(as<otio::Timeline>(object)->tracks());
        if (is(key, "parent") && as<otio::Composable>(object))
            return handle_for(as<otio::Composable>(object)->parent());
        unsupported(error, key);
        return nullptr;
    });
}

int32_t otio_set_object(otio_object* object, const char* key, otio_object* value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key)
            return invalid(error, "object or key is null");
        if (is(key, "media_reference") && as<otio::Clip>(object))
        {
            otio::MediaReference* reference = value ? as<otio::MediaReference>(value) : nullptr;
            if (value && !reference)
                return invalid(error, "value is not a media reference");
            as<otio::Clip>(object)->set_media_reference(reference);
            return OTIO_OK;
        }
        if (is(key, "tracks") && as<otio::Timeline>(object))
        {
            otio::Stack* stack = value ? as<otio::Stack>(value) : nullptr;
            if (!stack)
                return invalid(error, "value is not a stack");
            as<otio::Timeline>(object)->set_tracks(stack);
            return OTIO_OK;
        }
        return unsupported(error, key);
    });
}

int32_t otio_list_count(const otio_object* object, const char* key, int32_t* count, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !count)
            return invalid(error, "object, key or count is null");
        if (is(key, "children") && as<otio::Composition>(object))
            *count = static_cast<int32_t>(as<otio::Composition>(object)->children().size());
        else if (is(key, "children") && as<otio::SerializableCollection>(object))
            *count = static_cast<int32_t>(as<otio::SerializableCollection>(object)->children().size());
        else if (is(key, "effects") && as<otio::Item>(object))
            *count = static_cast<int32_t>(as<otio::Item>(object)->effects().size());
        else if (is(key, "markers") && as<otio::Item>(object))
            *count = static_cast<int32_t>(as<otio::Item>(object)->markers().size());
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

otio_object* otio_list_get(const otio_object* object, const char* key, int32_t index, otio_error* error)
{
    return guarded<otio_object*>(error, nullptr, [&]() -> otio_object* {
        if (!object || !key)
        {
            invalid(error, "object or key is null");
            return nullptr;
        }
        int32_t count = 0;
        if (otio_list_count(object, key, &count, error) != OTIO_OK)
            return nullptr;
        if (index < 0 || index >= count)
        {
            invalid(error, "index out of range");
            return nullptr;
        }
        if (is(key, "children") && as<otio::Composition>(object))
            return handle_for(as<otio::Composition>(object)->children()[index].value);
        if (is(key, "children"))
            return handle_for(as<otio::SerializableCollection>(object)->children()[index].value);
        if (is(key, "effects"))
            return handle_for(as<otio::Item>(object)->effects()[index].value);
        return handle_for(as<otio::Item>(object)->markers()[index].value);
    });
}

int32_t otio_list_insert(otio_object* object, const char* key, int32_t index, otio_object* child, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key || !child)
            return invalid(error, "object, key or child is null");
        int32_t count = 0;
        if (otio_list_count(object, key, &count, error) != OTIO_OK)
            return error ? error->code : OTIO_ERR_UNKNOWN;
        if (index < 0 || index > count)
            return invalid(error, "index out of range");
        otio::ErrorStatus status;
        if (is(key, "children") && would_create_cycle(object->core.value, child->core.value))
        {
            set_error(error, OTIO_ERR_CYCLE, "inserting this child would create a cycle");
            return OTIO_ERR_CYCLE;
        }
        if (is(key, "children") && as<otio::Composition>(object))
        {
            auto* composable = as<otio::Composable>(child);
            if (!composable)
                return invalid(error, "child is not composable");
            as<otio::Composition>(object)->insert_child(index, composable, &status);
            return core_status(error, status);
        }
        if (is(key, "children"))
        {
            as<otio::SerializableCollection>(object)->insert_child(index, child->core.value);
            return OTIO_OK;
        }
        if (is(key, "effects"))
        {
            auto* effect = as<otio::Effect>(child);
            if (!effect)
                return invalid(error, "child is not an effect");
            auto& list = as<otio::Item>(object)->effects();
            list.insert(list.begin() + index, otio::SerializableObject::Retainer<otio::Effect>(effect));
            return OTIO_OK;
        }
        auto* marker = as<otio::Marker>(child);
        if (!marker)
            return invalid(error, "child is not a marker");
        auto& list = as<otio::Item>(object)->markers();
        list.insert(list.begin() + index, otio::SerializableObject::Retainer<otio::Marker>(marker));
        return OTIO_OK;
    });
}

int32_t otio_list_remove(otio_object* object, const char* key, int32_t index, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key)
            return invalid(error, "object or key is null");
        int32_t count = 0;
        if (otio_list_count(object, key, &count, error) != OTIO_OK)
            return error ? error->code : OTIO_ERR_UNKNOWN;
        if (index < 0 || index >= count)
            return invalid(error, "index out of range");
        otio::ErrorStatus status;
        if (is(key, "children") && as<otio::Composition>(object))
        {
            as<otio::Composition>(object)->remove_child(index, &status);
            return core_status(error, status);
        }
        if (is(key, "children"))
        {
            as<otio::SerializableCollection>(object)->remove_child(index, &status);
            return core_status(error, status);
        }
        if (is(key, "effects"))
        {
            auto& list = as<otio::Item>(object)->effects();
            list.erase(list.begin() + index);
            return OTIO_OK;
        }
        auto& list = as<otio::Item>(object)->markers();
        list.erase(list.begin() + index);
        return OTIO_OK;
    });
}

int32_t otio_list_clear(otio_object* object, const char* key, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !key)
            return invalid(error, "object or key is null");
        if (is(key, "children") && as<otio::Composition>(object))
            as<otio::Composition>(object)->clear_children();
        else if (is(key, "children") && as<otio::SerializableCollection>(object))
            as<otio::SerializableCollection>(object)->clear_children();
        else if (is(key, "effects") && as<otio::Item>(object))
            as<otio::Item>(object)->effects().clear();
        else if (is(key, "markers") && as<otio::Item>(object))
            as<otio::Item>(object)->markers().clear();
        else
            return unsupported(error, key);
        return OTIO_OK;
    });
}

int32_t otio_media_reference_count(const otio_object* clip, int32_t* count, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        auto* target = clip ? as<otio::Clip>(clip) : nullptr;
        if (!target || !count)
            return invalid(error, "object is not a clip or count is null");
        *count = static_cast<int32_t>(target->media_references().size());
        return OTIO_OK;
    });
}

char* otio_media_reference_key(const otio_object* clip, int32_t index, otio_error* error)
{
    return guarded<char*>(error, nullptr, [&]() -> char* {
        auto* target = clip ? as<otio::Clip>(clip) : nullptr;
        if (!target)
        {
            invalid(error, "object is not a clip");
            return nullptr;
        }
        auto references = target->media_references();
        if (index < 0 || static_cast<size_t>(index) >= references.size())
        {
            invalid(error, "index out of range");
            return nullptr;
        }
        auto entry = references.begin();
        std::advance(entry, index);
        return duplicate_string(entry->first);
    });
}

otio_object* otio_media_reference_get(const otio_object* clip, const char* key, otio_error* error)
{
    return guarded<otio_object*>(error, nullptr, [&]() -> otio_object* {
        auto* target = clip ? as<otio::Clip>(clip) : nullptr;
        if (!target || !key)
        {
            invalid(error, "object is not a clip or key is null");
            return nullptr;
        }
        auto references = target->media_references();
        auto found = references.find(key);
        if (found == references.end())
        {
            set_error(error, OTIO_ERR_INVALID_ARGUMENT, "no media reference with this key");
            return nullptr;
        }
        return handle_for(found->second);
    });
}

int32_t otio_media_reference_set(otio_object* clip, const char* key, otio_object* reference, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        auto* target = clip ? as<otio::Clip>(clip) : nullptr;
        auto* media = reference ? as<otio::MediaReference>(reference) : nullptr;
        if (!target || !key || !media)
            return invalid(error, "clip, key or media reference is invalid");
        auto references = target->media_references();
        references[key] = media;
        otio::ErrorStatus status;
        target->set_media_references(references, target->active_media_reference_key(), &status);
        return core_status(error, status);
    });
}

int32_t otio_media_reference_remove(otio_object* clip, const char* key, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        auto* target = clip ? as<otio::Clip>(clip) : nullptr;
        if (!target || !key)
            return invalid(error, "clip or key is invalid");
        auto references = target->media_references();
        if (references.find(key) == references.end())
            return invalid(error, "no media reference with this key");
        if (target->active_media_reference_key() == key)
            return invalid(error, "the active media reference cannot be removed");
        references.erase(key);
        otio::ErrorStatus status;
        target->set_media_references(references, target->active_media_reference_key(), &status);
        return core_status(error, status);
    });
}

int32_t otio_range_of_child_at_index(const otio_object* object, int32_t index, otio_time_range* value, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        auto* composition = object ? as<otio::Composition>(object) : nullptr;
        if (!composition || !value)
            return invalid(error, "object is not a composition or value is null");
        otio::ErrorStatus status;
        *value = to_c(composition->range_of_child_at_index(index, &status));
        return core_status(error, status);
    });
}

int32_t otio_find_clips(const otio_object* object, const otio_time_range* search_range, int32_t shallow, otio_object*** handles, int32_t* count, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!object || !handles || !count)
            return invalid(error, "object, handles or count is null");
        std::optional<opentime_ns::TimeRange> range;
        if (search_range)
            range = to_cpp(*search_range);
        if (!tree_within_limits(object->core.value, error))
            return error ? error->code : OTIO_ERR_TOO_DEEP;
        otio::ErrorStatus status;
        std::vector<otio::SerializableObject::Retainer<otio::Clip>> clips;
        if (auto* composition = as<otio::Composition>(object))
            clips = composition->find_clips(&status, range, shallow != 0);
        else if (auto* timeline = as<otio::Timeline>(object))
            clips = timeline->find_clips(&status, range, shallow != 0);
        else if (auto* collection = as<otio::SerializableCollection>(object))
            clips = collection->find_clips(&status, range, shallow != 0);
        else
            return invalid(error, "object cannot contain clips");
        if (core_status(error, status) != OTIO_OK)
            return error ? error->code : OTIO_ERR_UNKNOWN;
        auto** array = static_cast<otio_object**>(std::malloc(sizeof(otio_object*) * (clips.size() + 1)));
        if (!array)
            throw std::bad_alloc();
        for (size_t i = 0; i < clips.size(); ++i)
            array[i] = handle_for(clips[i].value);
        array[clips.size()] = nullptr;
        *handles = array;
        *count = static_cast<int32_t>(clips.size());
        return OTIO_OK;
    });
}

void otio_handles_free(otio_object** handles)
{
    std::free(handles);
}

int32_t otio_rt_rescaled_to(otio_rational_time time, double rate, otio_rational_time* result)
{
    *result = to_c(to_cpp(time).rescaled_to(rate));
    return OTIO_OK;
}

int32_t otio_rt_add(otio_rational_time left, otio_rational_time right, otio_rational_time* result)
{
    *result = to_c(to_cpp(left) + to_cpp(right));
    return OTIO_OK;
}

int32_t otio_rt_subtract(otio_rational_time left, otio_rational_time right, otio_rational_time* result)
{
    *result = to_c(to_cpp(left) - to_cpp(right));
    return OTIO_OK;
}

char* otio_rt_to_timecode(otio_rational_time time, double rate, int32_t drop_frame, otio_error* error)
{
    return guarded<char*>(error, nullptr, [&]() -> char* {
        opentime_ns::ErrorStatus status;
        auto mode = static_cast<opentime_ns::IsDropFrameRate>(drop_frame);
        std::string text = to_cpp(time).to_timecode(rate, mode, &status);
        if (status.outcome != opentime_ns::ErrorStatus::OK)
        {
            set_error(error, OTIO_ERR_CORE_BASE + static_cast<int32_t>(status.outcome), status.details.c_str());
            return nullptr;
        }
        return duplicate_string(text);
    });
}

int32_t otio_rt_from_timecode(const char* timecode, double rate, otio_rational_time* result, otio_error* error)
{
    return guarded<int32_t>(error, OTIO_ERR_UNKNOWN, [&]() -> int32_t {
        if (!timecode || !result)
            return invalid(error, "timecode or result is null");
        opentime_ns::ErrorStatus status;
        auto time = opentime_ns::RationalTime::from_timecode(timecode, rate, &status);
        if (status.outcome != opentime_ns::ErrorStatus::OK)
        {
            set_error(error, OTIO_ERR_CORE_BASE + static_cast<int32_t>(status.outcome), status.details.c_str());
            return error ? error->code : OTIO_ERR_UNKNOWN;
        }
        *result = to_c(time);
        return OTIO_OK;
    });
}

int32_t otio_tr_extended_by(otio_time_range range, otio_time_range other, otio_time_range* result)
{
    *result = to_c(to_cpp(range).extended_by(to_cpp(other)));
    return OTIO_OK;
}

int32_t otio_tr_intersects(otio_time_range range, otio_time_range other)
{
    return to_cpp(range).intersects(to_cpp(other)) ? 1 : 0;
}

int32_t otio_rt_equal(otio_rational_time left, otio_rational_time right)
{
    return to_cpp(left) == to_cpp(right) ? 1 : 0;
}

int32_t otio_tr_equal(otio_time_range left, otio_time_range right)
{
    return to_cpp(left) == to_cpp(right) ? 1 : 0;
}

int32_t otio_tr_contains_range(otio_time_range range, otio_time_range other)
{
    return to_cpp(range).contains(to_cpp(other)) ? 1 : 0;
}

int32_t otio_tr_overlaps(otio_time_range range, otio_time_range other)
{
    return to_cpp(range).overlaps(to_cpp(other)) ? 1 : 0;
}

int32_t otio_tr_contains_time(otio_time_range range, otio_rational_time time)
{
    return to_cpp(range).contains(to_cpp(time)) ? 1 : 0;
}

int32_t otio_tt_applied_to_time(otio_rational_time offset, double scale, double rate, otio_rational_time time, otio_rational_time* result)
{
    opentime_ns::TimeTransform transform(to_cpp(offset), scale, rate);
    *result = to_c(transform.applied_to(to_cpp(time)));
    return OTIO_OK;
}

}
