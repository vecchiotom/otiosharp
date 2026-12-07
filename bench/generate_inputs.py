#!/usr/bin/env python3
"""Generate deterministic benchmark inputs: .otio and CMX 3600 .edl files.

Usage:
    python3 bench/generate_inputs.py --out bench/inputs [--sizes 10,1000,50000] [--seed 20240601]

For each size N the script writes timeline_N.otio and timeline_N.edl. N is the total number of
clips: one video track and one audio track share them (video gets the extra clip when N is odd).
Both files describe the same cut at 24 fps, so the two readers do comparable work.

The output depends only on the seed and the size. Only the standard library is used. The functions
build_otio and build_edl can be imported and called from other tools.
"""

import argparse
import json
import os
import random
import sys

RATE = 24
START_FRAME = 86400
MIN_FRAMES = 12
MAX_FRAMES = 48
DEFAULT_SIZES = (10, 1000, 50000)
DEFAULT_SEED = 20240601
CAMERAS = ("A", "B", "C")
LENSES = (24, 35, 50, 85)
COLORS = ("RED", "GREEN", "BLUE", "YELLOW", "ORANGE")


def rational(value):
    return {"OTIO_SCHEMA": "RationalTime.1", "rate": RATE, "value": value}


def time_range(start, duration):
    return {"OTIO_SCHEMA": "TimeRange.1", "duration": rational(duration), "start_time": rational(start)}


def timecode(frame):
    seconds, frames = divmod(frame, RATE)
    minutes, seconds = divmod(seconds, 60)
    hours, minutes = divmod(minutes, 60)
    return "%02d:%02d:%02d:%02d" % (hours, minutes, seconds, frames)


def plan_clips(rng, count, kind):
    clips = []
    for index in range(count):
        duration = rng.randint(MIN_FRAMES, MAX_FRAMES)
        source_start = START_FRAME + rng.randint(0, 20000)
        handle = rng.randint(0, 48)
        clips.append(
            {
                "index": index,
                "duration": duration,
                "source_start": source_start,
                "handle": handle,
                "reel": "%s%03d" % (rng.choice(CAMERAS), rng.randint(1, 999)),
                "camera": rng.choice(CAMERAS),
                "lens": rng.choice(LENSES),
                "name": "%s_%05d" % ("SH" if kind == "Video" else "AU", index + 1),
            }
        )
    return clips


def otio_clip(clip, kind, rng):
    reel = clip["reel"]
    extension = "mov" if kind == "Video" else "wav"
    markers = []
    if clip["index"] % 97 == 0:
        markers.append(
            {
                "OTIO_SCHEMA": "Marker.2",
                "name": "note %d" % clip["index"],
                "color": rng.choice(COLORS),
                "comment": "review this shot",
                "marked_range": time_range(clip["source_start"], 1),
                "metadata": {},
            }
        )
    available_start = clip["source_start"] - clip["handle"]
    available_duration = clip["duration"] + 2 * clip["handle"]
    reference = {
        "OTIO_SCHEMA": "ExternalReference.1",
        "name": reel,
        "target_url": "file:///media/project/%s/%s.%s" % (reel[0], reel, extension),
        "available_range": time_range(available_start, available_duration),
        "metadata": {"codec": "prores_422" if kind == "Video" else "pcm_s24le"},
    }
    return {
        "OTIO_SCHEMA": "Clip.2",
        "name": clip["name"],
        "enabled": True,
        "source_range": time_range(clip["source_start"], clip["duration"]),
        "media_references": {"DEFAULT_MEDIA": reference},
        "active_media_reference_key": "DEFAULT_MEDIA",
        "effects": [],
        "markers": markers,
        "metadata": {
            "camera": clip["camera"],
            "lens_mm": clip["lens"],
            "scene": "%d" % (clip["index"] // 25 + 1),
            "take": clip["index"] % 7 + 1,
            "reviewed": clip["index"] % 5 == 0,
        },
    }


def otio_track(clips, kind, rng):
    children = []
    for position, clip in enumerate(clips):
        if position > 0 and position % 211 == 0:
            children.append(
                {
                    "OTIO_SCHEMA": "Transition.1",
                    "name": "dissolve %d" % position,
                    "transition_type": "SMPTE_Dissolve",
                    "in_offset": rational(2),
                    "out_offset": rational(2),
                    "metadata": {},
                }
            )
        children.append(otio_clip(clip, kind, rng))
    return {
        "OTIO_SCHEMA": "Track.1",
        "name": "V1" if kind == "Video" else "A1",
        "kind": kind,
        "enabled": True,
        "source_range": None,
        "children": children,
        "effects": [],
        "markers": [],
        "metadata": {},
    }


def split_counts(size):
    video = (size + 1) // 2
    return video, size - video


def build_otio(size, seed=DEFAULT_SEED):
    rng = random.Random("otio:%d:%d" % (seed, size))
    video_count, audio_count = split_counts(size)
    video = plan_clips(rng, video_count, "Video")
    audio = plan_clips(rng, audio_count, "Audio")
    return {
        "OTIO_SCHEMA": "Timeline.1",
        "name": "benchmark timeline %d" % size,
        "global_start_time": rational(START_FRAME),
        "metadata": {"project": "benchmark", "frame_rate": RATE, "generator": "bench/generate_inputs.py"},
        "tracks": {
            "OTIO_SCHEMA": "Stack.1",
            "name": "tracks",
            "enabled": True,
            "source_range": None,
            "children": [otio_track(video, "Video", rng), otio_track(audio, "Audio", rng)],
            "effects": [],
            "markers": [],
            "metadata": {},
        },
    }


def edl_events(clips, channel, first_event):
    lines = []
    record = START_FRAME
    for offset, clip in enumerate(clips):
        source_in = clip["source_start"]
        source_out = source_in + clip["duration"]
        lines.append(
            "%03d  %-8s %-5s C        %s %s %s %s"
            % (
                first_event + offset,
                clip["reel"],
                channel,
                timecode(source_in),
                timecode(source_out),
                timecode(record),
                timecode(record + clip["duration"]),
            )
        )
        lines.append("* FROM CLIP NAME:  %s" % clip["name"])
        if clip["index"] % 97 == 0:
            lines.append("* COMMENT: review this shot")
        record += clip["duration"]
    return lines


def build_edl(size, seed=DEFAULT_SEED):
    rng = random.Random("edl:%d:%d" % (seed, size))
    video_count, audio_count = split_counts(size)
    video = plan_clips(rng, video_count, "Video")
    audio = plan_clips(rng, audio_count, "Audio")
    lines = ["TITLE: benchmark timeline %d" % size, "FCM: NON-DROP FRAME", ""]
    lines.extend(edl_events(video, "V", 1))
    lines.extend(edl_events(audio, "A", video_count + 1))
    return "\n".join(lines) + "\n"


def write_text(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)


def parse_sizes(text):
    sizes = [int(part) for part in text.split(",") if part.strip()]
    if not sizes or any(size < 2 for size in sizes):
        raise argparse.ArgumentTypeError("sizes must be integers of at least 2")
    return sizes


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", default="bench/inputs", help="output directory (default: bench/inputs)")
    parser.add_argument("--sizes", type=parse_sizes, default=list(DEFAULT_SIZES), help="comma separated clip counts")
    parser.add_argument("--seed", type=int, default=DEFAULT_SEED)
    args = parser.parse_args(argv)

    os.makedirs(args.out, exist_ok=True)
    for size in args.sizes:
        otio_path = os.path.join(args.out, "timeline_%d.otio" % size)
        edl_path = os.path.join(args.out, "timeline_%d.edl" % size)
        write_text(otio_path, json.dumps(build_otio(size, args.seed), indent=2, sort_keys=True) + "\n")
        write_text(edl_path, build_edl(size, args.seed))
        print("%s (%d bytes), %s (%d bytes)" % (otio_path, os.path.getsize(otio_path), edl_path, os.path.getsize(edl_path)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
