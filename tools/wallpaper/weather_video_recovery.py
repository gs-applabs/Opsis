#!/usr/bin/env python3
"""Recover only exact owner-approved Weather video bytes; no legacy installer or page execution."""
import argparse
import hashlib
import json
import os
import shutil
import subprocess
from fractions import Fraction
from pathlib import Path

FOG_ID = 'opsis-100-066'
EXPECTED_IDS = {f'opsis-100-{i:03d}' for i in range(61, 71)}
FOG_CREDIT = '''Fog Valley V2 (opsis-100-066)
Original: Fog disappears over Koblenz (in Germany) in September 2016 (time laps).webm
Creator: Renepick (Wikimedia Commons)
Source: https://commons.wikimedia.org/wiki/File:Fog_disappears_over_Koblenz_(in_Germany)_in_September_2016_(time_laps).webm
License: CC BY-SA 4.0 International — https://creativecommons.org/licenses/by-sa/4.0/
Historical OPSIS adaptation: fixed crop, scaling, retiming, interpolation, loop attempt, muted VP9 encoding. Poster extracted from adapted video.
Adapted video and poster remain CC BY-SA 4.0. No endorsement implied.
'''

def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def load_weather(ledger):
    data = json.loads(ledger.read_text(encoding='utf-8-sig'))
    rows = data['items']
    pins = {row['id']: row for row in rows}
    tech = data['technicalFormat']
    if len(rows) != 10 or set(pins) != EXPECTED_IDS or (tech['codec'],tech['width'],tech['height'],tech['fps'],tech['seconds']) != ('vp9',1920,1080,60,30):
        raise ValueError('Unexpected approved Weather inventory')
    hashes = set()
    for row in rows:
        h = row['sha256']
        if len(h) != 64 or any(c not in '0123456789abcdef' for c in h) or h in hashes or row['ownerVisualApproval'] is not True or row['decodedFrames'] != 1800 or not 0 < row['bytes'] <= 100*1024*1024:
            raise ValueError('Invalid Weather approval: '+row['id'])
        hashes.add(h)
    return pins

def inspect_media(path):
    data = json.loads(subprocess.check_output(['ffprobe','-v','error','-select_streams','v:0','-show_entries','stream=codec_name,width,height,avg_frame_rate:format=duration','-of','json',str(path)],timeout=30))
    stream=data['streams'][0]
    duration=float(data['format']['duration'])
    if (stream['codec_name'],stream['width'],stream['height'],Fraction(stream['avg_frame_rate'])) != ('vp9',1920,1080,60) or abs(duration-30)>.1:
        raise ValueError('Unexpected Weather media format')
    dec=subprocess.run(['ffmpeg','-v','error','-xerror','-nostdin','-progress','pipe:1','-nostats','-i',str(path),'-map','0:v:0','-an','-f','null','-'],capture_output=True,text=True,timeout=300,check=True)
    frames=[int(s[6:]) for s in dec.stdout.splitlines() if s.startswith('frame=')]
    if not frames or frames[-1]!=1800 or 'progress=end' not in dec.stdout:
        raise ValueError('Incomplete Weather video decode')
    return dict(codec='vp9',width=1920,height=1080,fps=60,duration=duration,decodedFrames=1800)

def unsafe(path):
    return path.is_symlink() or bool(getattr(path,'is_junction',lambda:False)())

def audit(root, ledger, inspect=inspect_media):
    root=root.resolve(strict=True)
    pins=load_weather(ledger)
    by_size={row['bytes'] for row in pins.values()}
    by_hash={row['sha256']:key for key,row in pins.items()}
    found={}
    count=0
    for directory, dirs, names in os.walk(root,followlinks=False):
        dirs[:]=sorted(d for d in dirs if not unsafe(Path(directory)/d))
        for name in sorted(names):
            count+=1
            if count>10000: raise ValueError('Recovery scan limit exceeded')
            path=Path(directory)/name
            if path.suffix.lower()!='.webm' or unsafe(path) or not path.is_file() or not path.resolve().is_relative_to(root) or path.stat().st_size not in by_size:
                continue
            digest=sha(path)
            if digest in by_hash:
                found.setdefault(by_hash[digest],path)
    rows=[]
    for key,pin in sorted(pins.items()):
        row=dict(id=key,expectedSha256=pin['sha256'],expectedBytes=pin['bytes'],passed=False)
        path=found.get(key)
        if path is None:
            row['error']='Exact approved bytes not found'
        else:
            row['source']=path.relative_to(root).as_posix()
            try:
                row.update(inspect(path));row['passed']=True
            except (OSError,ValueError,KeyError,IndexError,subprocess.SubprocessError) as exc:
                row['error']=str(exc)[:1000]
        rows.append(row)
    return dict(scope='Exact approved Weather recovery only; no visual or installer approval',total=len(rows),passed=sum(r['passed'] for r in rows),scenes=rows)

def export(root, destination, report, required):
    rows={r['id']:r for r in report['scenes']}
    if not required<=set(rows) or any(not rows[key]['passed'] for key in required):
        raise ValueError('Required exact approved Weather media missing')
    root=root.resolve(strict=True)
    if not destination.is_dir() or unsafe(destination): raise ValueError('Unsafe export destination')
    for row in rows.values():
        if not row['passed']: continue
        src=(root/row['source']).resolve(strict=True)
        dst=destination/(row['id']+'.webm')
        if not src.is_relative_to(root) or sha(src)!=row['expectedSha256'] or unsafe(dst):
            raise ValueError('Unsafe or changed Weather source')
        if dst.exists():
            if sha(dst)!=row['expectedSha256']: raise ValueError('Refusing to overwrite unknown media')
            continue
        shutil.copyfile(src,dst)
        if sha(dst)!=row['expectedSha256']: raise ValueError('Weather copy hash mismatch')

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--root',type=Path,required=True);p.add_argument('--ledger',type=Path,required=True)
    p.add_argument('--report',type=Path,required=True);p.add_argument('--copy-to',type=Path)
    p.add_argument('--require-id',action='append',default=[])
    a=p.parse_args();result=audit(a.root,a.ledger)
    a.report.write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
    if a.copy_to: export(a.root,a.copy_to,result,set(a.require_id))
    print(json.dumps(result,indent=2))
if __name__=='__main__': main()
