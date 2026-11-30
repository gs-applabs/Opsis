#!/usr/bin/env python3
"""Stage static Christmas now; replace animated media only with exact verified render.
Original artifact inputs are not altered; use a staging copy.
"""
import argparse, hashlib, json, shutil
from pathlib import Path
from PIL import Image
HERE=Path(__file__).resolve().parent
EXPECTED="a96a5894f2211918cf31fbfb43da42bfd7730bace7559e2e2bdaba15d0343270"
def sha(p):
    with p.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def main():
    p=argparse.ArgumentParser()
    p.add_argument("--staged",type=Path,required=True)
    p.add_argument("--corrected",type=Path)
    a=p.parse_args()
    root=a.staged/"payload"; inv=a.staged/"inventory.json"
    d=json.loads(inv.read_text(encoding="utf-8-sig"))
    assert len(d["themes"])==112
    for f in d["files"]:assert sha(root/f["path"])==f["sha256"]
    if a.corrected and sha(a.corrected)!=EXPECTED:raise ValueError("Wrong corrected animation")
    folder=root/"opsis-christmas-spectrum-static"
    folder.mkdir(exist_ok=False)
    shutil.copyfile(HERE/"christmas-assets/christmas-static.webp",folder/"poster.webp")
    with Image.open(folder/"poster.webp") as im:
        assert im.format=="WEBP"
        im.verify()
    (folder/"index.html").write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;background:#000;overflow:hidden}img{width:100%;height:100%;object-fit:cover}</style><img src="poster.webp" alt="">',encoding="utf-8")
    (folder/"opsis-wallpaper.json").write_text(json.dumps({"wallpaperId":folder.name,"name":"OPSIS Christmas Spectrum Static","nameEl":"OPSIS Χριστουγεννιάτικο Spectrum — Στατικό","category":"Fantasy","collection":"OPSIS 100 3D Wallpapers","author":"GS App Labs","properties":[]},ensure_ascii=False),encoding="utf-8")
    d["themes"].append({"id":folder.name,"folder":folder.name})
    if a.corrected:
        import subprocess
        video=root/"opsis-christmas-spectrum/wallpaper.webm"
        assert video.is_file()
        shutil.copyfile(a.corrected,video)
        subprocess.run(["ffmpeg","-v","error","-y","-i",str(video),"-frames:v","1","-c:v","libwebp","-quality","90",str(video.parent/"poster.webp")],check=True)
    d["files"]=[{"path":x.relative_to(root).as_posix(),"bytes":x.stat().st_size,"sha256":sha(x)} for x in sorted(root.rglob("*")) if x.is_file()]
    d["christmasAnimated"]="corrected-exact" if a.corrected else "original-compact"
    inv.write_text(json.dumps(d,ensure_ascii=False,indent=2),encoding="utf-8")
    print("113 Gallery entries; Christmas animated:",d["christmasAnimated"])
if __name__=="__main__":main()
