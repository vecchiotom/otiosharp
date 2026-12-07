#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
#
# Regenerates tests/Parity/expected/ with the upstream Python adapter as an oracle.
# It is never run by the test suite. See tests/Parity/README.md.
#
# The test-case inputs written below (the EDL strings and the timeline builders) are
# transcribed from the upstream adapter tests, Copyright Contributors to the OpenTimelineIO
# project, Apache-2.0, plus cases added for this port.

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
HERE = os.path.dirname(os.path.abspath(__file__))
FIXTURES = os.path.join(HERE, "fixtures")
EXPECTED = os.path.join(HERE, "expected")


def run(command, **kwargs):
    subprocess.run(command, check=True, **kwargs)


def make_venv(directory):
    uv = shutil.which("uv")
    if uv:
        run([uv, "venv", "--quiet", "--python", os.environ.get("OTIO_ORACLE_PYTHON", "3.12"), directory])
        python = os.path.join(directory, "bin", "python")
        if not os.path.exists(python):
            python = os.path.join(directory, "Scripts", "python.exe")
        run([uv, "pip", "install", "--quiet", "--python", python,
             "opentimelineio==" + OTIO_VERSION, "otio-cmx3600-adapter==" + ADAPTER_VERSION])
    else:
        run([sys.executable, "-m", "venv", directory])
        python = os.path.join(directory, "bin", "python")
        if not os.path.exists(python):
            python = os.path.join(directory, "Scripts", "python.exe")
        run([python, "-m", "pip", "install", "--quiet",
             "opentimelineio==" + OTIO_VERSION, "otio-cmx3600-adapter==" + ADAPTER_VERSION])
    return python


def refresh_fixtures():
    url = "https://pypi.org/pypi/otio-cmx3600-adapter/%s/json" % ADAPTER_VERSION
    with urllib.request.urlopen(url) as response:
        release = json.load(response)
    sdist = next(f for f in release["urls"] if f["packagetype"] == "sdist")
    with urllib.request.urlopen(sdist["url"]) as response:
        data = response.read()
    if hashlib.sha256(data).hexdigest() != sdist["digests"]["sha256"]:
        raise SystemExit("sdist checksum mismatch")
    prefix = "otio_cmx3600_adapter-%s/tests/sample_data/" % ADAPTER_VERSION
    with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as archive:
        for member in archive.getmembers():
            if member.isfile() and member.name.startswith(prefix):
                name = os.path.basename(member.name)
                with open(os.path.join(FIXTURES, name), "wb") as out:
                    out.write(archive.extractfile(member).read())
    print("fixtures refreshed from the otio-cmx3600-adapter %s sdist" % ADAPTER_VERSION)


INLINE_READS = {
    "tab_and_space_delimiters": (
        24, False,
        "001  Z10 V  C\t\t01:00:04:05 01:00:05:12 00:59:53:11 00:59:54:18"),
    "imagesequence_sequence": (
        24, False,
        "TITLE: Image Sequence Write\n\n"
        "001  myimages V     C        01:00:01:00 01:00:02:12 00:00:00:00 00:00:01:12\n"
        "* FROM CLIP NAME:  my_image_sequence\n"
        "* FROM CLIP: /media/path/my_image_sequence.[1025-1060].ext\n"
        "* OTIO TRUNCATED REEL NAME FROM: my_image_sequence.[1025-1060].ext\n"),
    "imagesequence_single_frame_name": (
        24, False,
        "TITLE: Image Sequence Write\n\n"
        "001  myimages V     C        01:00:01:00 01:00:02:12 00:00:00:00 00:00:01:12\n"
        "* FROM CLIP NAME:  my_image_sequence\n"
        "* FROM CLIP: /media/path/my_image_file.1025.ext\n"
        "* OTIO TRUNCATED REEL NAME FROM: my_image_file.1025.ext\n"),
    "imagesequence_single_bracket": (
        24, False,
        "TITLE: Image Sequence Write\n\n"
        "001  myimages V     C        01:00:01:00 01:00:02:12 00:00:00:00 00:00:01:12\n"
        "* FROM CLIP NAME:  my_image_sequence\n"
        "* FROM CLIP: /media/path/my_image_file.[1025].ext\n"
        "* OTIO TRUNCATED REEL NAME FROM: my_image_file.[1025].ext\n"),
    "imagesequence_unnamed": (
        24, False,
        "001  myimages V     C        01:00:01:00 01:00:02:12 00:00:00:00 00:00:01:12\n"
        "* FROM CLIP: /media/path/my_image_sequence.[1025-1060].ext\n"),
    "cdl_premiere_commas": (
        24, False,
        "TITLE: Sequence 01\n"
        "FCM: NON-DROP FRAME\n\n"
        "000001  A006C014_1701069O V     C        04:34:41:13 04:34:41:16 00:00:00:00 00:00:00:03\n"
        "* FROM CLIP NAME: A006C014_1701069O_LOG_NO_LUT.mov\n"
        "* ASC_SOP: (1.1549, 1.1469, 1.1422000000000001)(-0.067799999999999999, -0.055500000000000001, -0.032300000000000002)(1.1325000000000001, 1.1351, 1.1221000000000001)\n"
        "* ASC_SAT: 1.2988\n"),
    "cdl_round_trip": (
        24, False,
        "TITLE: Example_Screening.01\n\n"
        "001  AX       V     C        01:00:04:05 01:00:05:12 00:00:00:00 00:00:01:07\n"
        "* FROM CLIP NAME:  ZZ100_501 (LAY3)\n"
        "*ASC_SOP (0.1 0.2 0.3) (1.0 -0.0122 0.0305) (1.0 0.0 1.0)\n"
        "*ASC_SAT 0.9\n"
        "* SOURCE FILE: ZZ100_501.LAY3.01\n"),
    "dissolve_odd_frame_count": (
        24, False,
        "1 CLPA V C     00:00:04:17 00:00:07:02 00:00:00:00 00:00:02:09\n"
        "2 CLPA V C     00:00:07:02 00:00:07:02 00:00:02:09 00:00:02:09\n"
        "2 CLPB V D 027 00:00:06:18 00:00:07:21 00:00:02:09 00:00:03:12\n"
        "3 CLPB V C     00:00:07:21 00:00:15:21 00:00:03:12 00:00:11:12\n"),
    "fade_to_black": (
        24, False,
        "1 CLPA V C     00:00:03:18 00:00:12:15 00:00:00:00 00:00:08:21\n"
        "2 CLPA V C     00:00:12:15 00:00:12:15 00:00:08:21 00:00:08:21\n"
        "2 BL   V D 024 00:00:00:00 00:00:01:00 00:00:08:21 00:00:09:21\n"),
    "generators": (
        24, False,
        "1 BL V C 00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "2 BLACK V C 00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"
        "3 BARS V C 00:00:00:00 00:00:01:00 00:00:02:00 00:00:03:00\n"),
    "frame_cut_points": (
        24, False,
        "1 CLPA V C     113 170 0 57\n"
        "2 CLPA V C     170 170 57 57\n"
        "2 CLPB V D 027 162 189 57 84\n"
        "3 CLPB V C     189 381 84 276\n"),
    "reels_round_trip": (
        24, False,
        "TITLE: Reels_Example.01\n\n"
        "001  ZZ100_50 V     C        01:00:04:05 01:00:05:12 00:59:53:11 00:59:54:18\n"
        "* FROM CLIP NAME:  take_1\n"
        "* FROM FILE: S:/path/to/ZZ100_501.take_1.0001.exr\n"
        "002  ZZ100_50 V     C        01:00:06:13 01:00:08:15 00:59:54:18 00:59:56:20\n"
        "* FROM CLIP NAME:  take_2\n"
        "* FROM FILE: S:/path/to/ZZ100_502A.take_2.0101.exr\n"),
    "style_check_input": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:00:05 00:00:00:00 00:00:00:05\n"),
    "dropframe_2997": (
        30000 / 1001, False,
        "TITLE: Drop Frame\n"
        "FCM: DROP FRAME\n\n"
        "001  AX       V     C        01:00:00;00 01:00:10;00 01:00:00;00 01:00:10;00\n"
        "* FROM CLIP NAME:  df_one\n"
        "002  AX       V     C        01:00:59;28 01:01:00;02 01:00:10;00 01:00:10;02\n"
        "* FROM CLIP NAME:  df_minute_boundary\n"
        "003  AX       V     C        01:09:59;28 01:10:00;00 01:00:10;02 01:00:10;04\n"
        "* FROM CLIP NAME:  df_tenth_minute\n"),
    "dropframe_5994": (
        60000 / 1001, False,
        "TITLE: Drop Frame 59.94\n"
        "FCM: DROP FRAME\n\n"
        "001  AX       V     C        01:00:00;00 01:00:01;10 00:00:00;00 00:00:01;10\n"
        "* FROM CLIP NAME:  df60\n"
        "002  AX       V     C        01:00:59;58 01:01:00;04 00:00:01;10 00:00:01;12\n"),
    "dropframe_mixed_separators": (
        30000 / 1001, False,
        "001  AX       V     C        01:00:00:00 01:00:10:00 01:00:00;00 01:00:10;00\n"),
    "nondrop_2997_frames": (
        30000 / 1001, False,
        "001  AX       V     C        1800 1900 0 100\n"),
    "ntsc_nondrop_2398": (
        24000 / 1001, False,
        "001  AX       V     C        01:00:00:00 01:00:10:00 00:00:00:00 00:00:10:00\n"),
    "split_audio_delay": (
        24, False,
        "SPLIT: AUDIO DELAY 00:00:00:10\n"
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "001  AX       A     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "* FROM CLIP NAME:  split clip\n"),
    "split_both_delays": (
        24, False,
        "SPLIT: AUDIO DELAY 00:00:00:10 VIDEO DELAY 00:00:00:05\n"
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "001  AX       A     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"),
    "split_no_delay": (
        24, False,
        "SPLIT: \n"
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "001  AX       A     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"),
    "channels": (
        24, False,
        "001  R1 AA/V  C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "002  R2 B     C        00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"
        "003  R3 A2/V  C        00:00:00:00 00:00:01:00 00:00:02:00 00:00:03:00\n"
        "004  R4 AA     C        00:00:00:00 00:00:01:00 00:00:03:00 00:00:04:00\n"
        "005  R5 A      C        00:00:00:00 00:00:01:00 00:00:04:00 00:00:05:00\n"
        "006  R6 NONE   C        00:00:00:00 00:00:01:00 00:00:05:00 00:00:06:00\n"),
    "channels_with_dissolve": (
        24, False,
        "001  R1 AA/V  C        00:00:00:00 00:00:02:00 00:00:00:00 00:00:02:00\n"
        "002  R1 AA/V  C        00:00:02:00 00:00:02:00 00:00:02:00 00:00:02:00\n"
        "002  R2 AA/V  D 012    00:00:00:00 00:00:02:00 00:00:02:00 00:00:04:00\n"),
    "locators": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:05:00 00:00:00:00 00:00:05:00\n"
        "* FROM CLIP NAME:  with markers\n"
        "* LOC: 00:00:01:00 RED     First marker\n"
        "* LOC: 00:00:02:00 blue    lower case colour\n"
        "* LOC: 00:00:03:00 MAGENTA\n"
        "* LOC: 00:00:03:12 NOTACOLOR odd colour\n"
        "* LOC: 00:00:04:00\n"
        "* LOC: not a locator\n"),
    "cdl_variants": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "*ASC_SOP (1.0 1.0 1.0) (0.0 0.0 0.0) (1.0 1.0 1.0)\n"
        "002  AX       V     C        00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"
        "*ASC_SAT 0.5\n"
        "003  AX       V     C        00:00:00:00 00:00:01:00 00:00:02:00 00:00:03:00\n"
        "*ASC_SOP (0.9, 1, 1.1) (-0.01, 0.02, +0.03) (1.2 1.3 1.4)\n"
        "*ASC_SAT 1.1\n"),
    "cdl_invalid_sop": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "*ASC_SOP (1.0 1.0) (0.0 0.0 0.0)\n"),
    "m2_variants": (
        24, False,
        "001  AX       V     C        01:00:00:00 01:00:02:00 00:00:00:00 00:00:01:00\n"
        "M2   AX       048.0                01:00:00:00\n"
        "* FROM CLIP NAME:  fast\n"
        "002  AX       V     C        01:00:02:00 01:00:03:00 00:00:01:00 00:00:03:00\n"
        "M2   AX       012.0                01:00:02:00\n"
        "* FROM CLIP NAME:  slow\n"
        "003  AX       V     C        01:00:03:00 01:00:03:01 00:00:03:00 00:00:04:00\n"
        "M2   AX       000.0                01:00:03:00\n"
        "* FROM CLIP NAME:  hold FF\n"
        "* * FREEZE FRAME\n"
        "004  AX       V     C        01:00:04:00 01:00:05:00 00:00:04:00 00:00:05:12\n"
        "M2   AX       -016.0               01:00:04:00\n"
        "* FROM CLIP NAME:  reverse\n"),
    "m2_bad_speed": (
        24, False,
        "001  AX       V     C        01:00:00:00 01:00:02:00 00:00:00:00 00:00:01:00\n"
        "M2   AX       1.2.3                01:00:00:00\n"),
    "unhandled_comments": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "* SOME COMMENT\n"
        "** DOUBLE STAR\n"
        "* \n"
        "plain text comment\n"),
    "reel_names": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "002  BL       V     C        00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"
        "003  REEL_A   V     C        00:00:00:00 00:00:01:00 00:00:02:00 00:00:03:00\n"
        "* FROM CLIP: C:\\media\\folder\\file.name.mov\n"
        "004  REEL_B   V     C        00:00:00:00 00:00:01:00 00:00:03:00 00:00:04:00\n"
        "* FROM FILE: /media/folder/.hidden\n"
        "* TO CLIP NAME: dest name\n"),
    "otio_reference_comment": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "* FROM CLIP NAME:  premiere clip\n"
        "* OTIO REFERENCE FROM: S:/var/tmp/test.exr\n"),
    "wipe_codes": (
        24, False,
        "001  A V C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "002  A V C        00:00:01:00 00:00:01:00 00:00:01:00 00:00:01:00\n"
        "002  B V W042 012 00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"),
    "overlap_ignored": (
        24, True,
        "001  AX       V     C        00:00:00:00 00:00:02:00 00:00:00:00 00:00:02:00\n"
        "002  AX       V     C        00:00:00:00 00:00:02:00 00:00:01:00 00:00:03:00\n"
        "003  AX       V     C        00:00:00:00 00:00:02:00 00:00:03:00 00:00:05:00\n"),
    "duration_mismatch_ignored": (
        24, True,
        "001  AX       V     C        00:00:00:00 00:00:02:00 00:00:00:00 00:00:05:00\n"),
    "error_overlap": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:02:00 00:00:00:00 00:00:02:00\n"
        "002  AX       V     C        00:00:00:00 00:00:02:00 00:00:01:00 00:00:03:00\n"),
    "error_duration_mismatch": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:02:00 00:00:00:00 00:00:05:00\n"),
    "error_bad_edit_type": (
        24, False,
        "001  AX       V     K        00:00:00:00 00:00:02:00 00:00:00:00 00:00:02:00\n"),
    "error_field_count": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:02:00 00:00:00:00\n"),
    "error_unknown_event": (
        24, False,
        "* LEADING COMMENT\n"
        "001  AX       V     C        00:00:00:00 00:00:02:00 00:00:00:00 00:00:02:00\n"),
    "error_transition_first": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:00:00 00:00:00:00 00:00:00:00\n"
        "001  AX       V     D 012    00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"),
    "error_double_transition": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "002  AX       V     C        00:00:01:00 00:00:01:00 00:00:01:00 00:00:01:00\n"
        "002  AX       V     D 012    00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"
        "002  AX       V     D 012    00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"),
    "error_unsupported_transition": (
        24, False,
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"
        "002  AX       V     C        00:00:01:00 00:00:01:00 00:00:01:00 00:00:01:00\n"
        "002  AX       V     KB 012   00:00:00:00 00:00:01:00 00:00:01:00 00:00:02:00\n"),
    "error_bad_timecode": (
        24, False,
        "001  AX       V     C        00:00:00:99 00:00:02:00 00:00:00:00 00:00:02:00\n"),
    "error_bad_frame_number": (
        24, False,
        "001  AX       V     C        abc 100 0 100\n"),
    "error_split_truncated": (
        24, False,
        "SPLIT: AUDIO DELAY 00:00:00:10\n"
        "001  AX       V     C        00:00:00:00 00:00:01:00 00:00:00:00 00:00:01:00\n"),
}

FIXTURE_READS = [
    ("screening_example", "screening_example.edl", 24, False),
    ("avid_example", "avid_example.edl", 24, False),
    ("nucoda_example", "nucoda_example.edl", 24, False),
    ("premiere_example", "premiere_example.edl", 24, False),
    ("25fps", "25fps.edl", 25, False),
    ("no_spaces_test", "no_spaces_test.edl", 24, False),
    ("dissolve_test", "dissolve_test.edl", 24, False),
    ("dissolve_test_2", "dissolve_test_2.edl", 24, False),
    ("dissolve_test_3", "dissolve_test_3.edl", 24, False),
    ("dissolve_test_4", "dissolve_test_4.edl", 24, False),
    ("gap_test", "gap_test.edl", 24, False),
    ("wipe_test", "wipe_test.edl", 24, False),
    ("multi_audio", "multi_audio.edl", 24, False),
    ("speed_effects", "speed_effects.edl", 24, False),
    ("speed_effects_small", "speed_effects_small.edl", 24, False),
    ("transition_duration", "transition_duration.edl", 24, False),
    ("cdl", "cdl.edl", 24, False),
    ("timecode_mismatch_rate24", "timecode_mismatch.edl", 24, False),
    ("timecode_mismatch_rate25", "timecode_mismatch.edl", 25, False),
    ("timecode_mismatch_rate25_ignored", "timecode_mismatch.edl", 25, True),
]


def main_inside_venv():
    import copy
    import opentimelineio as otio

    for directory in ("read", "write", "inline"):
        target = os.path.join(EXPECTED, directory)
        if os.path.isdir(target):
            shutil.rmtree(target)
        os.makedirs(target)

    manifest = {
        "oracle": {
            "opentimelineio": otio.__version__,
            "otio-cmx3600-adapter": ADAPTER_VERSION,
        },
        "cases": [],
    }

    def failure(error):
        return {"type": "error", "python": type(error).__name__, "message": str(error)}

    def write_json(path, timeline):
        otio.adapters.write_to_file(timeline, path, "otio_json")

    def read_case(case_id, source, rate, ignore):
        path = os.path.join(HERE, source)
        with open(path, encoding="utf-8", newline=None) as handle:
            text = handle.read()
        entry = {
            "id": "read." + case_id,
            "kind": "read",
            "input": source,
            "options": {"rate": rate, "ignore_timecode_mismatch": ignore},
        }
        try:
            timeline = otio.adapters.read_from_string(
                text, "cmx_3600", rate=rate, ignore_timecode_mismatch=ignore)
            relative = "expected/read/%s.otio" % case_id
            write_json(os.path.join(HERE, relative), timeline)
            entry["expect"] = {"type": "otio", "file": relative}
        except Exception as error:
            entry["expect"] = failure(error)
        manifest["cases"].append(entry)
        return entry

    def write_case(case_id, input_relative, style="avid", rate=None, reelname_len=8):
        entry = {
            "id": "write." + case_id,
            "kind": "write",
            "input": input_relative,
            "options": {"rate": rate, "style": style, "reelname_len": reelname_len},
        }
        timeline = otio.adapters.read_from_file(os.path.join(HERE, input_relative), "otio_json")
        arguments = {"style": style, "reelname_len": reelname_len}
        if rate is not None:
            arguments["rate"] = rate
        try:
            result = otio.adapters.write_to_string(timeline, "cmx_3600", **arguments)
            relative = "expected/write/%s.edl" % case_id
            with open(os.path.join(HERE, relative), "w", encoding="utf-8", newline="") as handle:
                handle.write(result)
            entry["expect"] = {"type": "text", "file": relative}
        except Exception as error:
            entry["expect"] = failure(error)
        manifest["cases"].append(entry)

    def built(case_id, timeline):
        relative = "expected/write/%s.input.otio" % case_id
        write_json(os.path.join(HERE, relative), timeline)
        return relative

    for case_id, source, rate, ignore in FIXTURE_READS:
        read_case(case_id, "fixtures/" + source, rate, ignore)

    for case_id, (rate, ignore, text) in sorted(INLINE_READS.items()):
        relative = "fixtures/inline/%s.edl" % case_id
        os.makedirs(os.path.dirname(os.path.join(HERE, relative)), exist_ok=True)
        with open(os.path.join(HERE, relative), "w", encoding="utf-8", newline="") as handle:
            handle.write(text)
        read_case("inline_" + case_id, relative, rate, ignore)

    for entry in [c for c in manifest["cases"] if c["kind"] == "read" and c["expect"]["type"] == "otio"]:
        base = entry["id"][len("read."):]
        rate = entry["options"]["rate"]
        for style in ("avid", "nucoda", "premiere"):
            write_case("roundtrip_%s_%s" % (base, style), entry["expect"]["file"], style=style, rate=None)
        if rate != 24:
            write_case("roundtrip_%s_rate" % base, entry["expect"]["file"], rate=rate)

    ms = otio.opentime
    sc = otio.schema

    def clip_with(name, url, start, duration, metadata=None, rate=24.0):
        return sc.Clip(
            name=name,
            media_reference=sc.ExternalReference(target_url=url) if url else sc.MissingReference(),
            source_range=ms.TimeRange(ms.RationalTime(start, rate), ms.RationalTime(duration, rate)),
            metadata=metadata or {},
        )

    def timeline_of(name, children, kind=None):
        track = sc.Track(name="V")
        tl = sc.Timeline(name, tracks=[track])
        track.extend(children)
        return tl

    tl = timeline_of("test_timeline", [
        clip_with("test clip1", "/var/tmp/test_a_really_really_long_filename.mov", 0.0, 5.0)])
    relative = built("reelname", tl)
    write_case("reelname_default", relative)
    write_case("reelname_none", relative, reelname_len=None)
    write_case("reelname_12", relative, reelname_len=12)
    write_case("reelname_zero", relative, reelname_len=0)

    def mem2disk2mem():
        reference = sc.ExternalReference(target_url="/var/tmp/test.mov")
        md = {"cmx_3600": {"reel": "test", "comments": ["OTIO TRUNCATED REEL NAME FROM: test.mov"]}}
        rng = ms.TimeRange(ms.RationalTime(0.0, 24.0), ms.RationalTime(5.0, 24.0))

        def make(name):
            return sc.Clip(name=name, media_reference=reference.clone(), source_range=rng,
                           metadata=copy.deepcopy(md))

        cl, cl2, cl3, cl4, cl5 = (make("test clip1"), make("test clip2"), make("test clip3"),
                                  make("test clip3_ff"), make("test clip5 (speed)"))
        cl4.effects[:] = [sc.FreezeFrame()]
        cl5.effects[:] = [sc.LinearTimeWarp(time_scalar=2.0)]
        return timeline_of("test_timeline", [cl, cl2, cl3, cl4, cl5]), cl5

    tl, cl5 = mem2disk2mem()
    write_case("mem2disk2mem", built("mem2disk2mem", tl))
    cl5.effects.append(sc.FreezeFrame())
    write_case("two_timing_effects", built("two_timing_effects", tl))
    cl5.effects[:] = [sc.Effect()]
    write_case("plain_effect", built("plain_effect", tl))
    cl5.effects[:] = [sc.TimeEffect()]
    write_case("time_effect", built("time_effect", tl))
    cl5.effects[:] = [sc.LinearTimeWarp(time_scalar=0.0)]
    write_case("zero_time_scalar", built("zero_time_scalar", tl))
    cl5.effects[:] = [sc.LinearTimeWarp(time_scalar=0.5)]
    write_case("half_speed", built("half_speed", tl))
    write_case("half_speed_premiere", built("half_speed", tl), style="premiere")

    rate = 24
    clip = sc.Clip(
        name="my_image_sequence",
        source_range=ms.range_from_start_end_time(
            ms.from_timecode("01:00:01:00", rate), ms.from_timecode("01:00:02:12", rate)),
        media_reference=sc.ImageSequenceReference(
            target_url_base="/media/path/", name_prefix="my_image_sequence.", name_suffix=".ext",
            rate=rate, start_frame=1001, frame_zero_padding=4,
            available_range=ms.range_from_start_end_time(
                ms.from_timecode("01:00:00:00", rate), ms.from_timecode("01:00:03:00", rate))))
    tl = timeline_of("Image Sequence Write", [clip])
    relative = built("imagesequence", tl)
    write_case("imagesequence_default", relative, rate=24)
    write_case("imagesequence_full_reel", relative, rate=24, reelname_len=None)
    write_case("imagesequence_premiere", relative, rate=24, style="premiere")
    write_case("imagesequence_nucoda", relative, rate=24, style="nucoda")

    outside = sc.Clip(
        name="outside",
        source_range=ms.TimeRange(ms.from_timecode("02:00:00:00", rate), ms.RationalTime(10, rate)),
        media_reference=sc.ImageSequenceReference(
            target_url_base="/media/path", name_prefix="seq.", name_suffix=".ext", rate=rate,
            start_frame=1, frame_zero_padding=4,
            available_range=ms.TimeRange(ms.from_timecode("01:00:00:00", rate), ms.RationalTime(48, rate))))
    write_case("imagesequence_outside_range", built("imagesequence_outside", timeline_of("Outside", [outside])))

    style_clip = clip_with("test clip1", "S:/var/tmp/test.exr", 0.0, 5.0)
    gap = sc.Gap(source_range=ms.TimeRange(ms.RationalTime(0, 24.0), ms.RationalTime(24.0, 24.0)))
    style_clip2 = clip_with("test clip2", "S:/var/tmp/test.exr", 0.0, 5.0)
    tl = timeline_of("test_timeline", [style_clip, gap, style_clip2])
    relative = built("styles", tl)
    for style in ("nucoda", "avid", "premiere", "bogus"):
        write_case("styles_" + style, relative, style=style)

    def with_transition(name, children):
        return timeline_of(name, children)

    named = lambda n, r, u, s, d: sc.Clip(
        n, metadata={"cmx_3600": {"reel": r}},
        media_reference=sc.ExternalReference(target_url=u),
        source_range=ms.TimeRange(ms.RationalTime(s, 24.0), ms.RationalTime(d, 24.0)))
    tl = with_transition("Example CrossDissolve", [
        named("Clip1", "Clip1", "/var/tmp/clip1.001.exr", 131.0, 102.0),
        sc.Transition(in_offset=ms.RationalTime(57.0, 24.0), out_offset=ms.RationalTime(43.0, 24.0)),
        named("Clip2", "Clip2", "/var/tmp/clip2.001.exr", 280.0, 143.0),
        named("Clip3", "Clip3", "/var/tmp/clip3.001.exr", 0.0, 24.0)])
    relative = built("transition_nucoda", tl)
    write_case("transition_nucoda", relative, style="nucoda")
    write_case("transition_avid", relative)
    write_case("transition_premiere", relative, style="premiere")

    tl = with_transition("Example Fade In", [
        sc.Transition(in_offset=ms.RationalTime(0.0, 24.0), out_offset=ms.RationalTime(12.0, 24.0)),
        named("My Clip", "My_Clip", "/var/tmp/clip.001.exr", 50.0, 26.0)])
    write_case("fade_in", built("fade_in", tl), style="nucoda")

    tl = with_transition("Example Fade Out", [
        named("My Clip", "My_Clip", "/var/tmp/clip.001.exr", 24.0, 24.0),
        sc.Transition(in_offset=ms.RationalTime(12.0, 24.0), out_offset=ms.RationalTime(0.0, 24.0))])
    write_case("fade_out", built("fade_out", tl), style="nucoda")

    def unnamed(reel):
        return sc.Clip(metadata={"cmx_3600": {"reel": reel}},
                       source_range=ms.TimeRange(ms.RationalTime(24.0, 24.0), ms.RationalTime(24.0, 24.0)))

    def short_transition():
        return sc.Transition(in_offset=ms.RationalTime(6.0, 24.0), out_offset=ms.RationalTime(6.0, 24.0))

    tl = with_transition("Double Transition", [
        unnamed("Reel1"), short_transition(), unnamed("Reel2"), short_transition(), unnamed("Reel3")])
    write_case("double_transition", built("double_transition", tl), style="nucoda")

    tl = with_transition("Adjacent Transitions", [
        unnamed("Reel1"), short_transition(), short_transition(), unnamed("Reel3")])
    write_case("adjacent_transitions", built("adjacent_transitions", tl), style="nucoda")

    tl = with_transition("Transition Before Gap", [
        unnamed("Reel1"), short_transition(),
        sc.Gap(source_range=ms.TimeRange(ms.RationalTime(0, 24.0), ms.RationalTime(24.0, 24.0))),
        unnamed("Reel3")])
    write_case("transition_before_gap", built("transition_before_gap", tl), style="nucoda")

    tl = with_transition("Empty", [])
    write_case("empty_track", built("empty_track", tl))

    cl = sc.Clip(source_range=ms.TimeRange(ms.RationalTime(1.0, 24.0), ms.RationalTime(24.0, 24.0)))
    cl.metadata["cmx_3600"] = {"reel": "v330_21f"}
    tl = sc.Timeline(tracks=[sc.Track()])
    tl.tracks[0].append(cl)
    write_case("custom_reel_names", built("custom_reel_names", tl), style="nucoda")

    marked = clip_with("marked clip", "/var/tmp/marked.mov", 0.0, 120.0)
    for color, name, tc in (("RED", "first note", 24.0), ("GREEN", "second note", 48.0), ("", "no color", 60.0)):
        marker = sc.Marker(name=name, color=color or sc.MarkerColor.RED,
                           marked_range=ms.TimeRange(ms.RationalTime(tc, 24.0), ms.RationalTime(0, 1.0)))
        if not color:
            marker.color = ""
            marker.metadata["cmx_3600"] = {"color": "blue"}
        marked.markers.append(marker)
    marked.metadata["cdl"] = {
        "asc_sat": 0.9,
        "asc_sop": {"slope": [0.1, 0.2, 0.3], "offset": [0.4, 0.5, 0.6], "power": [0.7, 0.8, 0.9]}}
    marked.metadata["cmx_3600"] = {"comments": ["free text one", "free text two"]}
    tl = timeline_of("markers_and_cdl", [marked])
    relative = built("markers_and_cdl", tl)
    for style in ("avid", "nucoda", "premiere"):
        write_case("markers_and_cdl_" + style, relative, style=style)

    gen = sc.Clip(name="bars", media_reference=sc.GeneratorReference(generator_kind="SMPTEBars"),
                  source_range=ms.TimeRange(ms.RationalTime(0.0, 24.0), ms.RationalTime(48.0, 24.0)))
    missing = clip_with("missing media", None, 100.0, 24.0)
    unnamed_missing = sc.Clip(source_range=ms.TimeRange(ms.RationalTime(0.0, 24.0), ms.RationalTime(24.0, 24.0)))
    tl = timeline_of("references", [gen, missing, unnamed_missing])
    relative = built("references", tl)
    for style in ("avid", "nucoda", "premiere"):
        write_case("references_" + style, relative, style=style)

    windows = clip_with("windows path", "C:\\media\\Shot 01.final.mov", 0.0, 24.0)
    write_case("windows_path", built("windows_path", timeline_of("windows", [windows])))

    tl = timeline_of("rate 30", [clip_with("thirty", "/var/tmp/thirty.mov", 0.0, 30.0, rate=30.0)])
    relative = built("rate_30", tl)
    write_case("rate_default_from_track", relative)
    write_case("rate_override", relative, rate=25.0)

    ntsc = timeline_of("ntsc", [
        clip_with("df one", "/var/tmp/df.mov", 107892.0, 300.0, rate=30000 / 1001),
        clip_with("df two", "/var/tmp/df.mov", 108192.0, 300.0, rate=30000 / 1001)])
    relative = built("ntsc", ntsc)
    write_case("dropframe_2997", relative, rate=30000 / 1001)
    write_case("dropframe_2997_track_rate", relative)

    with open(os.path.join(FIXTURES, "enabled.otio"), encoding="utf-8") as handle:
        enabled_text = handle.read()
    enabled = otio.adapters.read_from_string(enabled_text, "otio_json")
    write_case("enabled_two_tracks", "fixtures/enabled.otio")
    enabled.tracks[1].enabled = False
    write_case("enabled_one_disabled", built("enabled_one_disabled", enabled))
    enabled.tracks[0].find_children()[0].enabled = False
    write_case("enabled_first_clip_disabled", built("enabled_first_clip_disabled", enabled))
    enabled.tracks[0].enabled = False
    write_case("enabled_track_disabled", built("enabled_track_disabled", enabled))

    audio_only = sc.Timeline("audio only", tracks=[sc.Track(name="A1", kind=sc.TrackKind.Audio)])
    write_case("audio_only", built("audio_only", audio_only))
    three_audio = sc.Timeline("three audio", tracks=[
        sc.Track(name="V"), sc.Track(name="A1", kind=sc.TrackKind.Audio),
        sc.Track(name="A2", kind=sc.TrackKind.Audio), sc.Track(name="A3", kind=sc.TrackKind.Audio)])
    three_audio.tracks[0].append(clip_with("v", "/var/tmp/v.mov", 0.0, 24.0))
    write_case("three_audio_tracks", built("three_audio_tracks", three_audio))

    with open(os.path.join(EXPECTED, "manifest.json"), "w", encoding="utf-8", newline="\n") as handle:
        json.dump(manifest, handle, indent=2, sort_keys=True)
        handle.write("\n")

    read_count = sum(1 for c in manifest["cases"] if c["kind"] == "read")
    write_count = sum(1 for c in manifest["cases"] if c["kind"] == "write")
    errors = sum(1 for c in manifest["cases"] if c["expect"]["type"] == "error")
    print("generated %d read cases and %d write cases (%d expected errors)" % (read_count, write_count, errors))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--inside-venv", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--refresh-fixtures", action="store_true",
                        help="download the upstream adapter sdist and replace the committed sample data")
    arguments = parser.parse_args()

    if arguments.refresh_fixtures:
        refresh_fixtures()
        return

    if arguments.inside_venv:
        main_inside_venv()
        return

    directory = tempfile.mkdtemp(prefix="otiosharp-parity-")
    try:
        python = make_venv(os.path.join(directory, "venv"))
        run([python, os.path.abspath(__file__), "--inside-venv"])
    finally:
        shutil.rmtree(directory, ignore_errors=True)


if __name__ == "__main__":
    main()
