import hashlib,io,json,subprocess,zipfile,shutil
from pathlib import Path
OUT=Path('pack');OUT.mkdir(exist_ok=True)
b=subprocess.check_output(['gh','api','repos/gs-applabs/Opsis/actions/artifacts/16041624478/zip'])
assert hashlib.sha256(b).hexdigest()=='86134260bd1fd188ffc6c91cb8d2b1b46c84e3ae615683a84e2723d7043b408e'
with zipfile.ZipFile(io.BytesIO(b)) as z:
    assert z.testzip() is None
    for n in z.namelist():
        p=Path(n);assert not p.is_absolute() and '..' not in p.parts
        if n.endswith('/') or 'opsis-100-066' in p.parts:continue
        d=OUT/p;d.parent.mkdir(parents=True,exist_ok=True);d.write_bytes(z.read(n))
inv=json.loads((OUT/'category-inventory.json').read_text())
for e in inv['items']:
    d=OUT/e['id']
    if e['id']=='opsis-100-066':
        d.mkdir(exist_ok=True);e.pop('sha256',None);e['status']='REVISION_REQUIRED';e['ownerApproved']=False
        if Path('out/verification.json').is_file():
            v=json.loads(Path('out/verification.json').read_text())
            assert v['revision']=='R23' and not v['productionAdmission']
            shutil.copytree('out',d,dirs_exist_ok=True);e.update(status='VIDEO_REVIEW',sha256=v['outputSha256'],revision='R23')
    (d/'entry.json').write_text(json.dumps(e,indent=2))
    if (d/'wallpaper.webm').is_file():assert hashlib.sha256((d/'wallpaper.webm').read_bytes()).hexdigest()==e['sha256']
inv['videoCount']=sum((OUT/e['id']/'wallpaper.webm').is_file() for e in inv['items']);inv['productionAdmission']=False
(OUT/'category-inventory.json').write_text(json.dumps(inv,indent=2))
