#!/usr/bin/env python3
"""Local, mask-only correction to the user-supplied Christmas Spectrum video.
Original authoring generator was not recovered. No scene regeneration.
Coordinates measured from the exact supplied video. Source and authentic logo pinned.
"""
import argparse, hashlib, subprocess, math, json
from pathlib import Path
import cv2
import numpy as np
from PIL import Image

SOURCE_SHA='9fa1f9e0e191c9e11e517cdfe1dda643b09330e2b87bdbbdd59d45363f9e9ebd'
# Centers/radii measured in the displayed 1648x928 reference, scaled to source.
# Retain hooks and original outer glass rims; limit the replacement to circular masks.
BALLS=[(1034,212,15),(1100,193,12),(1095,258,21),(1009,280,18),(1134,274,12),
       (1051,318,24),(1150,348,22),(985,400,25),(1094,404,28),(1173,456,31),
       (1014,486,32),(934,618,61),(1089,578,62),(1236,635,65)]
W,H,FPS,FRAMES=1920,1080,60,3600

def sha(p):
    with open(p,'rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def get_sprites(logo):
    img=Image.open(logo).convert('RGBA')
    assert img.getchannel('A').getextrema()==(0,255),'authentic alpha asset expected'
    rgba=np.array(img); src=rgba[...,3]; ys,xs=np.where(src>10)
    rgba=rgba[ys.min():ys.max()+1,xs.min():xs.max()+1]
    sprites=[]
    for i,(cx,cy,r) in enumerate(BALLS):
        x,y=round(cx*W/1648),round(cy*H/928); radius=round(r*W/1648)
        n=radius*2+1; a=cv2.resize(rgba,(n,n),interpolation=cv2.INTER_AREA)
        yy,xx=np.mgrid[-radius:radius+1,-radius:radius+1]; rho=np.hypot(xx,yy)/radius
        # opaque central ribbon, soft transition at rim; retain original gold glass edge.
        alpha=(a[:,:,3]/255.0)*np.clip((.97-rho)/.16,0,1)
        hsv=cv2.cvtColor(a[:,:,:3],cv2.COLOR_RGB2HSV)
        sprites.append((i,x-radius,y-radius,n,hsv,alpha.astype(np.float32),rho))
    return sprites

def apply(frame,reference,sprites,t):
    for i,x,y,n,hsv,alpha,rho in sprites:
        patch=frame[y:y+n,x:x+n]; base=reference[y:y+n,x:x+n]
        # Smooth spectrum cycle returns exactly to the original blue at 60 seconds.
        hue=(28*math.sin(2*math.pi*t/60)+13*math.sin(4*math.pi*t/60))
        h=hsv.copy();h[:,:,0]=(h[:,:,0].astype(np.int16)+round(hue))%180
        rgb=cv2.cvtColor(h,cv2.COLOR_HSV2BGR).astype(np.float32)
        # Preserve major moving foreground occlusions (notably the ship's sail)
        # from original frame in the bottom balls. Original reference is frame 0.
        a=alpha
        if i>=11:
            diff=cv2.absdiff(patch,base).max(axis=2)
            motion=(diff>70).astype(np.uint8)
            motion=cv2.morphologyEx(motion,cv2.MORPH_OPEN,np.ones((5,5),np.uint8))
            count,labels,stats,_=cv2.connectedComponentsWithStats(motion)
            keep=np.zeros_like(motion)
            for k in range(1,count):
                if stats[k,cv2.CC_STAT_AREA]>=90:keep[labels==k]=1
            keep=cv2.GaussianBlur(cv2.dilate(keep,np.ones((3,3),np.uint8)).astype(np.float32),(5,5),0)
            a=alpha*(1-keep)
        a=a[:,:,None]
        patch[:]=np.rint(patch*(1-a)+rgb*a).clip(0,255).astype(np.uint8)
    return frame

def main():
    p=argparse.ArgumentParser();p.add_argument('source',type=Path);p.add_argument('logo',type=Path);p.add_argument('output',type=Path);p.add_argument('--preview',action='store_true');p.add_argument('--seconds',type=float,default=0);a=p.parse_args()
    assert sha(a.source)==SOURCE_SHA,'wrong original video: do not modify another version'
    cap=cv2.VideoCapture(str(a.source));assert cap.isOpened();assert int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))==W and int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))==H and abs(cap.get(cv2.CAP_PROP_FPS)-FPS)<.01 and int(cap.get(cv2.CAP_PROP_FRAME_COUNT))==FRAMES
    ok,reference=cap.read();assert ok
    sprites=get_sprites(a.logo)
    if a.preview:
        cap.set(cv2.CAP_PROP_POS_MSEC,a.seconds*1000);ok,frame=cap.read();assert ok
        original=frame.copy();apply(frame,reference,sprites,a.seconds)
        allowed=np.zeros((H,W),np.uint8)
        for _,x,y,n,_,alpha,_ in sprites:allowed[y:y+n,x:x+n]|=(alpha>0).astype(np.uint8)
        assert not np.any((frame!=original).any(axis=2)&(allowed==0))
        cv2.imwrite(str(a.output),frame);return
    cap.set(cv2.CAP_PROP_POS_FRAMES,0)
    cmd=['ffmpeg','-hide_banner','-loglevel','error','-y','-f','rawvideo','-pix_fmt','bgr24','-s',f'{W}x{H}','-r',str(FPS),'-i','-','-an','-c:v','libvpx-vp9','-crf','25','-b:v','0','-deadline','good','-cpu-used','6','-row-mt','1','-threads','4','-pix_fmt','yuv420p',str(a.output)]
    cv2.setNumThreads(1)
    proc=subprocess.Popen(cmd,stdin=subprocess.PIPE);i=0
    try:
        while True:
            ok,frame=cap.read()
            if not ok:break
            apply(frame,reference,sprites,i/FPS);proc.stdin.write(frame.tobytes());i+=1
            if i%600==0:print(f'{i}/{FRAMES}',flush=True)
    finally:
        proc.stdin.close();code=proc.wait();cap.release()
    assert code==0 and i==FRAMES,(code,i)
    print(json.dumps({'frames':i,'fps':FPS,'size':[W,H],'source_sha256':SOURCE_SHA,'logo_sha256':sha(a.logo),'output_sha256':sha(a.output),'only_ornament_masks':True}))
if __name__=='__main__':main()
