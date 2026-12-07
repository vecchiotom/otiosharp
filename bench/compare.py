#!/usr/bin/env python3
"""Merge the C# and Python benchmark outputs into a Markdown table and a combined JSON file.

Usage:
    python3 bench/compare.py --csharp OtioSharp.Benchmarks.TimelineBenchmarks-report-full.json \
        --python python_results.json --csharp-rss rss_csharp.json --python-rss python_rss.json \
        --out-md results.md --out-json results.json

Every number comes from the input files. Nothing is estimated or filled in. A row where the two medians
are within 5 percent is reported as equal; where Python is faster the table says so.
"""

import argparse
import json
import sys

EQUAL_TOLERANCE = 0.05
METHOD_TO_OPERATION = {
    "ReadOtio": "read_otio",
    "WriteOtio": "write_otio",
    "WalkClips": "walk_clips",
    "ReadEdl": "read_edl",
    "WriteEdl": "write_edl",
}
OPERATION_LABELS = {
    "read_otio": "Read .otio",
    "write_otio": "Write .otio",
    "walk_clips": "Walk all clips",
    "read_edl": "Read EDL",
    "write_edl": "Write EDL",
}
OPERATION_ORDER = list(OPERATION_LABELS)


def load(path):
    with open(path, encoding="utf-8") as handle:
        return json.load(handle)


def parse_size(parameters):
    for part in parameters.split(","):
        key, _, value = part.strip().partition("=")
        if key == "Size":
            return int(value)
    raise ValueError("no Size parameter in %r" % parameters)


def csharp_rows(report):
    rows = {}
    for benchmark in report["Benchmarks"]:
        operation = METHOD_TO_OPERATION[benchmark["Method"]]
        size = parse_size(benchmark["Parameters"])
        rows[(operation, size)] = {
            "median_seconds": benchmark["Statistics"]["Median"] / 1e9,
            "managed_bytes_per_op": benchmark["Memory"]["BytesAllocatedPerOperation"],
        }
    return rows


def python_rows(report):
    return {(item["operation"], item["size"]): {"median_seconds": item["median_seconds"]} for item in report["results"]}


def rss_rows(report):
    if report is None:
        return {}
    return {(item["operation"], item["size"]): item["peak_rss_growth_bytes"] for item in report["results"]}


def format_seconds(seconds):
    if seconds >= 1:
        return "%.3f s" % seconds
    if seconds >= 1e-3:
        return "%.3f ms" % (seconds * 1e3)
    return "%.1f us" % (seconds * 1e6)


def format_bytes(count):
    if count is None:
        return "n/a"
    if count >= 1024 * 1024:
        return "%.1f MiB" % (count / (1024 * 1024))
    if count >= 1024:
        return "%.1f KiB" % (count / 1024)
    return "%d B" % count


def verdict(csharp_value, python_value, unit_word):
    if csharp_value is None or python_value is None:
        return "n/a"
    larger = max(csharp_value, python_value)
    smaller = min(csharp_value, python_value)
    if larger == 0 or (larger - smaller) / larger <= EQUAL_TOLERANCE:
        return "equal (within 5%)"
    winner = "OtioSharp" if csharp_value < python_value else "Python"
    if smaller == 0:
        return "%s %s (no measurable growth)" % (winner, unit_word)
    ratio = larger / smaller
    return "%s %s, %.2fx" % (winner, unit_word, ratio)


def build(csharp, python, csharp_rss, python_rss):
    results = []
    keys = sorted(set(csharp) & set(python), key=lambda key: (key[1], OPERATION_ORDER.index(key[0])))
    for key in keys:
        operation, size = key
        c_time = csharp[key]["median_seconds"]
        p_time = python[key]["median_seconds"]
        c_rss = csharp_rss.get(key)
        p_rss = python_rss.get(key)
        results.append(
            {
                "operation": operation,
                "size": size,
                "csharp_median_seconds": c_time,
                "python_median_seconds": p_time,
                "time_verdict": verdict(c_time, p_time, "faster"),
                "csharp_peak_rss_growth_bytes": c_rss,
                "python_peak_rss_growth_bytes": p_rss,
                "memory_verdict": verdict(c_rss, p_rss, "lower"),
                "csharp_managed_bytes_per_operation": csharp[key]["managed_bytes_per_op"],
            }
        )
    return results


def render(results):
    lines = [
        "| Operation | Clips | OtioSharp median | Python median | Faster | OtioSharp peak RSS growth | Python peak RSS growth | Lower memory | OtioSharp managed alloc/op |",
        "|---|---:|---:|---:|---|---:|---:|---|---:|",
    ]
    for row in results:
        lines.append(
            "| %s | %d | %s | %s | %s | %s | %s | %s | %s |"
            % (
                OPERATION_LABELS[row["operation"]],
                row["size"],
                format_seconds(row["csharp_median_seconds"]),
                format_seconds(row["python_median_seconds"]),
                row["time_verdict"],
                format_bytes(row["csharp_peak_rss_growth_bytes"]),
                format_bytes(row["python_peak_rss_growth_bytes"]),
                row["memory_verdict"],
                format_bytes(row["csharp_managed_bytes_per_operation"]),
            )
        )
    python_faster = [row for row in results if row["time_verdict"].startswith("Python")]
    equal = [row for row in results if row["time_verdict"].startswith("equal")]
    lines.append("")
    lines.append(
        "Rows where OtioSharp is faster: %d of %d. Rows where Python is faster: %d. Rows that are equal within 5%%: %d."
        % (len(results) - len(python_faster) - len(equal), len(results), len(python_faster), len(equal))
    )
    lines.append("")
    lines.append(
        "Times are medians. Peak RSS growth is the rise in resident memory of a fresh process while the operation runs once, "
        "including native memory. Managed alloc/op is the .NET allocation per operation reported by BenchmarkDotNet and does not include native memory. "
        "Numbers vary by runner."
    )
    return "\n".join(lines) + "\n"


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--csharp", required=True)
    parser.add_argument("--python", required=True)
    parser.add_argument("--csharp-rss")
    parser.add_argument("--python-rss")
    parser.add_argument("--out-md", default="results.md")
    parser.add_argument("--out-json", default="results.json")
    args = parser.parse_args(argv)

    results = build(
        csharp_rows(load(args.csharp)),
        python_rows(load(args.python)),
        rss_rows(load(args.csharp_rss) if args.csharp_rss else None),
        rss_rows(load(args.python_rss) if args.python_rss else None),
    )
    if not results:
        print("no rows in common between the C# and Python results", file=sys.stderr)
        return 1
    markdown = render(results)
    with open(args.out_md, "w", encoding="utf-8") as handle:
        handle.write(markdown)
    with open(args.out_json, "w", encoding="utf-8") as handle:
        json.dump(results, handle, indent=2)
    print(markdown)
    return 0


if __name__ == "__main__":
    sys.exit(main())
