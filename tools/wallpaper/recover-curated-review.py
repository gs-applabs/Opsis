#!/usr/bin/env python3
"""Read-only recovery of three pinned historical review videos; never installer admission."""
import argparse
import hashlib
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

PINS = {
    'opsis-spectrum-inox-rails': '30fb363c0a9635fbcefcacd127a92ef9753851fa655ca7e04d46cdf15d12bc16',
    'opsis-volos-lantern-spectrum': '01a9aa5e757a148b9f5d9865a4b5b87df98682bb50dbe39b4ec72aa997f6b775',
    'opsis-cinematic-mechanical-time': 'b0fb3f5b024ed6a1fc250e6e395bc08ac01dc37adb59266f50223c201bf2ab40',
}

def sha(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

def unsafe(path):
    return path.is_symlink() or bool(getattr(path, 'is_junction', lambda: False)())

def inspect(path):
    data = json.loads(subprocess.check_output(['ffprobe','-v','error','-select_streams','v:0','-show_entries','stream=codec_name,width,height,avg_frame_rate:format=duration','-of','json',str(path)], timeout=30))
    s = data['streams'][0]
    duration = float(data['format']['duration'])
    if not (0 < duration <= 180 and 1 <= s['width'] <= 4096 and 1 <= s['height'] <= 2160):
        raise ValueError('Historical media outside review bounds')
    dec = subprocess.run(['ffmpeg','-v','error','-xerror','-nostdin','-progress','pipe:1','-nostats','-i',str(path),'-map','0:v:0','-an','-f','null','-'],capture_output=True,text=True,timeout=300,check=True)
    frames = [int(x[6:]) for x in dec.stdout.splitlines() if x.startswith('frame=')]
    if not frames or frames[-1] <= 0 or 'progress=end' not in dec.stdout:
        raise ValueError('Incomplete video decode')
    return dict(codec=s['codec_name'],width=s['width'],height=s['height'],fps=s['avg_frame_rate'],duration=duration,decodedFrames=frames[-1])

def recover(root, output, probe=inspect):
    root = root.resolve(strict=True)
    if not root.is_dir() or output.exists() or unsafe(output):
        raise ValueError('Expected extracted root and new review destination')
    rows = []
    # Validate all sources and actual decode before publishing any review bytes.
    for key, digest in PINS.items():
        folder = root/key
        path = folder/'wallpaper.webm'
        if unsafe(folder) or unsafe(path) or not path.is_file() or path.resolve().parent != folder.resolve() or folder.resolve().parent != root or sha(path) != digest:
            raise ValueError('Missing, unsafe or modified historical review video: '+key)
        rows.append(dict(id=key,sha256=digest,bytes=path.stat().st_size,**probe(path)))
    output.parent.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='.curated-',dir=output.parent) as tmp:
        staged=Path(tmp)/'review';staged.mkdir()
        for row in rows:
            dest=staged/(row['id']+'.webm')
            shutil.copyfile(root/row['id']/'wallpaper.webm',dest)
            if sha(dest)!=row['sha256']:
                raise ValueError('Review copy mismatch')
        report=dict(scope='historical-review-only; no installation, rights clearance or new owner approval',sourceRelease='wallpapers-addon-v1.4.6',videos=rows)
        (staged/'inventory.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
        staged.rename(output)
    return report

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--root',type=Path,required=True);p.add_argument('--output',type=Path,required=True)
    a=p.parse_args();print(json.dumps(recover(a.root,a.output),indent=2))

if __name__=='__main__': main()
