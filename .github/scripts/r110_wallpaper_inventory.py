"""Verify the exact Standard and gallery payload in a fresh publish directory.
Inventory only, not rights or visual approval. No file writes except report.
"""
import argparse, hashlib, json, os, subprocess
from pathlib import Path, PurePosixPath

PREFIX='src/Widgets/wallpaper/'
DEST='widgets/wallpaper/'
def sha(path):
    h=hashlib.sha256()
    with path.open('rb') as f:
        for chunk in iter(lambda:f.read(1024*1024),b''):h.update(chunk)
    return h.hexdigest()
def tracked(root):
    raw=subprocess.check_output(['git','-C',str(root),'ls-tree','-r','-z','HEAD','--',PREFIX])
    out={}
    for entry in raw.split(b'\0'):
        if not entry:continue
        info,name=entry.split(b'\t',1);mode,kind,oid=info.decode('ascii').split()
        path=name.decode('utf-8')
        if not path.startswith(PREFIX) or mode not in ('100644','100755') or kind!='blob':raise ValueError('unsupported tracked entry')
        rel=path[len(PREFIX):]
        if not rel or any(x in ('.','..','') for x in rel.split('/')) or '\\' in rel or ':' in rel:raise ValueError('invalid asset path')
        if rel.casefold() in {p.casefold() for p in out}:raise ValueError('case-colliding asset')
        out[rel]=oid
    if not out:raise ValueError('empty source inventory')
    return out
def blob(path):
    h=hashlib.sha1();h.update(f'blob {path.stat().st_size}\0'.encode('ascii'))
    with path.open('rb') as f:
        for chunk in iter(lambda:f.read(1024*1024),b''):h.update(chunk)
    return h.hexdigest()
def safe_file(root,rel):
    path=root
    for part in PurePosixPath(rel).parts:
        path=path/part
        if path.is_symlink() or getattr(path,'is_junction',lambda:False)():raise ValueError('linked asset: '+rel)
    if not path.is_file():raise ValueError('missing asset: '+rel)
    return path
def inventory(root,publish):
    pins=tracked(root);files=[];errors=[];dest=publish/DEST
    if dest.is_symlink() or getattr(dest,'is_junction',lambda:False)():raise ValueError('linked destination')
    for rel,oid in sorted(pins.items()):
        try:
            src=safe_file(root,PREFIX+rel);out=safe_file(publish,DEST+rel)
            if blob(src)!=oid:raise ValueError('source differs from tracked blob')
            with src.open('rb') as f:
                if f.read(43).startswith(b'version https://git-lfs.github.com/spec/v1'):raise ValueError('LFS pointer, not asset')
            digest=sha(src)
            if digest!=sha(out):raise ValueError('published bytes differ from source')
            kind='preview' if rel.startswith('gallery/') and '.preview.' in rel else 'standard'
            files.append({'path':DEST+rel,'kind':kind,'bytes':out.stat().st_size,'sha256':digest,'sourceGitBlob':oid})
        except (OSError,ValueError) as e:errors.append({'path':rel,'error':str(e)})
    for base,dirs,names in os.walk(dest,followlinks=False):
        for d in dirs:
            p=Path(base)/d
            if p.is_symlink() or getattr(p,'is_junction',lambda:False)():errors.append({'path':p.relative_to(dest).as_posix(),'error':'linked directory'})
        for n in names:
            rel=(Path(base)/n).relative_to(dest).as_posix()
            if rel not in pins:errors.append({'path':rel,'error':'unexpected published asset'})
    counts={k:sum(f['kind']==k for f in files) for k in ('standard','preview')}
    return {'schema':1,'revision':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'expected':len(pins),'verified':len(files),'counts':counts,'files':files,'errors':errors,'passed':not errors and len(files)==len(pins),'scope':'tracked built-in wallpaper publish payload only; not external add-on, installer extraction, rights or visual approval'}
def main():
    p=argparse.ArgumentParser();p.add_argument('--root',type=Path,required=True);p.add_argument('--publish',type=Path,required=True);p.add_argument('--report',type=Path,required=True);a=p.parse_args()
    result=inventory(a.root.resolve(),a.publish.resolve())
    with a.report.open('x',encoding='utf-8') as f:json.dump(result,f,indent=2)
    print(result['counts'], 'verified', result['verified'], 'of',result['expected'])
    return 0 if result['passed'] else 1
if __name__=='__main__':raise SystemExit(main())
