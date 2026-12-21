#!/usr/bin/env python3
"""Verify the actual candidate, not merely the authoring report."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys

PROFILES = {"2k": (2560, 1440), "4k": (3840, 2160)}

def verify(profile, media, report_path):
    width, height = PROFILES[profile]
    media, report_path = Path(media), Path(report_path)
    report = json.loads(report_path.read_text(encoding="utf-8"))
    size = media.stat().st_size
    with media.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    if not 0 < size <= 100 * 1024 * 1024:
        raise ValueError("Host byte budget exceeded")
    expected = dict(profile=profile, width=width, height=height, fps=30,
                    frames=240, seconds=8, codec="vp9", audio=False,
                    bytes=size, sha256=digest)
    if any(report.get(k) != v for k, v in expected.items()):
        raise ValueError("Authoring report mismatch")
    probe = json.loads(subprocess.check_output(
        ["ffprobe", "-v", "error", "-count_frames", "-show_streams",
         "-show_format", "-of", "json", str(media)], text=True))
    streams = probe["streams"]
    if len(streams) != 1:
        raise ValueError("Expected exactly one silent video stream")
    video = streams[0]
    if (video["codec_type"], video["codec_name"], video["width"],
        video["height"], video["avg_frame_rate"], int(video["nb_read_frames"]),
        video["pix_fmt"]) != ("video", "vp9", width, height, "30/1", 240, "yuv420p"):
        raise ValueError("Actual encoded profile mismatch")
    if "webm" not in probe["format"]["format_name"].split(","):
        raise ValueError("Expected WebM container")
    if abs(float(probe["format"]["duration"]) - 8.0) > 0.05:
        raise ValueError("Unexpected loop duration")
    print(json.dumps(expected, indent=2))
    return expected

if __name__ == "__main__":
    verify(*sys.argv[1:])
