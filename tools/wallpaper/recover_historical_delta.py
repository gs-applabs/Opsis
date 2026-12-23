"""Inventory the pinned historical 1.4.6 payload, export only two distinct review IDs."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import shutil
import tempfile

SPEC = importlib.util.spec_from_file_location('curated', Path(__file__).with_name('recover-curated-review.py'))
curated = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(curated)
REVIEW_IDS = {'opsis-review-ancient-rome-v15', 'opsis-review-cyberpunk-07-santo-domingo'}
HELD_IDS = {'opsis-100-004', *('opsis-100-%03d' % i for i in range(32, 41))}

def inventory(root, staging, output, probe=curated.inspect):
    root = root.resolve(strict=True)
    if not root.is_dir() or output.exists() or curated.unsafe(output):
        raise ValueError('Expected extracted root and new review destination')
    stage = json.loads(staging.read_text(encoding='utf-8-sig'))
    pins = {r['id']: r for r in stage['applied']}
    if len(stage['applied']) != 23 or len(pins) != 23 or not (REVIEW_IDS | HELD_IDS) <= set(pins):
        raise ValueError('Unexpected historical staging inventory')
    items = []
    seen = set()
    for folder in sorted(root.iterdir()):
        if curated.unsafe(folder):
            raise ValueError('Unsafe historical folder')
        if not folder.is_dir():
            continue
        manifest = folder / 'opsis-wallpaper.json'
        if not manifest.is_file():
            continue
        if curated.unsafe(manifest):
            raise ValueError('Unsafe manifest')
        data = json.loads(manifest.read_text(encoding='utf-8-sig'))
        wid = data.get('WallpaperId', data.get('wallpaperId'))
        if not isinstance(wid, str) or not wid or wid.casefold() in seen:
            raise ValueError('Missing or duplicate historical identity')
        seen.add(wid.casefold())
        files = []
        for p in sorted(folder.rglob('*')):
            if curated.unsafe(p) or not p.resolve().is_relative_to(folder.resolve()):
                raise ValueError('Unsafe source path')
            if p.is_file():
                files.append(dict(path=p.relative_to(folder).as_posix(), bytes=p.stat().st_size, sha256=curated.sha(p)))
        status = 'historical-inventory-only'
        if wid in pins:
            pin = pins[wid]
            video = folder / 'wallpaper.webm'
            if folder.name != pin['folder'] or not video.is_file() or curated.sha(video) != pin['video']:
                raise ValueError('Historical staging pin mismatch: '+wid)
            status = 'staging-hash-verified'
        if wid in HELD_IDS:
            status = 'held-review-id-no-export'
        if wid in REVIEW_IDS:
            status = 'distinct-review-id-export-only'
        items.append(dict(id=wid, folder=folder.name, name=data.get('Name', data.get('name')), disposition=status, files=files))
    if len(items) != stage['themes'] or len(items) != 123 or not set(pins) <= {r['id'] for r in items}:
        raise ValueError('Historical manifest membership mismatch')
    videos = []
    for wid in sorted(REVIEW_IDS):
        folder = root / pins[wid]['folder']
        path = folder / 'wallpaper.webm'
        videos.append(dict(id=wid, sha256=pins[wid]['video'], bytes=path.stat().st_size, **probe(path)))
    report = dict(scope='Historical recovery only; no installer admission, approval or rights claim. R9 IDs held.', manifests=len(items), stagingPinsVerified=len(pins), items=items, videos=videos)
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='.historical-delta-', dir=output.parent) as tmp:
        stageout = Path(tmp) / 'review'; stageout.mkdir()
        for row in videos:
            item = next(r for r in items if r['id'] == row['id'])
            dest = stageout / row['id']; dest.mkdir()
            for f in item['files']:
                source = root / item['folder'] / f['path']
                # Preserve published page source and attribution with the video; never run it.
                if source.suffix.lower() not in {'.webm','.webp','.png','.jpg','.jpeg','.json','.md','.txt','.js','.html','.css','.svg','.glb','.gltf','.bin'}:
                    continue
                target = dest / f['path']; target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source, target)
                if curated.sha(target) != f['sha256']:
                    raise ValueError('Review copy mismatch')
        (stageout / 'inventory.json').write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8')
        stageout.rename(output)
    return report

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, required=True)
    parser.add_argument('--staging', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    a = parser.parse_args()
    r = inventory(a.root, a.staging, a.output)
    print(json.dumps({k:v for k,v in r.items() if k != 'items'}, indent=2))
