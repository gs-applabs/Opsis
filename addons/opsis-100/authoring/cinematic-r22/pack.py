import hashlib,io,json,subprocess,zipfile,shutil
from pathlib import Path
OUT=Path('pack');OUT.mkdir(exist_ok=True)
b=subprocess.check_output(['gh','api','repos/gs-applabs/Opsis/actions/artifacts/16042295534/zip'])
assert hashlib.sha256(b).hexdigest()=='c6f7cdf03fc25451cccfe321aec50fbfaeb69c7dd021501abaa0b10a6a0ab631'
rejected={61,63,64,70}
with zipfile.ZipFile(io.BytesIO(b)) as z:
    assert z.testzip() is None
    for n in z.namelist():
        p=Path(n);assert not p.is_absolute() and '..' not in p.parts
        if n.endswith('/'):continue
        if any(f'opsis-100-{i:03d}' in p.parts for i in rejected):continue
        d=OUT/p;d.parent.mkdir(parents=True,exist_ok=True);d.write_bytes(z.read(n))
inv=json.loads((OUT/'category-inventory.json').read_text())
seen=set()
for e in inv['items']:
    i=int(e['id'][-3:]);d=OUT/e['id'];d.mkdir(exist_ok=True)
    if i in rejected:
        e.pop('sha256',None);e['status']='OWNER_REJECTED_REVISION'
        new=Path('new')/f'OPSIS-R22-{i}-REVIEW'
        if (new/'wallpaper.webm').is_file():
            v=json.loads((new/'verification.json').read_text())
            assert v['id']==e['id'] and v['revision']=='R22' and not v['productionAdmission']
            shutil.copytree(new,d,dirs_exist_ok=True);e.update(status='VIDEO_REVIEW',sha256=v['outputSha256'],revision='R22',ownerApproved=False)
    (d/'entry.json').write_text(json.dumps(e,indent=2))
    if (d/'wallpaper.webm').exists():
        h=hashlib.sha256((d/'wallpaper.webm').read_bytes()).hexdigest();assert h==e['sha256'] and h not in seen;seen.add(h)
        assert i!=39
inv['videoCount']=len(seen);inv['productionAdmission']=False
(OUT/'category-inventory.json').write_text(json.dumps(inv,indent=2))
print('Actual Weather review video count:',len(seen))
