import hashlib,io,json,subprocess,zipfile,shutil
from pathlib import Path
def sha(p):
    with open(p,'rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
OUT=Path('out');OUT.mkdir(exist_ok=True)
b=subprocess.check_output(['gh','api','repos/gs-applabs/Opsis/actions/artifacts/16038165718/zip'])
assert hashlib.sha256(b).hexdigest()=='32edf0d080bc55b0e6142d66466c8509c681f49d90d6866474006a310ec8ee62'
with zipfile.ZipFile(io.BytesIO(b)) as z:
    assert z.testzip() is None
    for n in z.namelist():
        p=Path(n);assert not p.is_absolute() and '..' not in p.parts
        if n.endswith('/'):continue
        dest=OUT/p;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(z.read(n))
inv=json.loads((OUT/'category-inventory.json').read_text())
for e in inv['items']:
    i=int(e['id'][-3:]);d=OUT/e['id'];new=Path('new')/('OPSIS-R19-'+str(i)+'-REVIEW')
    if i in (64,66,67,70) and (new/'wallpaper.webm').is_file():
        v=json.loads((new/'verification.json').read_text());h=sha(new/'wallpaper.webm')
        assert v['id']==e['id'] and h==v['outputSha256'] and not v['productionAdmission']
        shutil.copytree(new,d,dirs_exist_ok=True);e.update(status='VIDEO_REVIEW',sha256=h);e.pop('candidates',None)
    (d/'entry.json').write_text(json.dumps(e,indent=2))
    if (d/'wallpaper.webm').is_file():assert sha(d/'wallpaper.webm')==e['sha256']
assert len(inv['items'])==10 and len({e['id'] for e in inv['items']})==10
hashes=[e['sha256'] for e in inv['items'] if (OUT/e['id']/'wallpaper.webm').exists()]
assert len(hashes)==len(set(hashes))
inv['videoCount']=len(hashes);inv['productionAdmission']=False
(OUT/'category-inventory.json').write_text(json.dumps(inv,indent=2));print('Weather actual video count:',len(hashes))
