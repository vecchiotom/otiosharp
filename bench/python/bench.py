#!/usr/bin/env python3
"""Python side of the OtioSharp benchmarks, using OpenTimelineIO and pyperf.

Timing:
    python bench/python/bench.py --inputs bench/inputs --sizes 10,1000,50000 \
        -o pyperf_raw.json --summary python_results.json

Peak memory (one fresh process per operation and size):
    python bench/python/bench.py rss --inputs bench/inputs --sizes 10,1000,50000 --out python_rss.json

Parity (clip count and checksum of each input as read):
    python bench/python/bench.py parity --inputs bench/inputs --sizes 10,1000,50000 --out parity_python.json

Timing options such as --fast, --processes and --values are pyperf options. --large-from N --large-processes P
runs sizes of N clips or more with P worker processes instead of the pyperf default (20); the number of values per
process, the warm-up and the loop calibration are unchanged.
"""

import json
import os
import statistics
import subprocess
import sys
import tempfile

OPERATIONS = ("read_otio", "write_otio", "walk_clips", "read_edl", "write_edl")
EDL_RATE = 24


def otio_path(inputs, size):
    return os.path.join(inputs, "timeline_%d.otio" % size)


def edl_path(inputs, size):
    return os.path.join(inputs, "timeline_%d.edl" % size)


def read_otio(path):
    import opentimelineio as otio

    return otio.adapters.read_from_file(path)


def write_otio(timeline, path):
    import opentimelineio as otio

    otio.adapters.write_to_file(timeline, path, adapter_name="otio_json")


def walk_clips(timeline):
    checksum = 0
    clips = timeline.find_clips()
    for clip in clips:
        checksum += len(clip.name)
        checksum += int(clip.source_range.duration.value)
    return len(clips), checksum


def read_edl(path):
    import opentimelineio as otio

    return otio.adapters.read_from_file(path, adapter_name="cmx_3600", rate=EDL_RATE)


def write_edl(timeline, path):
    import opentimelineio as otio

    otio.adapters.write_to_file(timeline, path, adapter_name="cmx_3600")


def prepare(operation, inputs, size):
    if operation in ("write_otio", "walk_clips"):
        return read_otio(otio_path(inputs, size))
    if operation == "write_edl":
        return read_edl(edl_path(inputs, size))
    return None


def run_operation(operation, inputs, size, prepared, scratch_base):
    scratch = scratch_base + (".edl" if operation == "write_edl" else ".otio")
    if operation == "read_otio":
        read_otio(otio_path(inputs, size))
    elif operation == "write_otio":
        write_otio(prepared, scratch)
    elif operation == "walk_clips":
        walk_clips(prepared)
    elif operation == "read_edl":
        read_edl(edl_path(inputs, size))
    elif operation == "write_edl":
        write_edl(prepared, scratch)
    else:
        raise ValueError(operation)


def option(argv, name, default):
    if name in argv:
        return argv[argv.index(name) + 1]
    return default


def sizes_from(argv):
    return [int(part) for part in option(argv, "--sizes", os.environ.get("BENCH_SIZES", "10,1000,50000")).split(",") if part]


def read_status_kilobytes(key):
    with open("/proc/self/status", encoding="ascii") as handle:
        for line in handle:
            if line.startswith(key):
                return int(line[len(key):].replace("kB", "").strip())
    return 0


def reset_peak():
    try:
        with open("/proc/self/clear_refs", "w", encoding="ascii") as handle:
            handle.write("5")
    except OSError:
        pass


def remove_scratch(scratch_base):
    for suffix in (".otio", ".edl"):
        if os.path.exists(scratch_base + suffix):
            os.remove(scratch_base + suffix)


def warm_up(inputs, size, scratch):
    for _ in range(3):
        for operation in OPERATIONS:
            run_operation(operation, inputs, size, prepare(operation, inputs, size), scratch)
    remove_scratch(scratch)


def parity(argv):
    inputs = option(argv, "--inputs", os.path.join("bench", "inputs"))
    output = option(argv, "--out", "parity_python.json")
    results = []
    for size in sizes_from(argv):
        for kind, reader, path in (("otio", read_otio, otio_path(inputs, size)), ("edl", read_edl, edl_path(inputs, size))):
            count, checksum = walk_clips(reader(path))
            results.append({"input": kind, "size": size, "clips": count, "checksum": checksum})
    with open(output, "w", encoding="utf-8") as handle:
        json.dump({"language": "python", "results": results}, handle, indent=2)
    print("wrote %s" % output)


def measure_one(operation, inputs, size):
    import gc

    scratch = os.path.join(tempfile.gettempdir(), "otiosharp_rss_py_%d" % os.getpid())
    warm_up(inputs, min(sizes_from(sys.argv)), scratch)
    prepared = prepare(operation, inputs, size)
    gc.collect()
    reset_peak()
    before = read_status_kilobytes("VmRSS:") * 1024
    run_operation(operation, inputs, size, prepared, scratch)
    peak = read_status_kilobytes("VmHWM:") * 1024
    remove_scratch(scratch)
    print(json.dumps({"operation": operation, "size": size, "peak_rss_growth_bytes": max(0, peak - before)}))


def measure_all(argv):
    inputs = option(argv, "--inputs", os.path.join("bench", "inputs"))
    output = option(argv, "--out", "python_rss.json")
    results = []
    for size in sizes_from(argv):
        for operation in OPERATIONS:
            completed = subprocess.run(
                [sys.executable, os.path.abspath(__file__), "rss-one", operation, str(size), "--inputs", inputs, "--sizes", ",".join(str(item) for item in sizes_from(argv))],
                capture_output=True,
                text=True,
                check=True,
            )
            results.append(json.loads(completed.stdout.strip().splitlines()[-1]))
    with open(output, "w", encoding="utf-8") as handle:
        json.dump({"language": "python", "results": results}, handle, indent=2)
    print("wrote %s" % output)


def quartiles(values):
    if len(values) < 2:
        return values[0], values[0]
    cuts = statistics.quantiles(values, n=4, method="inclusive")
    return cuts[0], cuts[2]


def time_all():
    import pyperf

    def forward_arguments(command, args):
        command.extend(["--inputs", args.inputs, "--sizes", args.sizes])
        if args.large_from:
            command.extend(["--large-from", str(args.large_from), "--large-processes", str(args.large_processes)])

    runner = pyperf.Runner(add_cmdline_args=forward_arguments)
    runner.argparser.add_argument("--inputs", default=os.path.join("bench", "inputs"))
    runner.argparser.add_argument("--sizes", default=os.environ.get("BENCH_SIZES", "10,1000,50000"))
    runner.argparser.add_argument("--summary", default="python_results.json")
    runner.argparser.add_argument("--large-from", type=int, default=0, help="clip count from which --large-processes applies (0 disables)")
    runner.argparser.add_argument("--large-processes", type=int, default=0, help="pyperf worker processes for the large sizes")
    args = runner.parse_args()
    sizes = [int(part) for part in args.sizes.split(",") if part]
    scratch = os.path.join(tempfile.gettempdir(), "otiosharp_bench_py_%d" % os.getpid())

    default_processes = runner.args.processes
    summary = []
    task_index = 0
    for size in sizes:
        for operation in OPERATIONS:
            is_this_worker = runner.args.worker and runner.args.worker_task == task_index
            prepared = prepare(operation, args.inputs, size) if is_this_worker else None
            task_index += 1
            name = "%s/%d" % (operation, size)
            large = args.large_from and size >= args.large_from and args.large_processes
            runner.args.processes = args.large_processes if large else default_processes
            result = runner.bench_func(name, run_operation, operation, args.inputs, size, prepared, scratch)
            if result is not None and not runner.args.worker:
                values = list(result.get_values())
                summary.append(
                    {
                        "operation": operation,
                        "size": size,
                        "median_seconds": statistics.median(values),
                        "mean_seconds": statistics.fmean(values),
                        "q1_seconds": quartiles(values)[0],
                        "q3_seconds": quartiles(values)[1],
                        "min_seconds": min(values),
                        "max_seconds": max(values),
                        "stdev_seconds": statistics.stdev(values) if len(values) > 1 else 0.0,
                        "samples": len(values),
                    }
                )
    remove_scratch(scratch)
    if summary:
        import opentimelineio

        with open(args.summary, "w", encoding="utf-8") as handle:
            json.dump(
                {
                    "language": "python",
                    "python": sys.version.split()[0],
                    "opentimelineio": opentimelineio.__version__,
                    "pyperf": pyperf.__version__,
                    "results": summary,
                },
                handle,
                indent=2,
            )


def main():
    if len(sys.argv) > 1 and sys.argv[1] == "rss":
        measure_all(sys.argv[2:])
    elif len(sys.argv) > 1 and sys.argv[1] == "parity":
        parity(sys.argv[2:])
    elif len(sys.argv) > 4 and sys.argv[1] == "rss-one":
        measure_one(sys.argv[2], option(sys.argv, "--inputs", os.path.join("bench", "inputs")), int(sys.argv[3]))
    else:
        time_all()


if __name__ == "__main__":
    main()
