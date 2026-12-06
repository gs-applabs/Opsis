#!/usr/bin/env python3
"""Read-only, source-preserving recovery of historical OPSIS seasonal media from Git objects."""
import argparse, hashlib, io, json, os, re, subprocess, zipfile
from pathlib import Path, PurePosixPath
TARGET = re.compile(r'(opsis.*(?:spectrum|seasonal|inox|autumn|carnival|summer|spring|winter|easter)|(?:spectrum|seasonal).*(?:r6|v[1-7]|source|generator|authoring|part[-_ ]?[ab])|(?:autumn|carnival|summer|spring|winter|easter)[-_ ]*(?:spectrum|v[1-7])|v4make\.py)', re.I)
ARCHIVE = re.compile(r'(?:wallpaper|spectrum|seasonal|addon|add-on|authoring|recovery|handoff)',re.I)
MEDIA = {'.mp4','.webm','.mov','.avi','.mkv','.png','.webp','.jpg','.jpeg','.py','.json','.html','.zip','.7z','.rar','.tar','.gz'}
MAX = 600*1024**2
def git(repo,*args,**kw):
    return subprocess.check_output(['git','-C',str(repo),*args],**kw)
def sha(data):
    return hashlib.sha256(data).hexdigest()
def scan(repo,out):
    repo=Path(repo);out=Path(out);out.mkdir(parents=True,exist_ok=True)
    records=[];errors=[];seen=set();count=0;blob_count=0;matched=0
    refs=git(repo,'for-each-ref','--format=%(refname) %(objectname)').decode().splitlines()
    # Enumerate reachable objects from every fetched branch and tag, not just HEAD.
    objects=git(repo,'rev-list','--objects','--all').decode(errors='replace').splitlines()
    def save(data, path, oid, member=None):
        h=sha(data); ext=PurePosixPath(member or path).suffix.lower()
        f=out/'candidates'/(h+ext)
        f.parent.mkdir(exist_ok=True)
        if not f.exists():f.write_bytes(data)
        records.append(dict(path=path,gitObject=oid,archiveMember=member,sha256=h,bytes=len(data),savedAs=str(f.relative_to(out)),approval='UNVERIFIED_HISTORICAL_CANDIDATE'))
    for line in objects:
        oid,sep,path=line.partition(' ')
        if not sep or oid in seen:continue
        count+=1
        suf=PurePosixPath(path).suffix.lower()
        if suf not in MEDIA:continue
        if not TARGET.search(path) and not (suf=='.zip' and ARCHIVE.search(path)) and not (suf in {'.mp4','.webm'} and 'wallpaper' in path.lower()):continue
        seen.add(oid)
        # Exclude explicitly rejected substitutes and known non-seasonal history without marking them originals.
        if re.search(r'(seasonal-r7|recovery-r7|REVIEW|reproduction)',path,re.I):continue
        try:
            if git(repo,'cat-file','-t',oid).strip()!=b'blob':continue
            size=int(git(repo,'cat-file','-s',oid))
            if size>MAX:errors.append(dict(path=path,reason='oversize',bytes=size));continue
            data=git(repo,'cat-file','blob',oid)
            blob_count+=1
            if suf=='.zip':
                try:
                    with zipfile.ZipFile(io.BytesIO(data)) as z:
                        for m in z.infolist():
                            if m.is_dir() or m.file_size>MAX:continue
                            if TARGET.search(m.filename) and PurePosixPath(m.filename).suffix.lower() in MEDIA:
                                if re.search(r'(seasonal-r7|recovery-r7|REVIEW|reproduction)',m.filename,re.I):continue
                                save(z.read(m),path,oid,m.filename);matched+=1
                except zipfile.BadZipFile:errors.append(dict(path=path,reason='invalid zip or pointer'))
            if TARGET.search(path):
                save(data,path,oid);matched+=1
            elif suf in {'.mp4','.webm'}:
                # Generic payload media: keep as candidate only when a seasonal parent path matches.
                records.append(dict(path=path,gitObject=oid,sha256=sha(data),bytes=len(data),approval='GENERIC_MEDIA_REQUIRES_IDENTIFICATION'))
        except Exception as e:errors.append(dict(path=path,reason=str(e)[:400]))
    report=dict(repository=str(repo),refCount=len(refs),refs=refs,objectsWithPaths=count,uniqueCandidateBlobsInspected=blob_count,matched=matched,candidates=records,errors=errors)
    (out/'recovery-index.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n')
    print(json.dumps({k:report[k] for k in ('repository','refCount','objectsWithPaths','uniqueCandidateBlobsInspected','matched')})+' errors='+str(len(errors)))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('repository');p.add_argument('output');a=p.parse_args();scan(a.repository,a.output)
