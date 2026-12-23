#!/usr/bin/env python3
"""Offline review production: periodic, masked YUV illumination, no geometry resampling.
Source videos and IDs are immutable; output is not installer admission.
"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import subprocess
import tempfile
import cv2
import numpy as np

W,H,FPS=1920,1080,60
# Source-space coordinates on the 640x360 reviewed frames, feathered inward.
POLYGONS={
    'autumn': [[(346,258),(362,249),(385,260),(414,272),(449,283),(490,283),(536,291),(569,300),(633,307),(633,355),(447,355),(435,335),(408,320),(384,307),(361,295),(330,292)]],
    'spring': [[(501,241),(525,236),(558,237),(583,241),(612,231),(636,225),(636,271),(611,278),(575,280),(531,277),(502,269)],[(508,294),(545,290),(584,295),(635,288),(635,311),(597,317),(552,310),(520,311)]],
    'summer': [[(473,151),(541,145),(618,143),(635,148),(635,292),(601,286),(557,279),(518,269),(475,262),(469,243),(473,213),(467,181)]]
}
PARAM={'autumn':(17,29,25,11,.9,8.),'spring':(24,42,18,33,.6,11.),'summer':(12,21,32,14,.8,8.)}

def sha(path):
    with path.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def probe(path,count=False):
    args=['ffprobe','-v','error']+(['-count_frames'] if count else [])+['-show_streams','-show_format','-of','json',str(path)]
    data=json.loads(subprocess.check_output(args,timeout=300))
    streams=data['streams']
    if len(streams)!=1 or streams[0]['codec_type']!='video':raise ValueError('Expected single silent video stream')
    return streams[0],float(data['format']['duration'])

class WaterLight:
    def __init__(self,scene):
        polygon=np.zeros((H,W),np.uint8)
        for p in POLYGONS[scene]:cv2.fillPoly(polygon,[np.array(p,np.int32)*3],255)
        interior=cv2.erode(polygon,cv2.getStructuringElement(cv2.MORPH_ELLIPSE,(31,31)))
        mask=cv2.GaussianBlur(interior,(25,25),5).astype(np.float32)/255
        self.mask=np.where(polygon>0,mask,0).astype(np.float32)
        self.outside=self.mask==0
        y,x=np.where(self.mask>0);self.indices=y*W+x;self.uv_indices=(y//2)*(W//2)+x//2
        ax,ay,h1,h2,skew,amp=PARAM[scene];self.h1,self.h2=h1,h2
        x=x.astype(np.float32)/W;y=y.astype(np.float32)/H
        p1=2*np.pi*(ax*x+ay*y+skew*np.sin(2*np.pi*3*x))
        p2=2*np.pi*(ay*x*.5-ax*y+skew*np.cos(2*np.pi*2*y))
        weight=amp*self.mask.ravel()[self.indices]
        self.basis=(np.sin(p1)*weight*.66,np.cos(p1)*weight*.66,np.sin(p2)*weight*.34,np.cos(p2)*weight*.34)
    def apply(self,raw,frame):
        y=np.frombuffer(raw,np.uint8,count=W*H)
        u=np.frombuffer(raw,np.uint8,count=W*H//4,offset=W*H)[self.uv_indices].astype(np.float32)
        v=np.frombuffer(raw,np.uint8,count=W*H//4,offset=W*H*5//4)[self.uv_indices].astype(np.float32)
        theta=2*math.pi*(frame%(60*FPS))/(60*FPS)
        a,b,c,d=self.basis
        wave=a*math.cos(self.h1*theta)-b*math.sin(self.h1*theta)+c*math.cos(self.h2*theta)-d*math.sin(self.h2*theta)
        old=y[self.indices].astype(np.float32)
        # Suppress warm/magenta objects and preserve black and clipped highlights.
        gate=np.clip((153-v)/24,0,1)*np.clip((u+20-v)/32,0,1)*np.clip((old-16)/30,0,1)*np.clip((235-old)/24,0,1)
        new=np.rint(np.clip(old+wave*gate,16,235)).astype(np.uint8)
        # Existing out-of-range pixels must not be changed by legal-range clipping.
        new=np.where((old<16)|(old>235),old,new).astype(np.uint8)
        result=bytearray(raw);target=np.frombuffer(result,np.uint8,count=W*H)
        target[self.indices]=new
        delta=np.abs(new.astype(np.int16)-old.astype(np.int16))
        outside=int(np.count_nonzero((target!=y).reshape(H,W)&self.outside))
        chroma=memoryview(result)[W*H:]!=memoryview(raw)[W*H:]
        if outside or chroma:raise ValueError('Unexpected change outside luma mask')
        return result,int(np.count_nonzero(delta)),int(delta.max())

def render(scene,source,ledger,output,seconds=60):
    rows=json.loads(ledger.read_text(encoding='utf-8-sig'))['videos']
    pins={r['scene']:r['sha256'] for r in rows}
    if len(rows)!=6 or len(pins)!=6 or sha(source)!=pins[scene] or output.exists() or output.suffix.lower()!='.webm' or not 1<=seconds<=60:
        raise ValueError('Input or output not admitted')
    src,duration=probe(source)
    if (src['codec_name'],src['width'],src['height'],src['avg_frame_rate'],src['pix_fmt'])!=('vp9',W,H,'60/1','yuv420p') or abs(duration-60)>.1:
        raise ValueError('Unexpected source media format')
    output.parent.mkdir(parents=True,exist_ok=True);cv2.setNumThreads(1)
    fx=WaterLight(scene);n=seconds*FPS;nb=W*H*3//2;changed=0;maximum=0
    with tempfile.TemporaryDirectory(prefix='.seasonal-',dir=output.parent) as tmp:
        staged=Path(tmp)/'video.webm'
        dec=subprocess.Popen(['ffmpeg','-v','error','-xerror','-nostdin','-threads','2','-i',str(source),'-frames:v',str(n),'-an','-pix_fmt','yuv420p','-threads','1','-f','rawvideo','-'],stdout=subprocess.PIPE)
        enc=subprocess.Popen(['ffmpeg','-v','error','-xerror','-f','rawvideo','-pix_fmt','yuv420p','-s',f'{W}x{H}','-r','60','-i','-','-an','-c:v','libvpx-vp9','-deadline','realtime','-cpu-used','8','-row-mt','1','-threads','3','-crf','16','-b:v','0','-pix_fmt','yuv420p','-color_range','tv',str(staged)],stdin=subprocess.PIPE)
        try:
            for i in range(n):
                raw=dec.stdout.read(nb)
                if len(raw)!=nb:raise ValueError('Short source decode')
                frame,c,m=fx.apply(raw,i);changed+=c;maximum=max(maximum,m)
                enc.stdin.write(frame)
        finally:
            dec.stdout.close();enc.stdin.close();d,e=dec.wait(),enc.wait()
        if d or e or changed==0:raise ValueError('Render failed')
        video,outduration=probe(staged,True)
        if (video['codec_name'],video['width'],video['height'],video['avg_frame_rate'],int(video['nb_read_frames']))!=('vp9',W,H,'60/1',n) or abs(outduration-seconds)>.1:raise ValueError('Output media mismatch')
        subprocess.run(['ffmpeg','-v','error','-xerror','-nostdin','-threads','2','-i',str(staged),'-map','0:v:0','-an','-f','null','-'],check=True,timeout=300)
        # Exclusive output creation: never replace owner-approved media.
        with staged.open('rb') as f,output.open('xb') as g:
            import shutil
            shutil.copyfileobj(f,g)
    result=dict(scene=scene,scope='Review-only luminance layer on approved source; no geometric warp; before-compression per-frame check; no installer admission',sourceSha256=pins[scene],sha256=sha(output),frames=n,seconds=outduration,codec='vp9',width=W,height=H,fps=FPS,checkedFrames=n,outsideMaskLumaChanges=0,chromaChanges=0,changedLumaSamples=changed,maxLumaDelta=maximum,bytes=output.stat().st_size)
    output.with_suffix('.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
    return result

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('scene',choices=POLYGONS);p.add_argument('--source',type=Path,required=True);p.add_argument('--ledger',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--seconds',type=int,default=60)
    a=p.parse_args();print(json.dumps(render(a.scene,a.source,a.ledger,a.output,a.seconds),indent=2))
