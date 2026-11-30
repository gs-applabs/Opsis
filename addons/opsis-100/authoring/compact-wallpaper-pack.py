#!/usr/bin/env python3
"""Compact an already validated staging copy, never the source recovery artifacts.
Keep resolution, video timing, alpha and technical PNG masks. No approval upgrades.
"""
import argparse, collections, hashlib, json, math, re, subprocess
from pathlib import Path
from PIL import Image, ImageChops
import numpy as np

def sha(p):
    with p.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
def info(p): return {"bytes":p.stat().st_size,"sha256":sha(p)}
def command(*args): return subprocess.run(list(map(str,args)),check=True,capture_output=True,text=True).stdout
def read(p): return json.loads(p.read_text(encoding="utf-8-sig"))
def write(p,obj): p.write_text(json.dumps(obj,ensure_ascii=False,indent=2),encoding="utf-8")
def verify(p,record):
    assert info(p)=={"bytes":record["bytes"],"sha256":record["sha256"]},str(p)
def psnr(a,b):
    # Measure visible pixels on black and white backgrounds, not invisible RGB.
    x=np.asarray(a.convert("RGBA"),dtype=np.float32)
    y=np.asarray(b.convert("RGBA"),dtype=np.float32)
    assert np.array_equal(x[:,:,3],y[:,:,3]),"alpha changed"
    alpha=x[:,:,3:4]/255.
    mse=float(np.mean(((x[:,:,:3]-y[:,:,:3])*alpha)**2))
    return 99.0 if mse==0 else 10*math.log10(255*255/mse)
def encode_image(src,dst,quality=90,minimum=37,only_smaller=False):
    before=info(src)
    temp=dst.with_name(dst.name+".compact.tmp")
    with Image.open(src) as original:
        original.load()
        assert getattr(original,"n_frames",1)==1,f"Unexpected animated image {src}"
        rgb=original.convert("RGBA" if "A" in original.getbands() or "transparency" in original.info else "RGB")
        kw={"method":5,"exact":True}
        if original.info.get("icc_profile"): kw["icc_profile"]=original.info["icc_profile"]
        for q in (quality,95,100,None):
            if q is None: rgb.save(temp,format="WEBP",lossless=True,**kw)
            else: rgb.save(temp,format="WEBP",quality=q,**kw)
            with Image.open(temp) as decoded:
                assert decoded.size==original.size
                score=psnr(rgb,decoded)
            if score>=minimum: break
        else: raise ValueError(f"Image quality gate {src}")
    if only_smaller and temp.stat().st_size>=before["bytes"]:
        temp.unlink()
        return dict(before=before,after=before,psnr=99.0,unchanged=True)
    temp.replace(dst)
    if src!=dst: src.unlink()
    return dict(before=before,after=info(dst),psnr=round(score,3),unchanged=False)
def probe(p):
    return json.loads(command("ffprobe","-v","error","-count_frames","-show_streams","-show_format","-of","json",p))
def video(src,dst):
    orig=probe(src); v=next(x for x in orig["streams"] if x["codec_type"]=="video")
    before=info(src)
    temp=dst.with_name(dst.stem+".compact.webm")
    for crf in (27,23):
        command("ffmpeg","-hide_banner","-loglevel","error","-y","-i",src,
                "-map","0:v:0","-map","0:a:0?","-c:v","libvpx-vp9","-b:v","0","-crf",crf,
                "-row-mt","1","-cpu-used","4","-threads","4","-pix_fmt","yuv420p",
                "-fps_mode","passthrough","-c:a","libopus","-b:a","128k",temp)
        result=probe(temp); w=next(x for x in result["streams"] if x["codec_type"]=="video")
        assert w["codec_name"]=="vp9" and (v["width"],v["height"])==(w["width"],w["height"])
        assert int(v["nb_read_frames"])==int(w["nb_read_frames"]),"video frame count changed"
        assert abs(float(orig["format"]["duration"])-float(result["format"]["duration"]))<=.12,"duration changed"
        assert any(x["codec_type"]=="audio" for x in orig["streams"])==any(x["codec_type"]=="audio" for x in result["streams"])
        proc=subprocess.run(["ffmpeg","-hide_banner","-i",str(src),"-i",str(temp),
          "-filter_complex","[0:v]fps=1,setpts=PTS-STARTPTS[a];[1:v]fps=1,setpts=PTS-STARTPTS[b];[a][b]ssim",
          "-an","-f","null","-"],check=True,capture_output=True,text=True)
        scores=re.findall(r"All:([0-9.]+)",proc.stderr)
        assert scores,"SSIM missing"
        score=float(scores[-1])
        if score>=.95: break
    else: raise ValueError(f"Video quality gate {src}: SSIM {score}")
    temp.replace(dst);src.unlink()
    return dict(before=before,after=info(dst),ssim=score,frames=int(v["nb_read_frames"]),
                width=v["width"],height=v["height"],fps=v["r_frame_rate"],duration=float(orig["format"]["duration"]))
def gallery(staged,changes):
    root=staged/"payload"; inventory=read(staged/"inventory.json")
    for f in inventory["files"]: verify(root/f["path"],f)
    for theme in inventory["themes"]:
        folder=root/theme["folder"]
        mapping={}
        # Preserve both original Signature posters with distinct names and retain the
        # original PNG's precedence in the canonical poster.webp.
        if (folder/"poster.webp").exists() and (folder/"poster.png").exists():
            old=folder/"poster.webp"; new=folder/"poster-alternate.webp"
            assert not new.exists()
            old.rename(new);mapping["poster.webp"]="poster-alternate.webp"
        for p in sorted(folder.rglob("*")):
            if not p.is_file(): continue
            if p.suffix.lower() in {".png",".jpg",".jpeg"}:
                target=p.with_suffix(".webp")
                assert not target.exists(),f"Image collision {target}"
                old=p.name
                record=encode_image(p,target,quality=91,minimum=37)
                changes.append(dict(group="gallery",path=str(target.relative_to(root)),**record))
                mapping[old]=target.name
            elif p.suffix.lower()==".mp4":
                target=p.with_suffix(".webm"); assert not target.exists()
                old=p.name; record=video(p,target)
                changes.append(dict(group="gallery",path=str(target.relative_to(root)),**record))
                mapping[old]=target.name
        # All recovered media names are local to the scene directory. One-pass
        # replacement avoids turning a converted poster into the alternate.
        if mapping:
            pattern=re.compile(r"(?<![A-Za-z0-9_.-])("+"|".join(re.escape(k) for k in sorted(mapping,key=len,reverse=True))+r")(?![A-Za-z0-9_.-])",re.I)
            lower={k.casefold():v for k,v in mapping.items()}
            for p in folder.rglob("*"):
                if p.suffix.lower() not in {".html",".js",".css",".json",".md",".txt",".svg"}:continue
                raw=p.read_text(encoding="utf-8-sig")
                new=pattern.sub(lambda m:lower[m.group().casefold()],raw)
                if "wallpaper.mp4" in mapping: new=new.replace("video/mp4","video/webm")
                if new!=raw:p.write_text(new,encoding="utf-8")
                if re.search(r"\.(?:mp4|png|jpe?g)(?=[\"'\s?#<)]|$)",new,re.I):
                    raise ValueError(f"Unresolved old media reference in {p}")
    files=[dict(path=p.relative_to(root).as_posix(),**info(p)) for p in sorted(root.rglob("*")) if p.is_file()]
    assert len(inventory["themes"])==112 and len([f for f in files if f["path"].endswith(".webm")])==2
    assert not any(Path(f["path"]).suffix.lower() in {".mp4",".png",".jpg",".jpeg"} for f in files)
    for t in inventory["themes"]: assert (root/t["folder"]/"poster.webp").is_file()
    inventory["files"]=files
    inventory["videos"]=[f["path"] for f in files if f["path"].endswith(".webm")]
    inventory["source"]="derived compact copy of verified recovered 1.3.0; original hashes retained separately"
    write(staged/"inventory.json",inventory)
def weather(root,changes):
    report=read(root/"PREVIEW-REPORT.json")
    assert len(report)==49 and len({r["id"] for r in report})==49
    for row in report:
        folder=root/row["id"]
        assert row["status"]=="preview-installed-payload"
        for name,digest in row["sha256"].items():assert sha(folder/name)==digest
        for name in ("master.webp","dawn.webp","day.webp","golden.webp","blue.webp","night.webp","poster.jpg"):
            src=folder/name;dst=src.with_suffix(".webp")
            record=encode_image(src,dst,quality=90 if name!="master.webp" else 94,minimum=37 if name!="master.webp" else 39,only_smaller=src==dst)
            changes.append(dict(group="weather",path=str(dst.relative_to(root)),**record))
        # Keep the grayscale technical mask byte-for-byte; the host expects PNG.
        assert sha(folder/"sky-mask.png")==row["sha256"]["sky-mask.png"]
        receipt=read(folder/"preview.json")
        assert receipt["status"]=="review-preview"
        receipt["masterSha256"]=sha(folder/"master.webp")
        write(folder/"preview.json",receipt)
        attribution=read(folder/"attribution.json")
        attribution["changes"]=str(attribution.get("changes",""))+"; compact WebP encoding, unchanged dimensions and alpha; original review assets preserved."
        write(folder/"attribution.json",attribution)
        row["sha256"]={p.name:sha(p) for p in sorted(folder.iterdir()) if p.is_file()}
    write(root/"PREVIEW-REPORT.json",report)
    assert not list(root.rglob("*.jpg")) and not list(root.rglob("*.jpeg"))
def total(root):return sum(p.stat().st_size for p in root.rglob("*") if p.is_file())
def main():
    p=argparse.ArgumentParser()
    for arg in ("staged","preview","report"):p.add_argument("--"+arg,type=Path,required=True)
    a=p.parse_args()
    changes=[];before={"gallery":total(a.staged/"payload"),"weather":total(a.preview)}
    gallery(a.staged,changes);weather(a.preview,changes)
    after={"gallery":total(a.staged/"payload"),"weather":total(a.preview)}
    result=dict(before=before,after=after,bytesSaved=sum(before.values())-sum(after.values()),changes=changes,
                note="49 grayscale technical masks remain PNG; originals unchanged; review status unchanged")
    write(a.report,result)
    print(json.dumps({k:v for k,v in result.items() if k!="changes"}),flush=True)
if __name__=="__main__":main()
