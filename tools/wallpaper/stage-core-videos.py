#!/usr/bin/env python3
"""Stage exact approved videos into the main OPSIS publish payload, never the legacy add-on."""
import argparse
import hashlib
import json
import shutil
import subprocess
import tempfile
from pathlib import Path
from weather_video_recovery import FOG_ID, FOG_CREDIT, load_weather
import approved_video_additions as additions

NAMES = {'autumn': ('Autumn Spectrum', 'Φθινόπωρο Spectrum'),
         'carnival': ('Carnival Spectrum', 'Απόκριες Spectrum'),
         'easter': ('Easter Spectrum', 'Πάσχα Spectrum'),
         'spring': ('Spring Spectrum', 'Άνοιξη Spectrum'),
         'summer': ('Summer Spectrum', 'Καλοκαίρι Spectrum'),
         'winter': ('Winter Spectrum', 'Χειμώνας Spectrum')}
PREFIX = 'opsis-review-reconstructed-'
PAGE = '''<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; media-src 'self'; img-src 'self'; style-src 'unsafe-inline'">
<title>OPSIS Spectrum</title><style>html,body{margin:0;width:100%;height:100%;overflow:hidden;background:#10151d}video{display:block;width:100%;height:100%;object-fit:cover}</style></head>
<body><video autoplay muted loop playsinline preload="auto" poster="poster.webp" src="wallpaper.webm"></video></body></html>
'''

def sha(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

def pins(ledger):
    rows = json.loads(ledger.read_text(encoding='utf-8-sig'))['videos']
    result = {x['scene']: x['sha256'] for x in rows}
    if len(rows) != len(NAMES) or set(result) != set(NAMES) or any(len(x)!=64 or any(c not in '0123456789abcdef' for c in x) for x in result.values()):
        raise ValueError('Invalid approved Seasonal R5 ledger')
    return result

def id_for(scene):
    return scene if scene.startswith('opsis-') else PREFIX + scene + '-spectrum'

def core_pins(ledger, weather_ledger=None, extra=None):
    expected=pins(ledger)
    if weather_ledger is not None:
        expected[FOG_ID]=load_weather(weather_ledger)[FOG_ID]['sha256']
    for key,row in (extra or {}).items():
        if key in {id_for(s) for s in expected}:
            raise ValueError('Duplicate built-in stable ID: '+key)
        expected[key]=row['sha256']
    return expected

def category_for(scene, extra=None):
    if scene in (extra or {}): return extra[scene]['category']
    return 'Weather' if scene==FOG_ID else 'Seasonal'

def scope_for(weather_ledger, extra=None):
    base='owner-approved-seasonal-r5-and-fog-v2-review-candidate' if weather_ledger is not None else 'owner-approved-seasonal-r5-review-candidate'
    return base+'-with-approved-additions-v1' if extra else base

def poster(src, dest):
    subprocess.run(['ffmpeg','-v','error','-nostdin','-ss','0','-i',str(src),'-frames:v','1','-vf','scale=640:360','-c:v','libwebp','-quality','90','-y',str(dest)],check=True,timeout=60)

def verify(publish, ledger, weather_ledger=None, extra=None):
    extra=extra or {}
    expected = core_pins(ledger,weather_ledger,extra)
    root = publish / 'wallpapers' / 'builtin-video'
    if root.is_symlink() or not root.is_dir():
        raise ValueError('Unsafe or missing core video root')
    receipt = json.loads((root/'inventory.json').read_text(encoding='utf-8'))
    if receipt['scope'] != scope_for(weather_ledger,extra) or {r['id'] for r in receipt['videos']} != {id_for(s) for s in expected} or len(receipt['videos']) != len(expected):
        raise ValueError('Unexpected built-in video inventory')
    if {p.name for p in root.iterdir()} != {'inventory.json'} | {id_for(s) for s in expected}:
        raise ValueError('Unexpected files in the core video payload')
    rows = {r['id']: r for r in receipt['videos']}
    for scene, digest in expected.items():
        folder=root/id_for(scene)
        files={'wallpaper.webm','poster.webp','index.html','opsis-wallpaper.json'} | ({'attribution.txt'} if scene==FOG_ID or scene in extra else set())
        if folder.is_symlink() or {p.name for p in folder.iterdir()} != files or any(p.is_symlink() for p in folder.iterdir()):
            raise ValueError('Unexpected core wallpaper files: '+scene)
        manifest=json.loads((folder/'opsis-wallpaper.json').read_text(encoding='utf-8'))
        row=rows[id_for(scene)]
        if row['sha256']!=digest or row['bytes']!=(folder/'wallpaper.webm').stat().st_size or row['posterSha256']!=sha(folder/'poster.webp'):
            raise ValueError('Core video receipt mismatch: '+scene)
        if manifest['WallpaperId']!=id_for(scene) or manifest['Category']!=category_for(scene,extra) or manifest['Collection']!='OPSIS 100 3D Wallpapers' or (folder/'index.html').read_text(encoding='utf-8')!=PAGE or not (folder/'poster.webp').stat().st_size or sha(folder/'wallpaper.webm')!=digest:
            raise ValueError('Core wallpaper mismatch: '+scene)
        if scene==FOG_ID and (folder/'attribution.txt').read_text(encoding='utf-8')!=FOG_CREDIT:
            raise ValueError('Fog Valley attribution missing or changed')
        if scene in extra:
            additions.check_bytes(folder/'wallpaper.webm',extra[scene])
            if (folder/'attribution.txt').read_text(encoding='utf-8')!=additions.credit(extra[scene]) or manifest.get('Author')!=extra[scene]['author'] or manifest.get('Name')!=extra[scene]['name'] or manifest.get('NameEl')!=extra[scene]['nameEl']:
                raise ValueError('Approved addition metadata mismatch: '+scene)
    return receipt

def stage(source, publish, ledger, make_poster=poster, weather_ledger=None, extra=None):
    extra=extra or {}
    expected = core_pins(ledger,weather_ledger,extra)
    for scene,digest in expected.items():
        path=source/(scene+'.webm')
        if path.is_symlink() or not path.is_file() or sha(path)!=digest:
            raise ValueError('Missing or modified approved media: '+scene)
        if scene in extra: additions.check_bytes(path,extra[scene])
    parent=publish/'wallpapers'
    parent.mkdir(parents=True,exist_ok=True)
    destination=parent/'builtin-video'
    if destination.exists():
        # Extend only a verified known subset. Unknown or differently pinned content fails closed.
        if additions.unsafe(destination): raise ValueError('Unsafe core video destination')
        old=json.loads((destination/'inventory.json').read_text(encoding='utf-8'))
        oldids={r['id'] for r in old['videos']}
        prior={k:v for k,v in extra.items() if k in oldids}
        receipt=verify(publish,ledger,weather_ledger,prior)
        if set(prior)==set(extra): return receipt
    with tempfile.TemporaryDirectory(prefix='.core-video-',dir=parent) as tmp:
        root=Path(tmp)/'builtin-video';root.mkdir()
        rows=[]
        for scene,digest in expected.items():
            folder=root/id_for(scene);folder.mkdir()
            video=folder/'wallpaper.webm'
            shutil.copyfile(source/(scene+'.webm'),video)
            if sha(video)!=digest: raise ValueError('Copy hash mismatch: '+scene)
            make_poster(video,folder/'poster.webp')
            name,name_el=('Fog Valley V2','Κοιλάδα της ομίχλης V2') if scene==FOG_ID else (extra[scene]['name'],extra[scene]['nameEl']) if scene in extra else NAMES[scene]
            desc='Historical approved Weather V2 · adapted timelapse · Renepick / CC BY-SA 4.0' if scene==FOG_ID else 'Approved Seasonal R5 · Full HD / 60 FPS · local video'
            desc_el='Εγκεκριμένο Weather V2 · διασκευασμένο timelapse · Renepick / CC BY-SA 4.0' if scene==FOG_ID else 'Εγκεκριμένο Seasonal R5 · Full HD / 60 FPS · τοπικό βίντεο'
            manifest=dict(WallpaperId=id_for(scene),Name=name,NameEl=name_el,Category=category_for(scene,extra),Collection='OPSIS 100 3D Wallpapers',Description=desc,DescriptionEl=desc_el,Properties=[])
            if scene in extra:
                item=extra[scene]
                manifest.update(Author=item['author'],Description=item['description'],DescriptionEl=item['descriptionEl'])
                (folder/'attribution.txt').write_text(additions.credit(item),encoding='utf-8')
            if scene==FOG_ID: (folder/'attribution.txt').write_text(FOG_CREDIT,encoding='utf-8')
            (folder/'opsis-wallpaper.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
            (folder/'index.html').write_text(PAGE,encoding='utf-8')
            rows.append(dict(id=id_for(scene),sha256=digest,bytes=video.stat().st_size,posterSha256=sha(folder/'poster.webp')))
        receipt=dict(scope=scope_for(weather_ledger,extra),sourceRun=51290138147,distributionRights='verification-pending',videos=rows)
        (root/'inventory.json').write_text(json.dumps(receipt,indent=2)+'\n',encoding='utf-8')
        # Verify the full candidate before swapping a known prior staged subset.
        verification=Path(tmp)/'verification';verification.mkdir()
        (verification/'wallpapers').mkdir()
        staged=verification/'wallpapers'/'builtin-video'
        root.rename(staged)
        verify(verification,ledger,weather_ledger,extra)
        previous=Path(tmp)/'previous'
        if destination.exists(): destination.rename(previous)
        try: staged.rename(destination)
        except BaseException:
            if previous.exists(): previous.rename(destination)
            raise
    return verify(publish,ledger,weather_ledger,extra)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--source',type=Path)
    p.add_argument('--publish',type=Path,required=True)
    p.add_argument('--ledger',type=Path,required=True)
    p.add_argument('--weather-ledger',type=Path)
    p.add_argument('--additions-ledger',type=Path)
    args=p.parse_args()
    extra=additions.load(args.additions_ledger)
    result=stage(args.source,args.publish,args.ledger,weather_ledger=args.weather_ledger,extra=extra) if args.source else verify(args.publish,args.ledger,args.weather_ledger,extra)
    print(json.dumps(result,indent=2))

if __name__=='__main__': main()
