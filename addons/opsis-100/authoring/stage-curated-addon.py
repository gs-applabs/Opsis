#!/usr/bin/env python3
"""Stage four recovered originals and archive exactly 100 legacy prototypes.
No installed files are modified. Output is REVIEW only, not a certified installer."""
import argparse, hashlib, json, re, zipfile
from pathlib import Path, PurePosixPath
BASE="dd1f8d02f22487ceb0dfe032d64dede8439259f724efcf242eec3510626326d6"
ORIGINAL="86476f09d018ade35bb60c1d4f88ed9bbe669cf69da2e8665e325bd25ffe7f91"
PINS={"opsis-spectrum-inox-rails/wallpaper.mp4":"2f58fa17b2b811958ee3b9273a1e77f765d3342b062dd31b5c44d45d8809570f","opsis-christmas-spectrum/wallpaper.webm":"54b73c9d92d32ae441227f3d627e7a4104d37eda38a29de1ed411b893078ee4e","opsis-volos-lantern-spectrum/wallpaper.webm":"01a9aa5e757a148b9f5d9865a4b5b87df98682bb50dbe39b4ec72aa997f6b775","opsis-cinematic-mechanical-time/wallpaper.webm":"b0fb3f5b024ed6a1fc250e6e395bc08ac01dc37adb59266f50223c201bf2ab40"}
def sha(b):return hashlib.sha256(b).hexdigest()
def digest(p):
    with open(p,"rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def ensure(v,msg):
    if not v:raise ValueError(msg)
def write(z,n,data):
    z.writestr(n,data,compress_type=zipfile.ZIP_STORED if n.endswith((".webm",".mp4",".webp",".png",".jpg")) else zipfile.ZIP_DEFLATED)
def obj(z,n):return json.loads(z.read(n).decode("utf-8-sig"))
def manifest_id(z,n):
    m=obj(z,n);return m.get("WallpaperId",m.get("wallpaperId"))
def audit_paths(z):
    seen=set()
    for n in z.namelist():
        p=PurePosixPath(n)
        ensure(not p.is_absolute() and ".." not in p.parts and "\\" not in n and ":" not in n and n.casefold() not in seen,"Unsafe ZIP path: "+n)
        seen.add(n.casefold())
def build(base,originals,out):
    ensure(digest(base)==BASE,"Unexpected baseline")
    ensure(digest(originals)==ORIGINAL,"Unexpected originals")
    out.mkdir(parents=True,exist_ok=True)
    with zipfile.ZipFile(base) as b,zipfile.ZipFile(originals) as o:
        audit_paths(b);audit_paths(o)
        inv=obj(b,"staged/inventory.json"); ts=inv["themes"]
        ids={t["id"] for t in ts}
        ensure(len(ts)==len(ids)==112,"Unexpected baseline theme count")
        old=[t for t in ts if re.fullmatch(r"opsis-100-\d{3}",t["id"])]
        ensure({t["id"] for t in old}=={f"opsis-100-{i:03d}" for i in range(1,101)},"Unexpected prototype set")
        folders={t["folder"] for t in old}
        records={f["path"]:f for f in inv["files"]}
        ensure(set(records)=={n[len("staged/payload/"):] for n in b.namelist() if n.startswith("staged/payload/") and not n.endswith("/")},"Baseline paths differ")
        for t in ts:ensure(manifest_id(b,"staged/payload/"+t["folder"]+"/opsis-wallpaper.json")==t["id"],"Baseline ID mismatch")
        changes={"opsis-christmas-spectrum/"+n:"Original-1.4.6-overlay/payload/"+n for n in ("wallpaper.webm","poster.webp")}
        additions=["opsis-spectrum-inox-rails","opsis-volos-lantern-spectrum","opsis-cinematic-mechanical-time"]
        for src,target in [("Inox-V4",additions[0]),("Original-1.4.6-overlay/payload/"+additions[1],additions[1]),("Original-1.4.6-overlay/payload/"+additions[2],additions[2])]:
            ensure(target not in ids,"Duplicate added ID")
            for n in o.namelist():
                if n.startswith(src+"/") and not n.endswith("/"):changes[target+"/"+n[len(src)+1:]]=n
            ensure(manifest_id(o,changes[target+"/opsis-wallpaper.json"])==target,"Added manifest mismatch")
        for n,h in PINS.items():ensure(sha(o.read(changes[n]))==h,"Original hash mismatch "+n)
        active=[t for t in ts if t["folder"] not in folders]+[{"id":x,"folder":x} for x in additions]
        ensure(len(active)==15,"Curated count mismatch")
        a_rec=[];q_rec=[]
        with zipfile.ZipFile(out/"OPSIS-1.4.6-Curated-Core-REVIEW.zip","w") as a,zipfile.ZipFile(out/"OPSIS-100-Legacy-Prototypes-ARCHIVE.zip","w") as q:
            for n,f in sorted(records.items()):
                data=b.read("staged/payload/"+n)
                ensure(len(data)==f["bytes"] and sha(data)==f["sha256"],"Baseline hash mismatch "+n)
                if n.split("/")[0] in folders:write(q,"payload/"+n,data);q_rec.append(f)
                elif n not in changes:write(a,"payload/"+n,data);a_rec.append(f)
            for n,s in sorted(changes.items()):
                data=o.read(s);write(a,"payload/"+n,data);a_rec.append({"path":n,"bytes":len(data),"sha256":sha(data)})
            for z,entries,rec,status in [(a,active,a_rec,"REVIEW_ONLY"),(q,old,q_rec,"ARCHIVE_ONLY")]:
                write(z,"inventory.json",json.dumps({"status":status,"themes":entries,"files":rec,"windowsInstallerCertified":False},indent=2).encode())
        with zipfile.ZipFile(out/"OPSIS-1.4.6-Europe-Preview-Unchanged.zip","w") as p:
            prev=obj(b,"preview/PREVIEW-REPORT.json");ensure(len(prev)==49,"Unexpected preview count")
            for e in prev:
                for n,h in e["sha256"].items():ensure(sha(b.read("preview/"+e["id"]+"/"+n))==h,"Preview hash mismatch")
            for n in b.namelist():
                if n.startswith("preview/") and not n.endswith("/"):write(p,n,b.read(n))
    for p in out.glob("*.zip"):
        with zipfile.ZipFile(p) as z:
            ensure(z.testzip() is None,"Output CRC mismatch")
            if "inventory.json" in z.namelist():
                for f in obj(z,"inventory.json")["files"]:ensure(sha(z.read("payload/"+f["path"]))==f["sha256"],"Output hash mismatch")
    print("REVIEW staging complete: 15 active, 100 archived, 49 unchanged preview scenes")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("baseline",type=Path);p.add_argument("originals",type=Path);p.add_argument("out",type=Path);a=p.parse_args();build(a.baseline,a.originals,a.out)
