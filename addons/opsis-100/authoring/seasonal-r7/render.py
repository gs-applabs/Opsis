#!/usr/bin/env python3
"""Photographic seasonal review render, not recovery of the original approved videos."""
import argparse, hashlib, json, math, shutil, subprocess
from pathlib import Path
from urllib.parse import quote
from urllib.request import Request, urlopen
import cv2
import numpy as np
from scipy.interpolate import PchipInterpolator
W,H,FPS,DURATION=1920,1080,60,60
HERE=Path(__file__).resolve().parent
SCENES=json.loads((HERE/'scenes.json').read_text(encoding='utf-8'))
cv2.setNumThreads(1)
def digest(p,alg='sha256'):
    with open(p,'rb') as f: return hashlib.file_digest(f,alg).hexdigest()
def download(cfg,out):
    fn=cfg['filename'].replace(' ','_')
    h=hashlib.md5(fn.encode()).hexdigest()
    url='https://upload.wikimedia.org/wikipedia/commons/'+h[0]+'/'+h[:2]+'/'+quote(fn,safe='')
    p=out/'source.jpg'
    if not p.exists():
        req=Request(url,headers={'User-Agent':'OPSIS wallpaper authoring review (https://github.com/gs-applabs/Opsis; source attribution preserved)'})
        with urlopen(req,timeout=90) as r,open(p,'wb') as f:
            total=0
            while b:=r.read(1024*1024):
                total+=len(b)
                if total>40*1024*1024: raise ValueError('Photo exceeds quota')
                f.write(b)
    if cfg.get('sha1') and digest(p,'sha1')!=cfg['sha1']: raise ValueError('Source SHA1 mismatch')
    return p,url
def crop_photo(p,anchor):
    raw=cv2.imread(str(p),cv2.IMREAD_COLOR)
    if raw is None: raise ValueError('Cannot decode original photograph')
    sh,sw=raw.shape[:2]; cw=min(sw,int(sh*W/H)); ch=min(sh,int(sw*H/W))
    if cw<W or ch<H: raise ValueError('Native FHD crop unavailable')
    x0=(sw-cw)//2; y0=round((sh-ch)*anchor)
    return cv2.resize(raw[y0:y0+ch,x0:x0+cw],(W,H),interpolation=cv2.INTER_AREA),(sw,sh,x0,y0,cw,ch)
def point(x,y,crop):
    sw,sh,x0,y0,cw,ch=crop
    return (round((x*sw-x0)*W/cw),round((y*sh-y0)*H/ch))
def alpha_over(dst,rgba,x,y,opacity=1.):
    h,w=rgba.shape[:2]; x0=x-w//2; y0=y-h//2; x1=max(0,x0); y1=max(0,y0); x2=min(W,x0+w); y2=min(H,y0+h)
    if x2<=x1 or y2<=y1 or opacity<=0:return
    q=rgba[y1-y0:y2-y0,x1-x0:x2-x0]
    a=q[:,:,3:4].astype(np.float32)*(opacity/255.)
    dst[y1:y2,x1:x2]=np.rint(dst[y1:y2,x1:x2]*(1-a)+q[:,:,:3]*a).astype(np.uint8)
def local_water(base,crop,cfg):
    if not cfg.get('water'):return None
    mask=np.zeros((H,W),np.uint8)
    cv2.fillPoly(mask,[np.array([point(*p,crop) for p in cfg['water']],np.int32)],255)
    mask=cv2.erode(mask,np.ones((13,13),np.uint8))
    # No deformation: only subtle luminance movement inside conservatively isolated water.
    mask=cv2.GaussianBlur(mask,(13,13),3)
    x,y,w,h=cv2.boundingRect(mask)
    if not w or not h:return None
    m=mask[y:y+h,x:x+w].astype(np.float32)/255
    Y,X=np.mgrid[:h,:w].astype(np.float32)
    a=X*.028+Y*.09
    b=X*.051-Y*.07
    return x,y,w,h,m,np.sin(a),np.cos(a),np.sin(b),np.cos(b),base[y:y+h,x:x+w].astype(np.float32)
def water_frame(frame,wave,t):
    if wave is None:return
    x,y,w,h,m,s,c,s2,c2,b=wave
    d=(1.9*(s*math.cos(2*math.pi*19*t)+c*math.sin(2*math.pi*19*t))+1.1*(s2*math.cos(2*math.pi*13*t)+c2*math.sin(2*math.pi*13*t)))*m
    frame[y:y+h,x:x+w]=np.clip(b+d[:,:,None],0,255).astype(np.uint8)
def particle_setup(key):
    rng=np.random.default_rng({'autumn':17,'carnival':19,'winter':23,'easter':29}.get(key,31))
    count={'autumn':25,'carnival':74,'winter':100,'easter':13}.get(key,0)
    return [(rng.random(),rng.random(),rng.integers(1,4),rng.uniform(1,4),rng.random()) for _ in range(count)]
def particles(frame,key,t,ps):
    colors={'autumn':[(32,78,150),(28,112,189),(40,62,107)],'carnival':[(158,77,217),(75,190,228),(192,176,59),(93,78,239)],'easter':[(116,60,178),(149,99,212)]}
    for i,(px,py,n,size,phase) in enumerate(ps):
        f=(py+n*t)%1
        x=int(((px+.025*math.sin(2*math.pi*(t+phase)))%1)*W)
        y=int(f*H)
        if key=='easter':x=int(x*.34);y=int(H*.25+f*H*.60)
        if key=='winter':
            cv2.circle(frame,(x,y),max(1,int(size*.65)),(195,202,210),-1,cv2.LINE_AA)
        else:
            c=colors[key][i%len(colors[key])]
            r=max(1,int(size))
            cv2.ellipse(frame,(x,y),(r,max(1,r//2)),360*(n*t+phase),0,360,c,-1,cv2.LINE_AA)
def sphere_sprite(original,r,angle):
    d=2*r+5
    s=cv2.resize(original,(2*r,2*r),interpolation=cv2.INTER_AREA if 2*r<original.shape[0] else cv2.INTER_CUBIC)
    M=cv2.getRotationMatrix2D((r-.5,r-.5),angle,1)
    M[:,2]+=2.5
    return cv2.warpAffine(s,M,(d,d),flags=cv2.INTER_LINEAR,borderMode=cv2.BORDER_CONSTANT)
def render(key,output,seconds,source=None):
    cfg=SCENES[key];output.mkdir(parents=True,exist_ok=True)
    p,url=download(cfg,output) if source is None else (source,'local source')
    base,crop=crop_photo(p,cfg['anchor'])
    logo=Path('tools/intro/icons/spectrum-blue.png')
    if not logo.is_file():raise ValueError('Recovered original Spectrum texture missing')
    ball=cv2.imread(str(logo),cv2.IMREAD_UNCHANGED)
    if ball is None or ball.ndim!=3 or ball.shape[2]!=4:raise ValueError('Expected genuine RGBA sphere')
    curve=np.array(cfg['curve'],np.float64)
    interp=PchipInterpolator(curve[:,0],curve[:,1:],axis=0)
    wave=local_water(base,crop,cfg)
    ps=particle_setup(key)
    n=seconds*FPS
    out=output/('OPSIS-'+key.capitalize()+'-Spectrum-R7-REVIEW.webm')
    proc=subprocess.Popen(['ffmpeg','-hide_banner','-loglevel','error','-y','-f','rawvideo','-pix_fmt','bgr24','-s',f'{W}x{H}','-r',str(FPS),'-i','-','-an','-c:v','libvpx-vp9','-deadline','realtime','-cpu-used','7','-row-mt','1','-threads','4','-crf','25','-b:v','0','-pix_fmt','yuv420p',str(out)],stdin=subprocess.PIPE)
    try:
        for i in range(n):
            t=i/n; frame=base.copy()
            water_frame(frame,wave,t)
            particles(frame,key,t,ps)
            x,y,r,opacity=interp(t); x,y=point(x,y,crop); r=max(3,round(r*H))
            if key=='carnival' and .12<t<.52:y-=int(14*abs(math.sin(2*math.pi*8*t)))
            if key=='summer':
                # Birds constrained to unobstructed open-water region, away from the bell tower.
                for j in range(3):
                    v=(t+j*.08)%1
                    bx,by=point(.49+.38*v,.19+.035*j+.009*math.sin(2*math.pi*t*3),crop)
                    wing=3+int(2*math.sin(2*math.pi*(20*t+j/3)))
                    cv2.line(frame,(bx-5,by-wing),(bx,by),(66,73,78),1,cv2.LINE_AA)
                    cv2.line(frame,(bx,by),(bx+5,by-wing),(66,73,78),1,cv2.LINE_AA)
            if key in ('spring','autumn') and .58<t<.9:
                q=(t-.58)/.32
                if key=='autumn':q=max(0,(t-.81)/.10)
                cx,cy=point(*((.55,.66) if key=='spring' else (.63,.88)),crop)
                for k in range(3):
                    u=(q+k/3)%1
                    if q>0:
                        cv2.ellipse(frame,(cx,cy),(max(1,int(10+55*u)),max(1,int(2+15*u))),0,0,360,(180,192,192),1,cv2.LINE_AA)
            if opacity>.01:
                sprite=sphere_sprite(ball,r,(-1440*t if key not in ('summer','winter') else -720*t))
                if key=='winter':
                    shadow=cv2.flip(sprite,0); shadow=cv2.resize(shadow,(sprite.shape[1],max(3,r//2)))
                    alpha_over(frame,shadow,x,y+r+3,.19*float(opacity))
                alpha_over(frame,sprite,x,y,float(np.clip(opacity,0,1)))
            if i==n//3:cv2.imwrite(str(output/'poster.webp'),frame,[cv2.IMWRITE_WEBP_QUALITY,91])
            proc.stdin.write(frame.tobytes())
        proc.stdin.close()
        if proc.wait()!=0:raise RuntimeError('FFmpeg encode failed')
    except BaseException:
        proc.kill();proc.wait();raise
    page='https://commons.wikimedia.org/wiki/File:'+quote(cfg['filename'].replace(' ','_'),safe='')
    attribution={'source':page,'download':url,'author':cfg['author'],'license':cfg['license'],'licenseUrl':cfg['licenseUrl'],'modifications':'Native 16:9 crop, original OPSIS sphere composited, procedural particle/light overlays; distinct review candidate, no original-version or photorealistic simulation claim.','historicalTarget':cfg['legacy'],'sourceSha256':digest(p),'sphereSha256':digest(logo),'outputSha256':digest(out),'approval':'REVIEW_ONLY','renderedFrames':n}
    (output/'attribution.json').write_text(json.dumps(attribution,indent=2,ensure_ascii=False),encoding='utf-8')
    return out
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('scene',choices=SCENES);a.add_argument('output',type=Path);a.add_argument('--seconds',type=int,default=60);a.add_argument('--source',type=Path);args=a.parse_args()
    if not 1<=args.seconds<=60:raise ValueError('Duration outside bound')
    print(render(args.scene,args.output,args.seconds,args.source))
