#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
#
# Regenerates tests/ParityBundles/inputs and tests/ParityBundles/expected with the upstream Python
# otioz and otiod adapters as an oracle. It is never run by the test suite. See README.md.
#
# The scenarios below are transcribed from the upstream adapter tests (tests/test_otioz.py and
# tests/test_otiod.py), Copyright Contributors to the OpenTimelineIO project, Apache-2.0, plus cases
# added for this port.

import json
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile

OTIO_VERSION = "0.18.1"
HERE = os.path.dirname(os.path.abspath(__file__))
FIXTURES = os.path.join(HERE, "fixtures")
INPUTS = os.path.join(HERE, "inputs")
EXPECTED = os.path.join(HERE, "expected")

DARK = "OpenTimelineIO@3xDark.png"
LIGHT_ABSOLUTE = "@@FIXTURES_URL@@/OpenTimelineIO@3xLight.png"
PLACEHOLDER = "@@FIXTURES_URL@@"
BUNDLE_PLACEHOLDER = "@@BUNDLE_URL@@"


def make_venv(directory):
    uv = shutil.which("uv")
    if uv:
        subprocess.run([uv, "venv", "--quiet", "--python", os.environ.get("OTIO_ORACLE_PYTHON", "3.12"), directory], check=True)
        python = os.path.join(directory, "bin", "python")
        if not os.path.exists(python):
            python = os.path.join(directory, "Scripts", "python.exe")
        subprocess.run([uv, "pip", "install", "--quiet", "--python", python, "opentimelineio==" + OTIO_VERSION], check=True)
    else:
        subprocess.run([sys.executable, "-m", "venv", directory], check=True)
        python = os.path.join(directory, "bin", "python")
        if not os.path.exists(python):
            python = os.path.join(directory, "Scripts", "python.exe")
        subprocess.run([python, "-m", "pip", "install", "--quiet", "opentimelineio==" + OTIO_VERSION], check=True)
    return python


def main():
    if os.environ.get("OTIO_PARITY_INNER") != "1":
        directory = tempfile.mkdtemp(prefix="otio-bundles-oracle-")
        try:
            python = make_venv(directory)
            env = dict(os.environ, OTIO_PARITY_INNER="1")
            subprocess.run([python, "-I", os.path.abspath(__file__)], check=True, env=env)
        finally:
            shutil.rmtree(directory, ignore_errors=True)
        return
    generate()


SCENARIOS = {
    "mixed_paths": ["OpenTimelineIO@3xDark.png", LIGHT_ABSOLUTE],
    "missing_if_not_file": ["OpenTimelineIO@3xDark.png", "http://example.com/a.mov", "does_not_exist.mov", LIGHT_ABSOLUTE],
    "all_missing": ["OpenTimelineIO@3xDark.png", LIGHT_ABSOLUTE],
    "http": ["http://example.com/a.mov"],
    "missing_file": ["does_not_exist.mov"],
    "colliding_basename": ["OpenTimelineIO@3xDark.png", "collide/OpenTimelineIO@3xDark.png"],
    "identical_content": ["OpenTimelineIO@3xDark.png", "identical/OpenTimelineIO@3xDark.png"],
    "identical_other_name": ["OpenTimelineIO@3xDark.png", "identical/OpenTimelineIO@3xCopy.png"],
}


def build_input(otio, name, urls):
    timeline = otio.adapters.read_from_file(os.path.join(FIXTURES, "screening_example.otio"))
    for index, clip in enumerate(timeline.find_clips()):
        clip.media_reference = otio.schema.ExternalReference(target_url=urls[index % len(urls)])
    path = os.path.join(INPUTS, name + ".otio")
    otio.adapters.write_to_file(timeline, path)
    return path


def substitute(path):
    with open(path, encoding="utf-8") as handle:
        text = handle.read()
    return text.replace(PLACEHOLDER, FIXTURES_URL)


def load(otio, name):
    return otio.adapters.read_from_string(substitute(os.path.join(INPUTS, name + ".otio")), "otio_json")


def dump(otio, timeline):
    return otio.adapters.write_to_string(timeline, "otio_json")


def write_text(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)


def generate():
    import opentimelineio as otio
    from opentimelineio.adapters import file_bundle_utils as utils

    if otio.__version__ != OTIO_VERSION:
        raise SystemExit("expected opentimelineio %s, found %s" % (OTIO_VERSION, otio.__version__))

    global FIXTURES_URL
    FIXTURES_URL = otio.url_utils.url_from_filepath(FIXTURES)
    shutil.rmtree(EXPECTED, ignore_errors=True)
    shutil.rmtree(INPUTS, ignore_errors=True)
    os.makedirs(EXPECTED)
    os.makedirs(INPUTS)
    os.chdir(FIXTURES)

    for name, urls in SCENARIOS.items():
        build_input(otio, name, urls)
        path = os.path.join(INPUTS, name + ".otio")
        write_text(path, dump(otio, load_raw(otio, path)).replace(FIXTURES_URL, PLACEHOLDER))

    policies = {
        "default": utils.MediaReferencePolicy.ErrorIfNotFile,
        "MissingIfNotFile": utils.MediaReferencePolicy.MissingIfNotFile,
        "AllMissing": utils.MediaReferencePolicy.AllMissing,
    }
    cases = []
    work = tempfile.mkdtemp(prefix="otio-bundles-work-")

    def policy_option(policy_name):
        return {"media_policy": policy_name if policy_name != "default" else "ErrorIfNotFile"}

    def bundle_case(case_id, fmt, scenario, policy_name):
        timeline = load(otio, scenario)
        target = os.path.join(work, case_id + "." + fmt)
        otio.adapters.write_to_file(timeline, target, media_policy=policies[policy_name])
        entry = {
            "id": case_id, "kind": "write", "format": fmt, "input": "inputs/%s.otio" % scenario,
            "options": policy_option(policy_name),
        }
        if fmt == "otioz":
            with zipfile.ZipFile(target) as archive:
                names = archive.namelist()
                content = archive.read("content.otio").decode("utf-8")
                version = archive.read("version.txt").decode("utf-8")
            if scenario == "mixed_paths":
                shutil.copyfile(target, os.path.join(EXPECTED, case_id + ".otioz"))
                entry["python_bundle"] = "expected/%s.otioz" % case_id
        else:
            names = []
            for dirpath, _, files in os.walk(target):
                for file_name in sorted(files):
                    relative = os.path.relpath(os.path.join(dirpath, file_name), target).replace(os.sep, "/")
                    names.append(relative)
            names.sort()
            with open(os.path.join(target, "content.otio"), encoding="utf-8") as handle:
                content = handle.read()
            version = None
        write_text(os.path.join(EXPECTED, case_id + ".content.otio"), content.replace(FIXTURES_URL, PLACEHOLDER))
        entry["expect"] = {"type": "bundle", "entries": names, "content": "expected/%s.content.otio" % case_id, "version": version}
        cases.append(entry)
        return target

    mixed_otiod = None
    for fmt in ("otioz", "otiod"):
        for scenario, policy_name in (("mixed_paths", "default"), ("missing_if_not_file", "MissingIfNotFile"), ("all_missing", "AllMissing")):
            target = bundle_case("write.%s.%s" % (fmt, scenario), fmt, scenario, policy_name)
            if fmt == "otiod" and scenario == "mixed_paths":
                mixed_otiod = target

    for fmt in ("otioz", "otiod"):
        for scenario, python_error in (("http", "NotAFileOnDisk"), ("missing_file", "NotAFileOnDisk"), ("colliding_basename", "OTIOError")):
            timeline = load(otio, scenario)
            target = os.path.join(work, "err-%s-%s.%s" % (fmt, scenario, fmt))
            try:
                otio.adapters.write_to_file(timeline, target)
            except Exception as error:
                raised = type(error).__name__
            else:
                raise SystemExit("expected an error for %s %s" % (fmt, scenario))
            if raised != python_error:
                raise SystemExit("unexpected error type %s for %s" % (raised, scenario))
            cases.append({
                "id": "error.%s.%s" % (fmt, scenario), "kind": "write", "format": fmt,
                "input": "inputs/%s.otio" % scenario, "options": policy_option("default"),
                "expect": {"type": "error", "python": raised},
            })

    for fmt in ("otioz", "otiod"):
        timeline = load(otio, "identical_content")
        target = os.path.join(work, "identical-%s.%s" % (fmt, fmt))
        try:
            otio.adapters.write_to_file(timeline, target)
        except Exception as error:
            raised = type(error).__name__
        else:
            raise SystemExit("expected the identical-content collision to be an error upstream")
        cases.append({
            "id": "deviation.%s.identical_content" % fmt, "kind": "write", "format": fmt,
            "input": "inputs/identical_content.otio", "options": policy_option("default"),
            "expect": {"type": "error", "python": raised},
            "deviation": "OtioSharp stores identical files once instead of refusing a collision between them",
        })

    for fmt in ("otioz", "otiod"):
        bundle_case("deviation.%s.identical_other_name" % fmt, fmt, "identical_other_name", "default")
        cases[-1]["id"] = "deviation.%s.identical_other_name" % fmt
        cases[-1]["deviation"] = "OtioSharp stores files with identical content once, even under different names; the Python adapter stores each"

    for scenario in ("mixed_paths",):
        size = otio.adapters.write_to_file(load(otio, scenario), os.path.join(work, "dry.otioz"), dryrun=True)
        cases.append({
            "id": "dryrun.%s" % scenario, "kind": "dryrun", "format": "otioz", "input": "inputs/%s.otio" % scenario,
            "options": policy_option("default"), "expect": {"type": "size", "size": size},
        })

    absolute = otio.adapters.read_from_file(mixed_otiod, absolute_media_reference_paths=True)
    bundle_url = otio.url_utils.url_from_filepath(mixed_otiod)
    text = dump(otio, absolute)
    if bundle_url not in text:
        raise SystemExit("absolute read did not produce the expected urls")
    write_text(os.path.join(EXPECTED, "read.otiod.absolute.otio"), text.replace(bundle_url, BUNDLE_PLACEHOLDER))
    relative = otio.adapters.read_from_file(mixed_otiod)
    write_text(os.path.join(EXPECTED, "read.otiod.relative.otio"), dump(otio, relative))
    cases.append({
        "id": "read.otiod.relative", "kind": "read", "format": "otiod", "input": "expected/write.otiod.mixed_paths.content.otio",
        "options": {"absolute_media_reference_paths": False},
        "expect": {"type": "otio", "file": "expected/read.otiod.relative.otio"},
    })
    cases.append({
        "id": "read.otiod.absolute", "kind": "read", "format": "otiod", "input": "expected/write.otiod.mixed_paths.content.otio",
        "options": {"absolute_media_reference_paths": True},
        "expect": {"type": "otio", "file": "expected/read.otiod.absolute.otio"},
    })

    awkward_name = "my bundle #1 \u00e9 %41.otiod"
    awkward = os.path.join(work, awkward_name)
    shutil.copytree(mixed_otiod, awkward)
    awkward_url = otio.url_utils.url_from_filepath(awkward)
    awkward_tail = awkward_url[awkward_url.index("/", len("file://")):].split("/")[-1]
    absolute_awkward = otio.adapters.read_from_file(awkward, absolute_media_reference_paths=True)
    awkward_text = dump(otio, absolute_awkward)
    if awkward_url not in awkward_text:
        raise SystemExit("absolute read of the awkward bundle did not produce the expected urls")
    write_text(os.path.join(EXPECTED, "read.otiod.absolute_awkward_name.otio"), awkward_text.replace(awkward_url, BUNDLE_PLACEHOLDER))
    cases.append({
        "id": "read.otiod.absolute_awkward_name", "kind": "read", "format": "otiod", "input": "expected/write.otiod.mixed_paths.content.otio",
        "options": {"absolute_media_reference_paths": True, "bundle_directory": awkward_name},
        "expect": {"type": "otio", "file": "expected/read.otiod.absolute_awkward_name.otio", "bundle_url_tail": awkward_tail, "bundle_url_form": awkward_url.replace(awkward, "{path}")},
    })

    python_zip = os.path.join(EXPECTED, "write.otioz.mixed_paths.otioz")
    result = otio.adapters.read_from_file(python_zip)
    write_text(os.path.join(EXPECTED, "read.otioz.otio"), dump(otio, result))
    cases.append({
        "id": "read.otioz", "kind": "read", "format": "otioz", "input": "expected/write.otioz.mixed_paths.otioz",
        "options": {}, "expect": {"type": "otio", "file": "expected/read.otioz.otio"},
    })

    manifest = {"opentimelineio": OTIO_VERSION, "cases": cases}
    write_text(os.path.join(EXPECTED, "manifest.json"), json.dumps(manifest, indent=2, sort_keys=True) + "\n")
    shutil.rmtree(work, ignore_errors=True)
    print("wrote %d cases" % len(cases))


def load_raw(otio, path):
    return otio.adapters.read_from_file(path)


if __name__ == "__main__":
    main()
