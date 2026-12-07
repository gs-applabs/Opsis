import hashlib,io,json,subprocess,zipfile,shutil
from pathlib import Path
OUT=Path('pack');OUT.mkdir(exist_ok=True)
b=subprocess.check_output(['gh','api','repos/gs-applabs/Opsis/actions/artifacts/16038582001/zip'])
assert hashlib.sha256(b).hexdigest()=='9d608cd05ad2f8b7df3e4b8890723189e00183c5c7c087ad02363e1d5584aa56'
blocked={61,63,64,66,70}
with zipfile.ZipFile(io.BytesIO(b)) as z:
    assert z.testzip() is None
    for n in z.namelist():
        p=Path(n);assert not p.is_absolute() and '..' not in p.parts
        if n.endswith('/'):continue
        if any(f'opsis-100-{i:03d}' in p.parts for i in blocked):continue
        d=OUT/p;d.parent.mkdir(parents=True,exist_ok=True);d.write_bytes(z.read(n))
inv=json.loads((OUT/'category-inventory.json').read_text())
for e in inv['items']:
    i=int(e['id'][-3:]);d=OUT/e['id']
    if i in blocked:
        e.pop('sha256',None);e.pop('candidates',None)
        e['status']='OWNER_REJECTED_REVISION' if i!=66 else 'REVISION_REQUIRED'
        if i==66 and Path('out/wallpaper.webm').is_file():
            shutil.copytree('out',d,dirs_exist_ok=True);v=json.loads((d/'verification.json').read_text());e.update(status='VIDEO_REVIEW',sha256=v['outputSha256'])
        d.mkdir(exist_ok=True)
    (d/'entry.json').write_text(json.dumps(e,indent=2))
    if (d/'wallpaper.webm').exists():assert hashlib.sha256((d/'wallpaper.webm').read_bytes()).hexdigest()==e['sha256']
assert all(not (OUT/f'opsis-100-{i:03d}'/'wallpaper.webm').exists() for i in (61,63,64,70))
inv['videoCount']=sum((OUT/e['id']/'wallpaper.webm').exists() for e in inv['items']);inv['productionAdmission']=False
(OUT/'category-inventory.json').write_text(json.dumps(inv,indent=2))
print('Actual retained Weather videos:',inv['videoCount'])
