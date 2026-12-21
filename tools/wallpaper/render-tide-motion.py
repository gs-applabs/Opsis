#!/usr/bin/env python3
"""Author an original periodic, silent grayscale VP9 water-motion texture.
Not a finished wallpaper: Studio Tide supplies the scene, optics and input.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile

PROFILES = {'test': (640, 360, 30, 2), '2k': (2560, 1440, 30, 8), '4k': (3840, 2160, 30, 8)}


def render(profile, output):
    width, height, fps, seconds = PROFILES[profile]
    frames = fps * seconds
    ffmpeg, ffprobe = shutil.which('ffmpeg'), shutil.which('ffprobe')
    if not ffmpeg or not ffprobe:
        raise RuntimeError('Install FFmpeg and ffprobe with libvpx-vp9; no automatic download.')
    output = Path(output).resolve()
    if output.suffix.lower() != '.webm' or output.exists():
        raise ValueError('Choose a new .webm output path; existing art is never overwritten.')
    output.parent.mkdir(parents=True, exist_ok=True)
    # Integer temporal frequencies return exactly to their initial phase at
    # N=frames. Multiple wave directions create a bounded, low-contrast field.
    phase = f'(2*PI*N/{frames})'
    lum = (f'128+26*sin(2*PI*(X/W*3+Y/H*11)+{phase}*2)'
           f'+18*sin(2*PI*(X/W*7-Y/H*17)-{phase}*3)'
           f'+12*sin(2*PI*(X/W*2+Y/H*23)+{phase}*5)')
    graph = f"nullsrc=s={width}x{height}:r={fps},geq=lum='{lum}':cb=128:cr=128,format=yuv420p"
    with tempfile.TemporaryDirectory(prefix='.tide-', dir=output.parent) as tmp:
        staged = Path(tmp) / 'tide.webm'
        subprocess.run([ffmpeg, '-hide_banner', '-loglevel', 'error', '-nostdin', '-f', 'lavfi', '-i', graph,
                        '-frames:v', str(frames), '-an', '-c:v', 'libvpx-vp9', '-crf', '32', '-b:v', '0',
                        '-deadline', 'good', '-cpu-used', '4', '-row-mt', '1', '-pix_fmt', 'yuv420p', str(staged)], check=True)
        probe = json.loads(subprocess.check_output([ffprobe, '-v', 'error', '-count_frames', '-show_streams',
                                                   '-show_format', '-of', 'json', str(staged)], text=True))
        streams = probe['streams']
        if len(streams) != 1 or streams[0]['codec_type'] != 'video':
            raise RuntimeError('Expected exactly one silent video stream.')
        video = streams[0]
        if (video['codec_name'], video['width'], video['height'], video['avg_frame_rate'], int(video['nb_read_frames'])) != ('vp9', width, height, f'{fps}/1', frames):
            raise RuntimeError('Rendered stream does not match the requested profile.')
        size = staged.stat().st_size
        if not 0 < size <= 100 * 1024 * 1024:
            raise RuntimeError('Texture exceeds the existing host budget.')
        with staged.open('rb') as stream:
            digest = hashlib.file_digest(stream, 'sha256').hexdigest()
        # Exclusive destination creation avoids replacing an existing approved asset.
        with staged.open('rb') as source, output.open('xb') as target:
            shutil.copyfileobj(source, target)
        return {'profile': profile, 'width': width, 'height': height, 'fps': fps, 'frames': frames,
                'seconds': seconds, 'codec': 'vp9', 'audio': False, 'bytes': size, 'sha256': digest}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--profile', choices=PROFILES, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    print(json.dumps(render(args.profile, args.output), indent=2))
