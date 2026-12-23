#!/usr/bin/env python3
"""Read-only validation of the six owner-approved R5 video bytes. Not an installer."""
import argparse
import hashlib
import json
import shutil
import subprocess
from fractions import Fraction
from pathlib import Path

SCENES = ('autumn', 'carnival', 'easter', 'spring', 'summer', 'winter')
PREFIX = 'opsis-review-reconstructed-'

def sha256(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def pins(ledger):
    rows = json.loads(ledger.read_text(encoding='utf-8'))['videos']
    result = {row['scene']: row['sha256'] for row in rows}
    if len(rows) != len(SCENES) or set(result) != set(SCENES) or any(len(h) != 64 or any(c not in '0123456789abcdef' for c in h) for h in result.values()):
        raise ValueError('Invalid approved R5 inventory')
    return result

def inspect_media(path):
    raw = subprocess.check_output(['ffprobe', '-v', 'error', '-select_streams', 'v:0', '-show_entries', 'stream=codec_name,width,height,avg_frame_rate:format=duration', '-of', 'json', str(path)], timeout=30)
    data = json.loads(raw)
    stream = data['streams'][0]
    duration = float(data['format']['duration'])
    fps = Fraction(stream['avg_frame_rate'])
    if stream['codec_name'] != 'vp9' or (stream['width'], stream['height']) != (1920,1080) or fps != 60 or abs(duration-60) > .1:
        raise ValueError(f'Unexpected media properties: {stream}, duration={duration}')
    decoded = subprocess.run(['ffmpeg', '-v', 'error', '-xerror', '-nostdin', '-progress', 'pipe:1', '-nostats', '-i', str(path), '-map', '0:v:0', '-an', '-f', 'null', '-'], capture_output=True, text=True, timeout=300, check=True)
    frames = [int(line[6:]) for line in decoded.stdout.splitlines() if line.startswith('frame=')]
    if not frames or frames[-1] != 3600 or 'progress=end' not in decoded.stdout:
        raise ValueError('Expected exactly 3600 decoded frames')
    return dict(codec='vp9', width=1920, height=1080, fps=60, duration=duration, decodedFrames=frames[-1])

def audit(root, ledger, inspect=inspect_media):
    expected = pins(ledger)
    root = root.resolve(strict=True)
    if not root.is_dir():
        raise ValueError('Expected extracted pack directory')
    rows = []
    for scene in SCENES:
        folder = root / (PREFIX + scene + '-spectrum')
        path = folder / 'wallpaper.webm'
        row = dict(scene=scene, id=folder.name, expectedSha256=expected[scene], passed=False)
        try:
            if folder.is_symlink() or path.is_symlink() or not path.is_file() or path.resolve().parent != folder.resolve() or folder.resolve().parent != root:
                raise ValueError('Missing or unsafe exact video path')
            row['sha256'] = sha256(path)
            row['bytes'] = path.stat().st_size
            if row['sha256'] != expected[scene]:
                raise ValueError('Approved SHA-256 mismatch')
            row.update(inspect(path))
            row['passed'] = True
        except (OSError, ValueError, KeyError, IndexError, subprocess.SubprocessError) as exc:
            row['error'] = str(exc)[:1000]
        rows.append(row)
    return dict(scope='R5 exact video bytes and full software decode only; no visual/rights/installer admission', passed=sum(r['passed'] for r in rows), total=len(rows), scenes=rows)

def copy_verified(root, output, report):
    if report['passed'] != report['total']:
        raise ValueError('All six videos must pass before recovery export')
    output.mkdir(parents=True, exist_ok=False)
    for row in report['scenes']:
        src = root / row['id'] / 'wallpaper.webm'
        dest = output / (row['scene'] + '.webm')
        shutil.copyfile(src, dest)
        if sha256(dest) != row['expectedSha256']:
            raise ValueError('Export hash mismatch')

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--root', type=Path, required=True)
    p.add_argument('--ledger', type=Path, required=True)
    p.add_argument('--report', type=Path, required=True)
    p.add_argument('--copy-to', type=Path)
    args = p.parse_args()
    result = audit(args.root, args.ledger)
    args.report.write_text(json.dumps(result, indent=2)+'\n', encoding='utf-8')
    if result['passed'] != result['total']:
        return 1
    if args.copy_to:
        copy_verified(args.root, args.copy_to, result)
    return 0

if __name__ == '__main__':
    raise SystemExit(main())
