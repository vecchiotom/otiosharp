#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
#
# Regenerates the expected/ outputs with the upstream Python adapter as an oracle.
# It is never run by the test suite. See README.md in this directory.
#
# The sample documents under fixtures/ and the documents and timeline builders below
# are derived from the upstream adapter tests, Copyright Contributors to the
# OpenTimelineIO project, Apache-2.0, plus cases added for this port.

import argparse
import hashlib
import io
import json
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile
import urllib.request

OTIO_VERSION = "0.18.1"
ADAPTER_VERSION = "1.0.0"
ADAPTER_COMMIT = "09e76ab1505805563e1210c6f265325b9a2ce242"
ADAPTER_SDIST_SHA256 = "78919c194f078f57ce9a6464c1c607a494499aaab3d8c35159ce5e71d5fcd235"
HERE = os.path.dirname(os.path.abspath(__file__))
FIXTURES = os.path.join(HERE, "fixtures")
INLINE = os.path.join(FIXTURES, "inline")
EXPECTED = os.path.join(HERE, "expected")


def run(command, **kwargs):
    subprocess.run(command, check=True, **kwargs)


def make_venv(directory):
    uv = shutil.which("uv")
    packages = ["opentimelineio==" + OTIO_VERSION, "otio-fcpx-xml-adapter==" + ADAPTER_VERSION]
    if uv:
        run([uv, "venv", "--quiet", "--python", os.environ.get("OTIO_ORACLE_PYTHON", "3.12"), directory])
        python = os.path.join(directory, "bin", "python")
        run([uv, "pip", "install", "--quiet", "--python", python] + packages)
    else:
        run([sys.executable, "-m", "venv", directory])
        python = os.path.join(directory, "bin", "python")
        run([python, "-m", "pip", "install", "--quiet"] + packages)
    return python


def refresh_fixtures():
    url = "https://pypi.org/pypi/otio-fcpx-xml-adapter/%s/json" % ADAPTER_VERSION
    with urllib.request.urlopen(url) as response:
        release = json.load(response)
    sdist = next(f for f in release["urls"] if f["packagetype"] == "sdist")
    with urllib.request.urlopen(sdist["url"]) as response:
        data = response.read()
    digest = hashlib.sha256(data).hexdigest()
    if digest != sdist["digests"]["sha256"] or digest != ADAPTER_SDIST_SHA256:
        raise SystemExit("sdist checksum mismatch")
    prefix = "otio_fcpx_xml_adapter-%s/tests/sample_data/" % ADAPTER_VERSION
    with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as archive:
        for member in archive.getmembers():
            if member.isfile() and member.name.startswith(prefix):
                with open(os.path.join(FIXTURES, os.path.basename(member.name)), "wb") as out:
                    out.write(archive.extractfile(member).read())
    print("fixtures refreshed from the otio-fcpx-xml-adapter %s sdist" % ADAPTER_VERSION)


UPSTREAM_FIXTURES = [
    "fcpx_library.fcpxml",
    "fcpx_example.fcpxml",
    "fcpx_event.fcpxml",
    "fcpx_project.fcpxml",
    "fcpx_clips.fcpxml",
]


def document(resources, body, version="1.8"):
    return (
        '<?xml version="1.0" encoding="UTF-8"?>\n<!DOCTYPE fcpxml>\n'
        '<fcpxml version="%s">\n%s\n%s\n</fcpxml>\n' % (version, resources, body)
    )


RES25 = (
    '<resources>\n'
    '<format id="r1" name="FFVideoFormat1080p25" frameDuration="1/25s" width="1920" height="1080"/>\n'
    '<asset id="r2" name="A" src="file:///media/A.mov" start="0s" duration="500/25s" hasVideo="1" hasAudio="1" format="r1"/>\n'
    '<asset id="r3" name="B" src="file:///media/B.mov" start="25s" duration="250/25s" hasVideo="1" hasAudio="1" format="r1"/>\n'
    '<asset id="r4" name="Music" src="file:///media/music.wav" start="0s" duration="1000/25s" hasVideo="0" hasAudio="1" format="r1"><metadata><md key="x" value="y"/></metadata></asset>\n'
    '<asset id="r5" name="Bare" src="file:///media/bare.wav" start="0s" duration="10s" hasVideo="0" hasAudio="1" format="r1"/>\n'
    '<asset id="r6" name="Nosrc" start="0s" duration="10s" format="r1"/>\n'
    '<media id="r7" name="Compound"><sequence format="r1" duration="5s"><spine>'
    '<asset-clip name="A" ref="r2" offset="0s" duration="2s" start="1s" format="r1"/>'
    '<asset-clip name="B" ref="r3" offset="2s" duration="3s" start="26s" format="r1"/>'
    '</spine></sequence></media>\n'
    '</resources>'
)

RES30 = (
    '<resources>\n'
    '<format id="r1" frameDuration="100/3000s"/>\n'
    '<format id="r9" frameDuration="1001/30000s"/>\n'
    '<asset id="r2" name="A" src="file:///media/A.mov" start="0s" duration="300/30s" hasVideo="1" format="r1"/>\n'
    '<asset id="r3" name="D" src="file:///media/D.mov" start="0s" duration="3003/30000s" hasVideo="1" format="r9"/>\n'
    '</resources>'
)


def project(spine, duration="20s", fmt="r1", name="P"):
    return '<project name="%s"><sequence format="%s" duration="%s"><spine>%s</spine></sequence></project>' % (
        name, fmt, duration, spine)


def asset_clip(name, ref, offset, duration, start=None, extra="", lane=None, fmt="r1"):
    attributes = 'name="%s" ref="%s" offset="%s" duration="%s" format="%s"' % (name, ref, offset, duration, fmt)
    if start:
        attributes += ' start="%s"' % start
    if lane:
        attributes += ' lane="%s"' % lane
    return "<asset-clip %s>%s</asset-clip>" % (attributes, extra) if extra else "<asset-clip %s/>" % attributes


INLINE_READS = {
    "spine_cuts": document(RES25, project(
        asset_clip("A", "r2", "0s", "4s", "1s") + '<gap name="Gap" offset="4s" duration="2s" start="3600s"/>' +
        asset_clip("B", "r3", "6s", "3s", "26s"))),
    "spine_cuts_2997": document(RES30, project(
        asset_clip("D", "r3", "0s", "3003/30000s", fmt="r9") + asset_clip("A", "r2", "3003/30000s", "2s"), fmt="r9")),
    "spine_cuts_30": document(RES30, project(asset_clip("A", "r2", "0s", "4s") + asset_clip("A", "r2", "4s", "2s", "1s"))),
    "connected_video": document(RES25, project(
        asset_clip("A", "r2", "0s", "8s", "2s", extra=asset_clip("B", "r3", "4s", "2s", "26s", lane="1")) +
        asset_clip("B", "r3", "8s", "3s", "25s"))),
    "connected_audio": document(RES25, project(
        asset_clip("A", "r2", "0s", "8s", "2s", extra=asset_clip("Music", "r4", "3s", "2s", "0s", lane="-1")))),
    "connected_bare_audio": document(RES25, project(
        asset_clip("A", "r2", "0s", "8s", "2s", extra=asset_clip("Bare", "r5", "3s", "2s", "0s", lane="-1")))),
    "nested_spine_lane": document(RES25, project(
        '<asset-clip name="A" ref="r2" offset="0s" duration="8s" start="2s" format="r1">'
        '<spine lane="1" offset="3s">' + asset_clip("B", "r3", "3s", "1s", "26s", fmt="r1") + '</spine></asset-clip>')),
    "markers_colors": document(RES25, project(
        '<asset-clip name="A" ref="r2" offset="0s" duration="4s" start="1s" format="r1">'
        '<marker start="1s" duration="1/25s" value="plain"/>'
        '<marker start="2s" duration="1/25s" value="todo" completed="0"/>'
        '<marker start="3s" duration="1/25s" value="done" completed="1"/>'
        '<marker start="3s" duration="1/25s" completed=""/>'
        '</asset-clip>')),
    "ref_clip_compound": document(RES25, project(
        '<ref-clip name="Compound" ref="r7" offset="0s" duration="5s" start="0s"/>' +
        '<ref-clip name="Compound" ref="r7" offset="5s" duration="2s" start="1s" srcEnable="audio"/>', duration="7s")),
    "missing_src": document(RES25, project(asset_clip("Nosrc", "r6", "0s", "2s"))),
    "video_audio_clip": document(RES25, project(
        '<clip name="A" offset="0s" duration="4s" start="1s">'
        '<video offset="0s" ref="r2" duration="20s"/>'
        '<clip name="A" offset="0s" duration="4s" lane="-1"><gap name="Gap" offset="0s" duration="20s">'
        '<audio offset="0s" ref="r2" duration="20s" lane="-1"/></gap></clip>'
        '</clip>')),
    "clips_container": document(RES25, asset_clip("A", "r2", "0s", "4s") + asset_clip("B", "r3", "0s", "3s", "26s") +
                                '<ref-clip name="Compound" ref="r7" duration="5s"/>'),
    "event_two_projects": document(RES25, '<event name="Evt">' + project(asset_clip("A", "r2", "0s", "4s"), name="P1") +
                                   project(asset_clip("B", "r3", "0s", "3s"), name="P2") + '</event>'),
    "event_asset_clip_metadata": document(RES25, '<event name="Evt">' +
                                          '<asset-clip name="A" ref="r2" duration="20s" format="r1"><note>a note</note>'
                                          '<keyword start="0s" duration="1s" value="kw"/><metadata><md key="k" value="v"/>'
                                          '<md key="k2" value="v2"/></metadata></asset-clip>' +
                                          project(asset_clip("A", "r2", "0s", "4s")) + '</event>'),
    "library_first_event": document(RES25, '<library location="file:///lib"><event name="E1">' +
                                    project(asset_clip("A", "r2", "0s", "4s"), name="P1") + '</event>'
                                    '<event name="E2">' + project(asset_clip("B", "r3", "0s", "3s"), name="P2") +
                                    '</event></library>'),
    "unnamed_project": document(RES25, '<project><sequence format="r1" duration="4s"><spine>' +
                                asset_clip("A", "r2", "0s", "4s") + '</spine></sequence></project>'),
    "version_1_10_header": document(RES25, project(asset_clip("A", "r2", "0s", "4s")), version="1.10"),
    "two_lanes_sorted_as_strings": document(RES25, project(
        asset_clip("A", "r2", "0s", "16s", "0s",
                   extra=asset_clip("B", "r3", "1s", "1s", "26s", lane="10") + asset_clip("B", "r3", "2s", "1s", "26s", lane="2")))),
    "empty_fcpxml": document("", ""),
    "error_missing_format": document('<resources/>', project(asset_clip("A", "r2", "0s", "4s"))),
    "error_missing_asset": document(RES25, project(asset_clip("A", "r99", "0s", "4s"))),
    "error_bad_time": document(RES25, project(asset_clip("A", "r2", "abc", "4s"))),
    "error_zero_denominator": document(RES25, project(asset_clip("A", "r2", "0s", "4/0s"))),
    "error_marker_completed": document(RES25, project(
        '<asset-clip name="A" ref="r2" offset="0s" duration="4s" format="r1"><marker start="0s" duration="1/25s" value="m" completed="2"/></asset-clip>')),
    "error_no_clip_name": document(RES25, project('<asset-clip ref="r2" offset="0s" duration="4s" format="r1"/>')),
    "error_no_sequence": document(RES25, '<project name="P"/>'),
    "error_frame_duration": document(
        RES25.replace('frameDuration="1/25s"', 'frameDuration="25s"'), project(asset_clip("A", "r2", "0s", "4s"))),
    "error_orphan_video": document(RES25, project('<video ref="r2" offset="0s" duration="4s"/>')),
    "error_unknown_compound": document(RES25, project('<ref-clip name="X" ref="r99" offset="0s" duration="4s"/>')),
}


def timeline_builders(otio):
    RT = otio.opentime.RationalTime
    TR = otio.opentime.TimeRange
    schema = otio.schema

    def ext(url, start=0, duration=100, rate=24, metadata=None):
        reference = schema.ExternalReference(
            target_url=url, available_range=TR(RT(start, rate), RT(duration, rate)))
        if metadata:
            reference.metadata.update(metadata)
        return reference

    def clip(name, url, start, duration, rate=24, available=(0, 1000), metadata=None):
        return schema.Clip(
            name=name,
            media_reference=ext(url, available[0], available[1], rate, metadata),
            source_range=TR(RT(start, rate), RT(duration, rate)))

    def gap(duration, rate=24):
        return schema.Gap(source_range=TR(RT(0, rate), RT(duration, rate)))

    def track(kind, *children):
        result = schema.Track(name="", kind=kind)
        for child in children:
            result.append(child)
        return result

    def timeline(name, *tracks):
        result = schema.Timeline(name=name)
        for item in tracks:
            result.tracks.append(item)
        return result

    video = schema.TrackKind.Video
    audio = schema.TrackKind.Audio
    cases = {}

    cases["video_cuts"] = lambda: timeline("cuts", track(
        video, clip("A", "file:///media/A.mov", 10, 20), gap(10), clip("B", "file:///media/B.mov", 0, 30)))
    for rate, label in ((25, "25"), (30, "30"), (29.97, "2997"), (60, "60"), (50, "50"), (59.94, "5994"), (23.98, "2398")):
        cases["video_cuts_" + label] = (lambda r: lambda: timeline("cuts", track(
            video, clip("A", "file:///media/A.mov", 10, 20, rate=r), clip("B", "file:///media/B.mov", 0, 30, rate=r))))(rate)
    cases["video_audio"] = lambda: timeline("va", track(video, clip("A", "file:///media/A.mov", 10, 40)),
                                            track(audio, clip("A", "file:///media/A.mov", 10, 40)))
    cases["two_audio_tracks"] = lambda: timeline("aa", track(video, clip("A", "file:///media/A.mov", 0, 48)),
                                                 track(audio, clip("M", "file:///media/M.wav", 0, 24)),
                                                 track(audio, clip("N", "file:///media/N.wav", 0, 24)))
    cases["connected_video"] = lambda: timeline("conn", track(
        video, clip("A", "file:///media/A.mov", 0, 48), clip("B", "file:///media/B.mov", 0, 48)),
        track(video, gap(24), clip("C", "file:///media/C.mov", 5, 12)))
    cases["connected_on_second_clip"] = lambda: timeline("conn2", track(
        video, clip("A", "file:///media/A.mov", 0, 48), clip("B", "file:///media/B.mov", 10, 48)),
        track(video, gap(60), clip("C", "file:///media/C.mov", 5, 12)))
    cases["audio_over_video"] = lambda: timeline("av", track(
        video, clip("A", "file:///media/A.mov", 0, 48), clip("B", "file:///media/B.mov", 0, 48)),
        track(audio, gap(60), clip("M", "file:///media/M.wav", 0, 12)))
    cases["markers"] = lambda: timeline("markers", track(video, _with_markers(otio, clip("A", "file:///media/A.mov", 0, 48))))
    cases["compound"] = lambda: timeline("comp", track(
        video, _stack(otio, "Inner", clip("A", "file:///media/A.mov", 0, 24), clip("B", "file:///media/B.mov", 0, 24)),
        clip("C", "file:///media/C.mov", 0, 12)))
    cases["compound_unnamed_twice"] = lambda: timeline("comp2", track(
        video, _stack(otio, "", clip("A", "file:///media/A.mov", 0, 24)),
        _stack(otio, "", clip("B", "file:///media/B.mov", 0, 24))))
    cases["compound_audio_track"] = lambda: timeline("comp3", track(video, clip("C", "file:///media/C.mov", 0, 48)),
                                                     track(audio, _stack(otio, "AudioInner", clip("A", "file:///media/A.wav", 0, 24))))
    cases["metadata_note_keywords"] = lambda: timeline("meta", track(video, clip(
        "A", "file:///media/A.mov", 0, 24, metadata={"fcpx": {
            "note": "hello",
            "keywords": [{"start": "0s", "duration": "1s", "value": "kw"}],
            "metadata": [{"com.apple.proapps.studio.reel": "R1"}]}})))
    cases["metadata_empty_list"] = lambda: timeline("meta2", track(video, clip(
        "A", "file:///media/A.mov", 0, 24, metadata={"fcpx": {"metadata": []}})))
    cases["same_url_twice"] = lambda: timeline("twice", track(
        video, clip("A", "file:///media/A.mov", 0, 24), clip("A", "file:///media/A.mov", 30, 24)))
    cases["missing_reference"] = lambda: timeline("missing", track(video, schema.Clip(
        name="Gone", source_range=TR(RT(0, 24), RT(24, 24)))))
    cases["uid_metadata"] = lambda: _with_uid(otio, timeline("uid", track(video, clip("A", "file:///media/A.mov", 0, 24))))
    cases["unnamed_timeline"] = lambda: timeline("", track(video, clip("A", "file:///media/A.mov", 0, 24)))
    cases["collection_two_timelines"] = lambda: _collection(otio, "Evt", [
        timeline("T1", track(video, clip("A", "file:///media/A.mov", 0, 24))),
        timeline("T2", track(video, clip("B", "file:///media/B.mov", 0, 24)))])
    cases["collection_one_timeline"] = lambda: _collection(otio, "Evt", [
        timeline("T1", track(video, clip("A", "file:///media/A.mov", 0, 24)))])
    cases["collection_clips_and_stack"] = lambda: _collection(otio, "Clips", [
        clip("A", "file:///media/A.mov", 0, 24), _stack(otio, "Inner", clip("B", "file:///media/B.mov", 0, 24))])
    cases["empty_timeline"] = lambda: timeline("empty")
    cases["rate_mix"] = lambda: timeline("mix", track(
        video, clip("A", "file:///media/A.mov", 10, 20, rate=24), clip("B", "file:///media/B.mov", 0, 30, rate=24)),
        track(audio, clip("M", "file:///media/M.wav", 0, 100, rate=48000, available=(0, 480000))))
    cases["url_with_spaces_and_quotes"] = lambda: timeline("quote", track(
        video, clip("A", 'file:///media/with space/A "q".mov', 0, 24)))
    cases["unicode_names"] = lambda: timeline("tést ☃", track(video, clip(
        "clíp ☃ &amp; <b>", "file:///media/é.mov", 0, 24)))
    cases["name_with_apostrophe"] = lambda: timeline("apos", track(video, clip("it's", "file:///media/A.mov", 0, 24)))
    cases["connected_beyond_spine"] = lambda: timeline("beyond", track(
        video, clip("A", "file:///media/A.mov", 0, 24)), track(video, gap(48), clip("C", "file:///media/C.mov", 0, 12)))
    cases["audio_only_timeline"] = lambda: timeline("audio only", track(audio, clip("M", "file:///media/M.wav", 0, 24)))
    cases["generator_reference"] = lambda: timeline("gen", track(video, schema.Clip(
        name="G", media_reference=schema.GeneratorReference(generator_kind="bars"),
        source_range=TR(RT(0, 24), RT(24, 24)))))
    cases["no_source_range"] = lambda: timeline("nosr", track(video, schema.Clip(
        name="NS", media_reference=ext("file:///media/A.mov", 0, 100))))
    cases["transition"] = lambda: timeline("trans", track(
        video, clip("A", "file:///media/A.mov", 0, 48), _transition(otio), clip("B", "file:///media/B.mov", 0, 48)))
    cases["time_effect"] = lambda: timeline("fx", track(video, _with_effect(otio, clip("A", "file:///media/A.mov", 0, 48))))
    cases["disabled_clip"] = lambda: timeline("off", track(video, _disabled(clip("A", "file:///media/A.mov", 0, 48))))
    cases["subtitle_track"] = lambda: timeline("sub", track(video, clip("A", "file:///media/A.mov", 0, 24)),
                                               track("Subtitle", clip("S", "file:///media/S.srt", 0, 24)))
    cases["rate_23976"] = lambda: timeline("odd", track(
        video, clip("A", "file:///media/A.mov", 0, 24, rate=23.976023976023978)))
    cases["marker_other_colors"] = lambda: timeline("colors", track(video, _with_markers(
        otio, clip("A", "file:///media/A.mov", 0, 48), ("RED", "GREEN", "BLUE", "PURPLE", "PINK"))))
    return cases


def _with_markers(otio, item, colors=("RED", "GREEN", "PURPLE")):
    RT = otio.opentime.RationalTime
    TR = otio.opentime.TimeRange
    for index, color in enumerate(colors):
        item.markers.append(otio.schema.Marker(
            name="marker %d" % index, color=color, marked_range=TR(RT(index * 4, 24), RT(2, 24))))
    return item


def _stack(otio, name, *clips):
    RT = otio.opentime.RationalTime
    TR = otio.opentime.TimeRange
    inner = otio.schema.Track(name="", kind=otio.schema.TrackKind.Video)
    for item in clips:
        inner.append(item)
    stack = otio.schema.Stack(name=name, source_range=TR(RT(0, 24), RT(24, 24)))
    stack.append(inner)
    return stack


def _with_uid(otio, timeline):
    timeline.metadata["fcpx"] = {"uid": "UID-1"}
    return timeline


def _collection(otio, name, children):
    result = otio.schema.SerializableCollection(name=name)
    for child in children:
        result.append(child)
    return result


def _transition(otio):
    RT = otio.opentime.RationalTime
    return otio.schema.Transition(name="dissolve", transition_type="SMPTE_Dissolve",
                                  in_offset=RT(6, 24), out_offset=RT(6, 24))


def _with_effect(otio, item):
    item.effects.append(otio.schema.LinearTimeWarp(name="slow", time_scalar=0.5))
    return item


def _disabled(item):
    item.enabled = False
    return item


def summarize(error):
    return {"python": type(error).__name__, "message": str(error)[:200]}


def child_main(output_directory):
    import xml.etree.ElementTree
    sys.modules["xml.etree.cElementTree"] = xml.etree.ElementTree
    import opentimelineio as otio
    import otio_fcpx_xml_adapter  # noqa: F401

    if shutil.which("ffprobe"):
        raise SystemExit("ffprobe is on PATH; the oracle must not shell out to it")

    expected = os.path.join(output_directory, "expected")
    inline = os.path.join(output_directory, "fixtures", "inline")
    for directory in (os.path.join(expected, "read"), os.path.join(expected, "write"), inline):
        shutil.rmtree(directory, ignore_errors=True)
        os.makedirs(directory)

    cases = []

    def to_json(value):
        return otio.adapters.write_to_string(value, "otio_json")

    def read_case(case_id, relative_input, text, options):
        entry = {"id": "read." + case_id, "kind": "read", "input": relative_input, "options": options}
        try:
            result = otio.adapters.read_from_string(text, "fcpx_xml")
        except Exception as error:
            entry["expect"] = dict(summarize(error), type="error")
        else:
            if result is None:
                entry["expect"] = {"type": "none"}
            else:
                path = "expected/read/%s.otio" % case_id
                with open(os.path.join(output_directory, path), "w", encoding="utf-8") as out:
                    out.write(to_json(result))
                entry["expect"] = {"type": "otio", "file": path, "schema": result.schema_name()}
        cases.append(entry)

    for name in UPSTREAM_FIXTURES:
        with open(os.path.join(output_directory, "fixtures", name), encoding="utf-8") as source:
            text = source.read()
        read_case(os.path.splitext(name)[0], "fixtures/" + name, text, {"unsupported": "drop"})

    for case_id, text in INLINE_READS.items():
        relative = "fixtures/inline/%s.fcpxml" % case_id
        with open(os.path.join(output_directory, relative), "w", encoding="utf-8", newline="\n") as out:
            out.write(text)
        read_case(case_id, relative, text, {"unsupported": "refuse"})

    def write_case(case_id, value):
        relative = "expected/write/%s.input.otio" % case_id
        with open(os.path.join(output_directory, relative), "w", encoding="utf-8") as out:
            out.write(to_json(value))
        entry = {"id": "write." + case_id, "kind": "write", "input": relative, "options": {}}
        try:
            xml_text = otio.adapters.write_to_string(value, "fcpx_xml")
        except Exception as error:
            entry["expect"] = dict(summarize(error), type="error")
        else:
            path = "expected/write/%s.fcpxml" % case_id
            with open(os.path.join(output_directory, path), "w", encoding="utf-8", newline="\n") as out:
                out.write(xml_text)
            entry["expect"] = {"type": "xml", "file": path}
        cases.append(entry)

    for entry in [c for c in cases if c["kind"] == "read" and c["expect"]["type"] == "otio"]:
        source = entry["expect"]["file"]
        with open(os.path.join(output_directory, source), encoding="utf-8") as handle:
            value = otio.adapters.read_from_string(handle.read(), "otio_json")
        write_case("roundtrip_" + entry["id"][len("read."):], value)

    for case_id, builder in timeline_builders(otio).items():
        write_case(case_id, builder())

    cases.sort(key=lambda c: c["id"])
    manifest = {
        "oracle": {"opentimelineio": otio.__version__ if hasattr(otio, "__version__") else OTIO_VERSION,
                   "otio-fcpx-xml-adapter": ADAPTER_VERSION, "adapter_commit": ADAPTER_COMMIT},
        "cases": cases,
    }
    with open(os.path.join(expected, "manifest.json"), "w", encoding="utf-8") as out:
        json.dump(manifest, out, indent=2, sort_keys=True)
        out.write("\n")
    print("wrote %d cases" % len(cases))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--refresh-fixtures", action="store_true")
    parser.add_argument("--child", action="store_true")
    arguments = parser.parse_args()
    if arguments.child:
        child_main(HERE)
        return
    if arguments.refresh_fixtures:
        refresh_fixtures()
    scratch = tempfile.mkdtemp(prefix="fcpx-oracle-")
    try:
        python = make_venv(os.path.join(scratch, "venv"))
        environment = {"PATH": os.path.dirname(python), "HOME": scratch, "PYTHONHASHSEED": "0", "TZ": "UTC"}
        run([python, "-I", os.path.abspath(__file__), "--child"], env=environment)
    finally:
        shutil.rmtree(scratch, ignore_errors=True)


if __name__ == "__main__":
    main()
