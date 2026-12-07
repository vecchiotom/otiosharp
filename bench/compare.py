#!/usr/bin/env python3
"""Merge the C# and Python benchmark outputs into a Markdown table and a combined JSON file.

Usage:
    python3 bench/compare.py --csharp OtioSharp.Benchmarks.TimelineBenchmarks-report-full.json \
        --python python_results.json --csharp-rss rss_csharp.json --python-rss python_rss.json \
        --out-md results.md --out-json results.json

Every number comes from the input files. Nothing is estimated or filled in. A row is reported as equal when the interquartile
ranges of the two timings overlap; otherwise the lower median wins, and the table says so when Python is faster.
A row present on only one side is listed as missing and the exit status is 1, as is a clip count or checksum
mismatch between the two sides when parity files are given.
"""

import argparse
import json
import os
import sys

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
            "q1_seconds": benchmark["Statistics"]["Q1"] / 1e9,
            "q3_seconds": benchmark["Statistics"]["Q3"] / 1e9,
            "managed_bytes_per_op": benchmark["Memory"]["BytesAllocatedPerOperation"],
        }
    return rows


def python_rows(report):
    return {
        (item["operation"], item["size"]): {
            "median_seconds": item["median_seconds"],
            "q1_seconds": item["q1_seconds"],
            "q3_seconds": item["q3_seconds"],
        }
        for item in report["results"]
    }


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
    if csharp_value == python_value:
        return "equal"
    winner = "OtioSharp" if csharp_value < python_value else "Python"
    smaller = min(csharp_value, python_value)
    if smaller == 0:
        return "%s %s (no measurable growth)" % (winner, unit_word)
    return "%s %s, %.2fx" % (winner, unit_word, max(csharp_value, python_value) / smaller)


def time_verdict(csharp, python):
    overlap = csharp["q1_seconds"] <= python["q3_seconds"] and python["q1_seconds"] <= csharp["q3_seconds"]
    if overlap:
        return "equal (spreads overlap)"
    return verdict(csharp["median_seconds"], python["median_seconds"], "faster")


def parity_rows(report):
    if report is None:
        return {}
    return {(item["input"], item["size"]): (item["clips"], item["checksum"]) for item in report["results"]}


def parity_problems(csharp, python):
    problems = []
    for key in sorted(set(csharp) | set(python), key=lambda item: (item[1], item[0])):
        if key not in csharp or key not in python:
            problems.append("parity %s %d missing on %s" % (key[0], key[1], "OtioSharp" if key not in csharp else "Python"))
        elif csharp[key] != python[key]:
            problems.append(
                "parity mismatch for %s %d: OtioSharp %d clips checksum %d, Python %d clips checksum %d"
                % (key[0], key[1], csharp[key][0], csharp[key][1], python[key][0], python[key][1])
            )
    return problems


def missing_rows(csharp, python):
    lines = []
    for key in sorted(set(csharp) | set(python), key=lambda item: (item[1], OPERATION_ORDER.index(item[0]))):
        if key not in csharp:
            lines.append("%s, %d clips: missing on OtioSharp" % (OPERATION_LABELS[key[0]], key[1]))
        elif key not in python:
            lines.append("%s, %d clips: missing on Python" % (OPERATION_LABELS[key[0]], key[1]))
    return lines


def input_bytes(inputs, operation, size):
    if not inputs:
        return None
    extension = "edl" if operation in ("read_edl", "write_edl") else "otio"
    path = os.path.join(inputs, "timeline_%d.%s" % (size, extension))
    return os.path.getsize(path) if os.path.exists(path) else None


def build(csharp, python, csharp_rss, python_rss, inputs=None):
    results = []
    keys = sorted(set(csharp) & set(python), key=lambda key: (key[1], OPERATION_ORDER.index(key[0])))
    for key in keys:
        operation, size = key
        c_rss = csharp_rss.get(key)
        p_rss = python_rss.get(key)
        results.append(
            {
                "operation": operation,
                "size": size,
                "input_bytes": input_bytes(inputs, operation, size),
                "csharp_median_seconds": csharp[key]["median_seconds"],
                "python_median_seconds": python[key]["median_seconds"],
                "time_verdict": time_verdict(csharp[key], python[key]),
                "csharp_peak_rss_growth_bytes": c_rss,
                "python_peak_rss_growth_bytes": p_rss,
                "memory_verdict": verdict(c_rss, p_rss, "lower"),
                "csharp_managed_bytes_per_operation": csharp[key]["managed_bytes_per_op"],
            }
        )
    return results


def render(results, problems):
    lines = [
        "| Operation | Clips | Input file | OtioSharp median | Python median | Faster | OtioSharp peak RSS growth | Python peak RSS growth | Lower memory | OtioSharp managed alloc/op |",
        "|---|---:|---:|---:|---:|---|---:|---:|---|---:|",
    ]
    for row in results:
        lines.append(
            "| %s | %d | %s | %s | %s | %s | %s | %s | %s | %s |"
            % (
                OPERATION_LABELS[row["operation"]],
                row["size"],
                format_bytes(row["input_bytes"]),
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
        "Rows where OtioSharp is faster: %d of %d. Rows where Python is faster: %d. Rows that are equal (interquartile ranges overlap): %d."
        % (len(results) - len(python_faster) - len(equal), len(results), len(python_faster), len(equal))
    )
    if problems:
        lines.append("")
        lines.append("**Problems found, the run is not valid:**")
        lines.extend("- %s" % problem for problem in problems)
    lines.append("")
    lines.append(
        "Times are medians. Rows are equal when the interquartile ranges of the two timings overlap. Memory is a single measurement per row. Peak RSS growth is the rise in resident memory of a fresh process while the operation runs once, "
        "including native memory. Managed alloc/op is the .NET allocation per operation reported by BenchmarkDotNet and does not include native memory. "
        "Numbers vary by runner."
    )
    return "\n".join(lines) + "\n"


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--csharp", required=True)
    parser.add_argument("--python", required=True)
    parser.add_argument("--inputs", help="directory of generated inputs, to report their sizes")
    parser.add_argument("--csharp-parity")
    parser.add_argument("--python-parity")
    parser.add_argument("--csharp-rss")
    parser.add_argument("--python-rss")
    parser.add_argument("--out-md", default="results.md")
    parser.add_argument("--out-json", default="results.json")
    args = parser.parse_args(argv)

    csharp = csharp_rows(load(args.csharp))
    python = python_rows(load(args.python))
    results = build(
        csharp,
        python,
        rss_rows(load(args.csharp_rss) if args.csharp_rss else None),
        rss_rows(load(args.python_rss) if args.python_rss else None),
        args.inputs,
    )
    problems = ["row %s" % line for line in missing_rows(csharp, python)]
    if args.csharp_parity or args.python_parity:
        problems.extend(
            parity_problems(
                parity_rows(load(args.csharp_parity) if args.csharp_parity else None),
                parity_rows(load(args.python_parity) if args.python_parity else None),
            )
        )
    markdown = render(results, problems)
    with open(args.out_md, "w", encoding="utf-8") as handle:
        handle.write(markdown)
    with open(args.out_json, "w", encoding="utf-8") as handle:
        json.dump({"rows": results, "problems": problems}, handle, indent=2)
    print(markdown)
    return 1 if problems or not results else 0


if __name__ == "__main__":
    sys.exit(main())
