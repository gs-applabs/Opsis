#!/usr/bin/env python3
"""Edit only the original R5 hero transition; no regenerated intro or audio."""
import hashlib, json, pathlib, subprocess, sys
import numpy as np
from PIL import Image, ImageDraw

root=pathlib.Path(__file__).resolve().parents[2]
src=root/"tools/intro/r5/intro.webm"
out=root/"r5-ending-review"
out.mkdir(exist_ok=True)
assert hashlib.sha256(src.read_bytes()).hexdigest()=="085ea37f65ddbd865fbb33a88ce810eb0047d417a62397e719625ae4789317e3"
def run(*a):
    return subprocess.check_output(a)
def probe(p):
    return json.loads(run("ffprobe","-v","error","-show_streams","-show_format","-of","json",str(p)))
p=probe(src); v=next(x for x in p["streams"] if x["codec_type"]=="video")
W,H=1920,1080
assert (v["width"],v["height"],v["r_frame_rate"],v["pix_fmt"])==(W,H,"20/1","yuv420p")
# Original authoring metadata: hero crossfade begins at t=12.0, ends at 13.55.
# Hold actual decoded Spectrum from the preceding frame; preserve the rest of every frame.
start=240
reference=start-1
# Restrict change to the central hero area, above title/caption.
rect=(720,126,1200,552)
planes=((W,H),(W//2,H//2),(W//2,H//2))
def mask(w,h,scale):
    x0,y0,x1,y1=[n//scale for n in rect]
    yy,xx=np.ogrid[y0:y1,x0:x1]
    distance=np.minimum(np.minimum(xx-x0,x1-1-xx),np.minimum(yy-y0,y1-1-yy))
    # Smooth border, with the entire two logos inside the opaque interior.
    a=np.clip(distance/(16/scale),0,1)
    return (x0,y0,x1,y1,np.rint((a*a*(3-2*a))*256).astype(np.int32))
masks=[mask(w,h,1 if i==0 else 2) for i,(w,h) in enumerate(planes)]
size=W*H*3//2
def split(b):
    pos=0
    for w,h in planes:
        n=w*h
        yield np.frombuffer(b,dtype=np.uint8,count=n,offset=pos).reshape(h,w)
        pos+=n
def decoder(p):
    return subprocess.Popen(["ffmpeg","-v","error","-i",str(p),"-map","0:v:0","-pix_fmt","yuv420p","-f","rawvideo","-"],stdout=subprocess.PIPE)
dec=decoder(src)
dest=out/"OPSIS-Intro-R5-Spectrum-ending.webm"
enc=subprocess.Popen(["ffmpeg","-v","error","-y","-f","rawvideo","-pixel_format","yuv420p","-video_size","1920x1080","-framerate","20","-i","-","-i",str(src),"-map","0:v:0","-map","1:a:0","-c:v","libvpx-vp9","-lossless","1","-deadline","good","-cpu-used","4","-row-mt","1","-threads","4","-c:a","copy","-map_metadata","1",str(dest)],stdin=subprocess.PIPE)
def read_frame(d):
    b=d.stdout.read(size)
    if b and len(b)!=size: raise RuntimeError("Truncated decoded frame")
    return b
ref=None; n=0
while True:
    b=read_frame(dec)
    if not b: break
    if n==reference: ref=[x.copy() for x in split(b)]
    if n>=start:
        assert ref is not None
        result=[]
        for a,r,(x0,y0,x1,y1,m) in zip(split(b),ref,masks):
            q=a.copy(); region=a[y0:y1,x0:x1].astype(np.int32)
            q[y0:y1,x0:x1]=((region*(256-m)+r[y0:y1,x0:x1].astype(np.int32)*m+128)//256).astype(np.uint8)
            result.append(q.tobytes())
        b=b"".join(result)
    enc.stdin.write(b);n+=1
enc.stdin.close()
assert dec.wait()==0 and enc.wait()==0 and n==300
# Full decoded comparison: every pre-transition pixel, and all pixels outside
# the central hero rectangle for every later frame, must be identical.
a,b=decoder(src),decoder(dest); count=0; changed=0
while True:
    x,y=read_frame(a),read_frame(b)
    if not x or not y:
        assert not x and not y
        break
    if count<start: assert x==y, f"Prefix changed at frame {count}"
    else:
        for xx,yy,(x0,y0,x1,y1,m) in zip(split(x),split(y),masks):
            diff=xx!=yy
            assert not diff[:y0,:].any() and not diff[y1:,:].any()
            assert not diff[y0:y1,:x0].any() and not diff[y0:y1,x1:].any()
            changed+=int(diff.sum())
    count+=1
assert a.wait()==0 and b.wait()==0 and count==n and changed>0
def audio_hash(p):
    return run("ffmpeg","-v","error","-i",str(p),"-map","0:a:0","-c:a","copy","-f","hash","-hash","sha256","-").decode().strip()
assert audio_hash(src)==audio_hash(dest)
# Inspect the actual source and candidate at the transition and closing frame.
times=[11.95,12.5,13.55,14.95]
sheet=Image.new("RGB",(960,4*290),(20,20,20)); draw=ImageDraw.Draw(sheet)
for i,t in enumerate(times):
    for j,path in enumerate((src,dest)):
        raw=run("ffmpeg","-v","error","-ss",str(t),"-i",str(path),"-frames:v","1","-vf","scale=480:270","-f","image2pipe","-vcodec","png","-")
        import io
        sheet.paste(Image.open(io.BytesIO(raw)).convert("RGB"),(j*480,i*290+20))
        draw.text((j*480+8,i*290+3),f"{'ORIGINAL' if j==0 else 'CANDIDATE'} {t:.2f}s",fill="white")
sheet.save(out/"R5-ending-comparison.png")
(out/"validation.json").write_text(json.dumps({"originalSHA256":hashlib.sha256(src.read_bytes()).hexdigest(),"candidateSHA256":hashlib.sha256(dest.read_bytes()).hexdigest(),"frames":count,"unchangedFirstFrames":start,"changedRegion":rect,"unchangedOutsideHero":True,"audioPacketHash":audio_hash(dest),"candidateOnly":True},indent=2))
print((out/"validation.json").read_text())
