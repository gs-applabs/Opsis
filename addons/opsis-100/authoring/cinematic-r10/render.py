#!/usr/bin/env python3
"""Native FHD cinematic reinterpretations of ten legacy themes. REVIEW only.
Self-contained procedural assets, no paid API or external imagery. Fixed camera;
periodic motion on separate physical/artistic layers. Not astronomical simulation."""
import argparse, hashlib, json, math, subprocess
from pathlib import Path
import cv2
import numpy as np
W,H,FPS,SECONDS=1920,1080,60,30
TAU=2*math.pi
cv2.setNumThreads(1)
SCENES={1:"helix-loom",2:"kinetic-origami",3:"topographic-bloom",5:"modular-cells",6:"bauhaus-orbit",7:"moire-chamber",9:"particle-choreography",10:"cymatic-sand"}
def noise(rng,w,h,octaves):
    a=np.zeros((h,w),np.float32)
    for k,g in octaves:
        a+=g*cv2.resize(rng.standard_normal((max(2,round(k*h/w)),k)).astype(np.float32),(w,h),interpolation=cv2.INTER_CUBIC)
    return a
def curve(a):
    a=np.clip(a,0,1);return a*a*(3-2*a)
def film(a):
    a=np.maximum(a,0)
    return np.uint8(np.clip((a*(2.51*a+.03)/(a*(2.43*a+.59)+.14))**(1/2.2)*255,0,255))
def grid(w,h):
    y,x=np.mgrid[:h,:w].astype(np.float32)
    return x,y
def bg(seed,kind=0):
    rng=np.random.default_rng(seed)
    x,y=grid(W,H); nx=(x-W/2)/W;ny=(y-H/2)/H
    f=noise(rng,W,H,[(5,.53),(17,.24),(43,.14),(130,.08),(410,.035)])
    band=np.exp(-((ny+.32*nx)/.22)**2)
    haze=np.maximum(f+.25,0)*band
    rgb=np.zeros((H,W,3),np.float32)+[.0014,.0008,.00065]
    rgb+=haze[:,:,None]*np.array([.008,.003,.0019],np.float32)
    if kind==1:
        f2=noise(rng,W,H,[(4,.55),(13,.28),(35,.12),(130,.06)])
        cloud=np.maximum(f+.25,0)**1.5*np.exp(-((nx+.12)**2/.25+(ny-.06)**2/.20))
        cloud2=np.maximum(f2+.12,0)**1.7*band
        rgb+=cloud[:,:,None]*np.array([.16,.037,.089],np.float32)
        rgb+=cloud2[:,:,None]*np.array([.052,.083,.15],np.float32)
        dust=np.clip(.7+.9*f2,0.12,1)
        rgb*=dust[:,:,None]
    for _ in range(3700):
        i,j=int(rng.integers(3,W-3)),int(rng.integers(3,H-3))
        b=float(rng.power(.20))*.45+.004
        c=np.array([1.13,.97,.77],np.float32) if rng.random()<.54 else np.array([.68,.87,1.10],np.float32)
        rgb[j,i]+=b*c
        if b>.23:
            rgb[j-1:j+2,i]+=b*c*.22;rgb[j,i-1:i+2]+=b*c*.22
    return film(rgb)
def blend(dst,src,alpha,cx,cy):
    h,w=alpha.shape[:2];x=round(cx-w/2);y=round(cy-h/2)
    l=max(x,0);r=min(x+w,W);u=max(y,0);b=min(y+h,H)
    if r<=l or b<=u:return
    q=src[u-y:b-y,l-x:r-x]; a=alpha[u-y:b-y,l-x:r-x,None].astype(np.float32)
    dst[u:b,l:r]=np.uint8(np.clip(dst[u:b,l:r]*(1-a)+q*a,0,255))
# Individually authored abstract material studies. Fixed camera, periodic physical-inspired motion.
class Study:
    def __init__(self,i):
        self.i=i
        x,y=grid(W,H);self.x=(x-W/2)/H;self.y=(y-H/2)/H
        self.r=np.hypot(self.x,self.y);self.a=np.arctan2(self.y,self.x)
        self.tex=noise(np.random.default_rng(i),W,H,[(16,.24),(65,.10),(240,.05)])
        self.base=film((.008+.017*np.exp(-self.r**2*5))[:,:,None]*np.array([.78,.86,1.]))
    def frame(self,t):
        x,y,r,a=self.x,self.y,self.r,self.a;q=TAU*t;i=self.i
        if i==1:
            v=y+.07*np.sin(x*11+q);u=x
            z=np.sin(24*v+3*np.sin(u*8-q)+q)*np.cos(8*u-2*q)
            mask=np.exp(-((v/.32)**4+(u/.74)**6));c=np.array([.75,.48,.19])
        elif i==2:
            u=x+.13*np.sin(q);v=y+.08*np.cos(q)
            z=np.abs(np.sin(12*u+q)*np.cos(13*v-q))
            mask=np.exp(-((u/.65)**6+(v/.42)**6));c=np.array([.36,.68,1.])
        elif i==3:
            h=self.tex*.5+.7*np.exp(-r*r*5)+.2*np.sin(x*7+y*9+q)
            z=np.exp(-((np.sin(h*35))/.17)**2)
            mask=np.exp(-r*r*2);c=np.array([.37,.78,.51])
        elif i==5:
            u=x*12+.28*np.sin(q);v=y*12+.28*np.cos(q)
            dx=np.mod(u+.5,1)-.5;dy=np.mod(v+.5,1)-.5
            z=np.exp(-((np.hypot(dx,dy)-.33)/.07)**2)*(.6+.4*np.sin(u*.5+v*.5+q))
            mask=np.exp(-r*r*2);c=np.array([.92,.47,.29])
        elif i==6:
            z=np.zeros_like(r)
            for k in range(5):
                cx=.32*np.cos(q+k*TAU/5);cy=.23*np.sin(q+k*TAU/5)
                z+=np.exp(-((np.hypot(x-cx,y-cy)-.15)/.025)**2)
            mask=np.exp(-r*r*2);c=np.array([.23,.54,1.])
        elif i==7:
            z=.5+.5*np.cos(75*r+2*np.sin(a*7+q))*np.cos(72*np.hypot(x-.05*np.sin(q),y-.05*np.cos(q)))
            mask=np.exp(-r*r*4);c=np.array([.83,.77,.68])
        elif i==9:
            f=self.base.copy()
            for k in range(950):
                p=k*2.399963;rr=.10+.55*((k%131)/131)**.65
                xx=960+1080*rr*np.cos(p+q*(1+k%2));yy=540+600*rr*np.sin(p+q*(1+k%2))
                cv2.circle(f,(int(xx),int(yy)),1+k%3,(180,155,100),-1,cv2.LINE_AA)
            return f
        elif i==41 or i==42:
            raise ValueError("City scene requires a separately authored environment")
        else:
            z=np.exp(-(np.sin(35*r+2*np.sin(8*a+q))*np.cos(5*a-q)/.12)**2)
            mask=np.exp(-r*r*5);c=np.array([.36,.63,.94])
        z=np.maximum(z,0)*mask
        return film(.01+z[:,:,None]**1.4*c*.55+np.maximum(self.tex,0)[:,:,None]*.014)
def scene(i):
    return Study(i)
def sha(p):
    with open(p,"rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def render(i,out,seconds=SECONDS):
    name=SCENES[i];out.mkdir(parents=True,exist_ok=True)
    s=scene(i);n=seconds*FPS
    first=s.frame(0);end=s.frame(1)
    assert first.shape==(H,W,3) and first.dtype==np.uint8
    loop=float(np.mean(np.abs(first.astype(np.float32)-end.astype(np.float32))))
    assert loop<1.0,(name,loop)
    path=out/"wallpaper.webm"
    p=subprocess.Popen(["ffmpeg","-hide_banner","-loglevel","error","-y","-f","rawvideo","-pix_fmt","bgr24","-s",f"{W}x{H}","-r",str(FPS),"-i","-","-an","-c:v","libvpx-vp9","-deadline","realtime","-cpu-used","7","-row-mt","1","-threads","4","-crf","23","-b:v","0","-pix_fmt","yuv420p",str(path)],stdin=subprocess.PIPE)
    movement=[]
    try:
        for j in range(n):
            f=first if j==0 else s.frame(j/n)
            if j in (n//4,n//2,3*n//4):
                movement.append(float(np.mean(np.abs(f.astype(np.float32)-first.astype(np.float32)))))
            if j==n//4:cv2.imwrite(str(out/"poster.webp"),f,[cv2.IMWRITE_WEBP_QUALITY,94])
            p.stdin.write(f.tobytes())
        p.stdin.close()
        if p.wait()!=0:raise RuntimeError("Encode failed")
    except BaseException:
        p.kill();p.wait();raise
    assert max(movement)>.025,(name,movement)
    spec=json.loads(subprocess.check_output(["ffprobe","-v","error","-count_frames","-select_streams","v:0","-show_entries","stream=codec_name,width,height,avg_frame_rate,nb_read_frames:format=duration","-of","json",str(path)]))
    v=spec["streams"][0]
    assert (v["codec_name"],v["width"],v["height"],v["avg_frame_rate"],int(v["nb_read_frames"]))==("vp9",W,H,"60/1",n),v
    assert abs(float(spec["format"]["duration"])-seconds)<.05
    subprocess.run(["ffmpeg","-v","error","-xerror","-i",str(path),"-f","null","-"],check=True)
    manifest={"WallpaperId":f"opsis-100-{i:03d}","Name":name.replace("-"," ").title(),"Author":"OPSIS","Category":"Abstract" if i<11 else "Cities","Collection":"OPSIS Cinematic Reconstruction R10 REVIEW","Description":"Original cinematic reinterpretation of archived legacy theme. Visual acceptance pending.","Properties":[]}
    (out/"opsis-wallpaper.json").write_text(json.dumps(manifest,indent=2))
    (out/"index.html").write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;background:#000;overflow:hidden}video{width:100%;height:100%;object-fit:cover}</style><video autoplay muted loop playsinline poster="poster.webp" src="wallpaper.webm"></video>')
    report={"id":manifest["WallpaperId"],"scene":name,"status":"REVIEW_ONLY","nativeFrameResolution":[W,H],"renderedFrames":n,"duration":seconds,"format":spec,"sourceLoopMeanAbsoluteError":loop,"motionSampleMeanAbsoluteErrors":movement,"sha256":sha(path),"visualApproval":False,"actualHostPlayback":False,"technique":"Procedural textured cinematic scene and periodic motion; artistic approximation, not physical simulation."}
    (out/"verification.json").write_text(json.dumps(report,indent=2))
    print(json.dumps(report),flush=True)
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("id",type=int,choices=SCENES);p.add_argument("output",type=Path);p.add_argument("--seconds",type=int,default=30);p.add_argument("--preview",action="store_true");a=p.parse_args()
    if a.preview:
        a.output.mkdir(parents=True,exist_ok=True);cv2.imwrite(str(a.output/"preview.png"),scene(a.id).frame(.25))
    else:render(a.id,a.output,a.seconds)
