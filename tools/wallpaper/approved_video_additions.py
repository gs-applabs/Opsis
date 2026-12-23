"""Admission and exact recovery of separately approved built-in video additions."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
from fractions import Fraction

HELD = {'opsis-review-ancient-rome-v15', 'opsis-100-004', *[f'opsis-100-{i:03d}' for i in range(32,41)]}
REJECTED_VIDEO_SHA256 = {'d27048a62900c16dc0ed04dcbb3624cc1fc29b89bdb52bd55dc83746a42b93a1'}
CATEGORIES = {'Seasonal','Weather','Gaming','Cinematic','Tech','Nature','Abstract','Space','Fantasy','Neon','City / Night','Minimal','Greek Landmarks','Historical Cities'}
# Preserve the exact historically approved 30 FPS version; never silently interpolate it.
LEGACY_30 = {('opsis-volos-lantern-spectrum','V7','01a9aa5e757a148b9f5d9865a4b5b87df98682bb50dbe39b4ec72aa997f6b775',22720794,1920,1080,30,900)}

def unsafe(p):
    return p.is_symlink() or bool(getattr(p,'is_junction',lambda:False)())

def sha(p):
    with p.open('rb') as f:
        return hashlib.file_digest(f,'sha256').hexdigest()

def load(path):
    if path is None:
        return {}
    d=json.loads(path.read_text(encoding='utf-8-sig'))
    if d['schema']!=1 or not isinstance(d['entries'],list):
        raise ValueError('Invalid approved additions ledger')
    result={}
    for row in d['entries']:
        key=row['id']
        if not isinstance(key,str) or not re.fullmatch(r'opsis-[a-z0-9][a-z0-9_-]{0,73}',key) or key in HELD or key in result:
            raise ValueError('Unsafe, held or duplicate ID')
        if any(s in (key+' '+row['name']).casefold() for s in ('heywood','event-horizon','christmas')):
            raise ValueError('Excluded scene')
        if row['sha256'] in REJECTED_VIDEO_SHA256:
            raise ValueError('Owner-rejected video digest')
        if row['ownerApproved'] is not True or not re.fullmatch('[0-9a-f]{64}',row['sha256']) or not 0<row['bytes']<=1024**3:
            raise ValueError('Missing exact approval')
        if row['category'] not in CATEGORIES or not all(isinstance(row[k],str) and row[k].strip() for k in ('revision','name','nameEl','author','provenance','description','descriptionEl','sourceRelease')):
            raise ValueError('Missing approved metadata')
        if not all(row[k].startswith('https://') for k in ('source','approval','canonicalApproval')):
            raise ValueError('Missing evidence links')
        legacy=(key,row['revision'],row['sha256'],row['bytes'],row['width'],row['height'],row['seconds'],row['frames']) in LEGACY_30
        if row['codec']!='vp9' or (row['width'],row['height']) not in {(1920,1080),(2560,1440),(3840,2160)} or (row['fps']!=60 and not (row['fps']==30 and legacy)) or not 0<row['seconds']<=180 or row['frames']!=row['fps']*row['seconds']:
            raise ValueError('Unexpected approved video format')
        result[key]=row
    return result

def credit(row):
    return (row['name']+' '+row['revision']+'\nAuthor: '+row['author']+'\n'+row['provenance']+
            '\nSource: '+row['source']+'\nApproval: '+row['approval']+'\nCanonical approval: '+row['canonicalApproval']+'\n')

def check_bytes(p,row):
    if unsafe(p) or not p.is_file() or p.stat().st_size!=row['bytes'] or sha(p)!=row['sha256']:
        raise ValueError('Missing or changed approved video: '+row['id'])

def decode(p,row):
    check_bytes(p,row)
    data=json.loads(subprocess.check_output(['ffprobe','-v','error','-select_streams','v:0','-show_entries','stream=codec_name,width,height,avg_frame_rate:format=duration','-of','json',str(p)],timeout=30))
    s=data['streams'][0]
    if (s['codec_name'],s['width'],s['height'],Fraction(s['avg_frame_rate']))!=(row['codec'],row['width'],row['height'],row['fps']) or abs(float(data['format']['duration'])-row['seconds'])>.1:
        raise ValueError('Approved format mismatch')
    dec=subprocess.run(['ffmpeg','-v','error','-xerror','-nostdin','-progress','pipe:1','-nostats','-i',str(p),'-map','0:v:0','-an','-f','null','-'],capture_output=True,text=True,timeout=600,check=True)
    frames=[int(s[6:]) for s in dec.stdout.splitlines() if s.startswith('frame=')]
    if not frames or frames[-1]!=row['frames'] or 'progress=end' not in dec.stdout:
        raise ValueError('Incomplete approved video decode')

def recover(root,destination,rows,inspect=decode):
    if unsafe(root) or unsafe(destination):
        raise ValueError('Unsafe recovery root')
    root=root.resolve(strict=True);destination=destination.resolve(strict=True)
    if not root.is_dir() or not destination.is_dir():
        raise ValueError('Missing recovery directory')
    for key,row in rows.items():
        if row['sourceRelease']!='wallpapers-addon-v1.4.6':
            raise ValueError('Additional acquisition source required')
        folder=root/key;src=folder/'wallpaper.webm';dst=destination/(key+'.webm')
        if unsafe(folder) or unsafe(src) or folder.resolve().parent!=root:
            raise ValueError('Unsafe source path')
        inspect(src,row)
        if dst.exists() or unsafe(dst):
            check_bytes(dst,row)
            continue
        with src.open('rb') as a,dst.open('xb') as b:
            shutil.copyfileobj(a,b)
        check_bytes(dst,row)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--root',type=Path,required=True)
    p.add_argument('--destination',type=Path,required=True)
    p.add_argument('--ledger',type=Path,required=True)
    a=p.parse_args()
    rows=load(a.ledger)
    recover(a.root,a.destination,rows)
    print(json.dumps({'approvedAdditions':len(rows),'ids':list(rows)}))

if __name__=='__main__':
    main()
