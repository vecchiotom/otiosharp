#include "serialization_sink.h"

#include <memory>

namespace opentimelineio { namespace OPENTIMELINEIO_VERSION {

namespace {

struct SinkRefused
{
};

class SinkStream
{
public:
    typedef char Ch;

    SinkStream(json_sink sink, void* context)
        : _sink(sink)
        , _context(context)
        , _buffer(new char[kCapacity])
    {}

    void Put(char c)
    {
        if (_size == kCapacity)
        {
            drain();
        }
        _buffer[_size++] = c;
    }

    void Flush() { drain(); }

    char Peek() const { return '\0'; }
    char Take() { return '\0'; }
    std::size_t Tell() const { return 0; }
    char* PutBegin() { return nullptr; }
    std::size_t PutEnd(char*) { return 0; }

private:
    static constexpr std::size_t kCapacity = 64 * 1024;

    void drain()
    {
        if (_size == 0)
        {
            return;
        }
        const std::size_t pending = _size;
        _size                     = 0;
        if (!_sink(_context, _buffer.get(), pending))
        {
            throw SinkRefused();
        }
    }

    json_sink                _sink;
    void*                    _context;
    std::unique_ptr<char[]>  _buffer;
    std::size_t              _size = 0;
};

template <typename Writer>
bool
write_to_sink(
    Writer&                   json_writer,
    const std::any&           value,
    const schema_version_map* schema_version_targets,
    ErrorStatus*              error_status)
{
    JSONEncoder<Writer> json_encoder(json_writer);
    return SerializableObject::Writer::write_root(
        value,
        json_encoder,
        schema_version_targets,
        error_status);
}

} // namespace

json_sink_outcome
serialize_json_to_sink(
    const std::any&           value,
    const schema_version_map* schema_version_targets,
    ErrorStatus*              error_status,
    int                       indent,
    json_sink                 sink,
    void*                     context)
{
    SinkStream stream(sink, context);
    try
    {
        bool written;
        if (indent > 0)
        {
            OTIO_rapidjson::PrettyWriter<
                SinkStream,
                OTIO_rapidjson::UTF8<>,
                OTIO_rapidjson::UTF8<>,
                OTIO_rapidjson::CrtAllocator,
                OTIO_rapidjson::kWriteNanAndInfFlag>
                json_writer(stream);
            json_writer.SetIndent(' ', indent);
            written = write_to_sink(
                json_writer,
                value,
                schema_version_targets,
                error_status);
        }
        else
        {
            OTIO_rapidjson::Writer<
                SinkStream,
                OTIO_rapidjson::UTF8<>,
                OTIO_rapidjson::UTF8<>,
                OTIO_rapidjson::CrtAllocator,
                OTIO_rapidjson::kWriteNanAndInfFlag>
                json_writer(stream);
            written = write_to_sink(
                json_writer,
                value,
                schema_version_targets,
                error_status);
        }
        if (!written)
        {
            return json_sink_outcome::core_error;
        }
        stream.Flush();
        return json_sink_outcome::completed;
    }
    catch (const SinkRefused&)
    {
        return json_sink_outcome::sink_refused;
    }
}

}} // namespace opentimelineio::OPENTIMELINEIO_VERSION
