#!/usr/bin/env python3
"""Refresh only changed application logo reveals in their exact R5 videos.
Use the existing R5 authoring renderer for the hero, not a second intro design.
Original audio packets and every decoded pixel outside the hero are preserved.
"""
import hashlib, json, pathlib, subprocess, sys
import cv2
import numpy as np
from PIL import Image, ImageDraw
import render as r
root=pathlib.Path(__file__).resolve().parents[2]
out=root/"r5-app-logo-review"
out.mkdir(exist_ok=True)
W,H=1920,1080
planes=((W,H),(W//2,H//2),(W//2,H//2))
size=W*H*3//2
rect=(720,126,1200,552)
def run(*a): return subprocess.check_output(a)
def blob(path,expected):
    actual=run("git","hash-object",str(path)).decode().strip()
    if actual!=expected: raise ValueError(f"{path}: expected {expected}, got {actual}")
def decoder(path):
    return subprocess.Popen(["ffmpeg","-v","error","-i",str(path),"-map","0:v:0","-pix_fmt","yuv420p","-f","rawvideo","-"],stdout=subprocess.PIPE)
def read_frame(d):
    b=d.stdout.read(size)
    if b and len(b)!=size: raise ValueError("Truncated decoded frame")
    return b
def split(b):
    pos=0
    for w,h in planes:
        n=w*h
        yield np.frombuffer(b,dtype=np.uint8,count=n,offset=pos).reshape(h,w)
        pos+=n
def audio_hash(p):
    return run("ffmpeg","-v","error","-i",str(p),"-map","0:a:0","-c:a","copy","-f","hash","-hash","sha256","-").decode().strip()
specs=[
 ("gearwin","GearWin","wpf/OptimizerWpf/Assets/intro/intro.webm","542030c0cb3c9b902f66fdb4d21fabce0c97850e","wpf/OptimizerWpf/AppIcon.ico","ef2148e2e4e1210d0e6edaf7ca17429a389a98e6","88160d67d5b7d31e8ff23b17fb3b2390ee80969b"),
 ("media","OpsisMediaSuite","renderer/intro/intro.webm","8baea9aed9167ace5dff5dc426f101d7ed186948","icon.ico","fc93d91e2a35d9290019461106875e1c95c50215","df2467a44e6e5b238eb0da801dd39a1574a3e4d7")
]
for variant,repo,video,video_blob,ico,new_blob,old_blob in specs:
    source=root/"_review"/repo/video
    new_ico=root/"_review"/repo/ico
    old_ico=r.P/r.VARIANTS[variant]["logo"]["local"]
    blob(source,video_blob);blob(new_ico,new_blob);blob(old_ico,old_blob)
    old_logo=r.app_logo(variant)
    # Use precisely the same alpha-bounds normalization as existing app_logo.
    original_local=r.VARIANTS[variant]["logo"]["local"]
    r.VARIANTS[variant]["logo"]["local"]=str(new_ico.resolve())
    r.app_logo.cache_clear()
    new_logo=r.app_logo(variant)
    r.VARIANTS[variant]["logo"]["local"]=original_local
    r.app_logo.cache_clear()
    dst=out/repo
    dst.mkdir(exist_ok=True)
    old_logo.save(dst/"old-icon.png");new_logo.save(dst/"new-icon.png")
    old_norm=old_logo.resize((276,276),Image.Resampling.LANCZOS)
    new_norm=new_logo.resize((276,276),Image.Resampling.LANCZOS)
    if np.array_equal(np.asarray(old_norm),np.asarray(new_norm)):
        (dst/"validation.json").write_text(json.dumps({"changed":False,"reason":"Decoded normalized logo pixels unchanged; do not replace R5"},indent=2))
        continue
    get_logo=r.app_logo
    dec=decoder(source)
    target=dst/"intro.webm"
    enc=subprocess.Popen(["ffmpeg","-v","error","-y","-f","rawvideo","-pixel_format","yuv420p","-video_size","1920x1080","-framerate","20","-i","-","-i",str(source),"-map","0:v:0","-map","1:a:0","-c:v","libvpx-vp9","-lossless","1","-deadline","good","-cpu-used","4","-row-mt","1","-threads","4","-c:a","copy",str(target)],stdin=subprocess.PIPE)
    n=0
    while True:
        b=read_frame(dec)
        if not b: break
        if n>240:
            t=n/20
            r.app_logo=lambda k: old_logo if k==variant else get_logo(k)
            old=np.asarray(r.draw(t,variant=variant))
            r.app_logo=lambda k: new_logo if k==variant else get_logo(k)
            new=np.asarray(r.draw(t,variant=variant))
            r.app_logo=get_logo
            x0,y0,x1,y1=rect
            # Verify renderer reproduces original hero (allow R5 compression).
            original=cv2.cvtColor(np.frombuffer(b,np.uint8).reshape(H*3//2,W),cv2.COLOR_YUV2RGB_I420)
            err=np.abs(original[y0:y1,x0:x1].astype(np.int16)-old[y0:y1,x0:x1].astype(np.int16))
            if float(err.mean())>12: raise ValueError(f"{repo}: old R5 hero render differs at {n}: {err.mean():.2f}")
            delta=np.any(old!=new,axis=2).astype(np.uint8)
            # Replace only the old/new icon support plus a soft 4px border.
            if delta[:y0].any() or delta[y1:].any() or delta[:,:x0].any() or delta[:,x1:].any(): raise ValueError("Authoring change escaped hero rectangle")
            mask=cv2.dilate(delta,np.ones((9,9),np.uint8)).astype(np.float32)
            mask=cv2.GaussianBlur(mask,(9,9),1.6)
            mask[:y0]=0;mask[y1:]=0;mask[:,:x0]=0;mask[:,x1:]=0
            rendered=cv2.cvtColor(new,cv2.COLOR_RGB2YUV_I420).tobytes()
            parts=[]
            for j,(a,z) in enumerate(zip(split(b),split(rendered))):
                m=mask if j==0 else cv2.resize(mask,(W//2,H//2),interpolation=cv2.INTER_AREA)
                q=np.rint(a.astype(np.float32)*(1-m)+z.astype(np.float32)*m).astype(np.uint8)
                parts.append(q.tobytes())
            b=b"".join(parts)
        enc.stdin.write(b);n+=1
    enc.stdin.close()
    assert dec.wait()==0 and enc.wait()==0 and n==300
    a,b=decoder(source),decoder(target);count=0;changed=0
    while True:
        x,y=read_frame(a),read_frame(b)
        if not x or not y:
            assert not x and not y
            break
        if count<=240: assert x==y,f"Prefix changed at {count}"
        else:
            for j,(xx,yy) in enumerate(zip(split(x),split(y))):
                k=1 if j==0 else 2
                x0,y0,x1,y1=[v//k for v in rect]
                diff=xx!=yy
                assert not diff[:y0].any() and not diff[y1:].any() and not diff[:,:x0].any() and not diff[:,x1:].any()
                changed+=int(diff.sum())
        count+=1
    assert a.wait()==0 and b.wait()==0 and count==300 and changed>0
    assert audio_hash(source)==audio_hash(target)
    import io
    sheet=Image.new("RGB",(960,4*290),(20,20,20));d=ImageDraw.Draw(sheet)
    for i,t in enumerate((11.95,12.5,13.55,14.95)):
        for j,path in enumerate((source,target)):
            raw=run("ffmpeg","-v","error","-ss",str(t),"-i",str(path),"-frames:v","1","-vf","scale=480:270","-f","image2pipe","-vcodec","png","-")
            sheet.paste(Image.open(io.BytesIO(raw)).convert("RGB"),(j*480,i*290+20))
            d.text((j*480+8,i*290+3),f"{'ORIGINAL' if j==0 else 'CANDIDATE'} {t:.2f}s",fill="white")
    sheet.save(dst/"comparison.png")
    subprocess.run(["ffmpeg","-v","error","-y","-ss","14.95","-i",str(target),"-frames:v","1",str(dst/"poster.png")],check=True)
    (dst/"validation.json").write_text(json.dumps({"changed":True,"sourceVideoBlob":video_blob,"oldIconBlob":old_blob,"newIconBlob":new_blob,"candidateSHA256":hashlib.sha256(target.read_bytes()).hexdigest(),"frames":count,"unchangedFirstFrames":241,"unchangedOutsideHero":True,"audioPacketHash":audio_hash(target),"candidateOnly":True},indent=2))
    print(repo,(dst/"validation.json").read_text())
