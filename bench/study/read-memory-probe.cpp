// Read-path memory attribution probe.
//
// Reports VmRSS and VmHWM growth from /proc/self/status after each phase of one
// OpenTimelineIO read, in two modes:
//   file   : SerializableObject::from_json_file(path)  - streaming, no document string
//   string : read the file into one std::string, then from_json_string
//            - one document string held during the parse, as the OtioSharp shim does
//
// Build from the repository root after building the native library
// (cmake -S native/otio_c -B build/native -G Ninja -DCMAKE_BUILD_TYPE=Release &&
//  cmake --build build/native):
//
//   g++ -O2 -std=c++17 bench/study/read-memory-probe.cpp -o /tmp/read-memory-probe \
//     -Inative/OpenTimelineIO/src -Inative/OpenTimelineIO/src/deps/Imath/src \
//     -Inative/OpenTimelineIO/src/deps/rapidjson/include \
//     -Ibuild/native/OpenTimelineIO/src -Ibuild/native/OpenTimelineIO/src/deps/Imath/config \
//     build/native/OpenTimelineIO/src/opentimelineio/libopentimelineio.a \
//     build/native/OpenTimelineIO/src/opentime/libopentime.a \
//     build/native/OpenTimelineIO/src/deps/Imath/src/Imath/libImath-3_2.a -lpthread
//
// Run each mode in a fresh process (the peak is a high-water mark):
//   /tmp/read-memory-probe file   bench/inputs/timeline_50000.otio
//   /tmp/read-memory-probe string bench/inputs/timeline_50000.otio
//
// The root object is deliberately not released: the process exits right after the
// last report, and the point is the peak while the graph is alive.

#include "opentimelineio/serializableObject.h"

#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fstream>
#include <string>

using namespace opentimelineio::OPENTIMELINEIO_VERSION;

static long read_status_kb(const char* key)
{
    FILE* file = std::fopen("/proc/self/status", "r");
    if (!file) return -1;
    char line[256];
    long value = -1;
    const size_t key_length = std::strlen(key);
    while (std::fgets(line, sizeof line, file))
    {
        if (std::strncmp(line, key, key_length) == 0)
        {
            value = std::atol(line + key_length);
            break;
        }
    }
    std::fclose(file);
    return value;
}

static long rss() { return read_status_kb("VmRSS:"); }
static long hwm() { return read_status_kb("VmHWM:"); }

static void report(const char* phase, long baseline_kb)
{
    std::printf("%-28s rss_growth_mib=%8.1f peak_growth_mib=%8.1f\n",
                phase,
                (rss() - baseline_kb) / 1024.0,
                (hwm() - baseline_kb) / 1024.0);
}

int main(int argc, char** argv)
{
    if (argc < 3)
    {
        std::fprintf(stderr, "usage: read-memory-probe <file|string> <path>\n");
        return 2;
    }

    const long baseline = rss();
    report("baseline", baseline);
    const std::string mode = argv[1];
    const std::string path = argv[2];
    ErrorStatus status;

    if (mode == "file")
    {
        SerializableObject* root = SerializableObject::from_json_file(path, &status);
        report("after from_json_file", baseline);
        if (!root)
        {
            std::fprintf(stderr, "error: %s\n", status.details.c_str());
            return 1;
        }
        return 0;
    }

    if (mode != "string")
    {
        std::fprintf(stderr, "mode must be file or string\n");
        return 2;
    }

    std::ifstream input(path, std::ios::binary);
    std::string content((std::istreambuf_iterator<char>(input)), std::istreambuf_iterator<char>());
    report("after read into string", baseline);
    SerializableObject* root = SerializableObject::from_json_string(content, &status);
    report("after from_json_string", baseline);
    if (!root)
    {
        std::fprintf(stderr, "error: %s\n", status.details.c_str());
        return 1;
    }
    content.clear();
    content.shrink_to_fit();
    report("after freeing document", baseline);
    return 0;
}
