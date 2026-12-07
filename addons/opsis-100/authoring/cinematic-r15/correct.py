#!/usr/bin/env python3
"""R15 owner corrections. Only IDs 019,033,065. No production admission.
Original credited sources, native FHD output, source-specific attribution.
"""
import argparse,hashlib,json,math,shutil,subprocess
from pathlib import Path
import cv2,numpy as np
W,H,FPS=1920,1080,60
cv2.setNumThreads(2)
ROOT=Path(__file__).parent
CFG=json.loads((ROOT/'sources.json').read_text())
def sha(p):
    with open(p,'rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def ff(a):
    subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y',*a],check=True)
def source(c,work):
    p=Path(c['input']) if 'input' in c else work/'source'
    if 'url' in c:
        subprocess.run(['curl','-fL','--retry','2','--max-time','420','--max-filesize','700000000','-A','OPSIS wallpaper review; attribution preserved',c['url'],'-o',str(p)],check=True)
    assert sha(p)==c['hash'],'Input checksum mismatch'
    return p
def open_encoder(p,n):
    return subprocess.Popen(['ffmpeg','-hide_banner','-loglevel','error','-y','-f','rawvideo','-pix_fmt','bgr24','-s','1920x1080','-r','60','-i','-','-an','-c:v','libvpx-vp9','-deadline','realtime','-cpu-used','6','-row-mt','1','-threads','3','-crf','19','-b:v','0','-pix_fmt','yuv420p','-frames:v',str(n),str(p)],stdin=subprocess.PIPE)
def close_encoder(p):
    p.stdin.close()
    if p.wait()!=0:raise RuntimeError('Encode failed')
def smooth(t):return t*t*(3-2*t)
def fixed_lava(p,out):
    cap=cv2.VideoCapture(str(p));ok,base=cap.read();cap.release()
    assert ok and base.shape==(H,W,3)
    # Derive a soft hot-lava mask from the accepted scene itself. No camera movement:
    # absolutely no pixel changes in the cool-rock region before encoding.
    b,g,r=[base[:,:,i].astype(np.float32) for i in range(3)]
    heat=np.clip((r-g-13)/65,0,1)*np.clip((r-b-23)/70,0,1)*np.clip((r-73)/85,0,1)
    heat=cv2.GaussianBlur(heat,(0,0),3)
    mask=cv2.dilate(heat,np.ones((13,13),np.uint8))
    mask=cv2.GaussianBlur(mask,(0,0),4)
    mask[mask<.018]=0
    x,y,w,h=cv2.boundingRect((mask>0).astype(np.uint8));x=max(0,x-8);y=max(0,y-8);w=min(W-x,w+16);h=min(H-y,h+16)
    roi=base[y:y+h,x:x+w].copy();m=mask[y:y+h,x:x+w];a=heat[y:y+h,x:x+w]
    Y,X=np.mgrid[:h,:w].astype(np.float32)
    ph=.021*X+.027*Y;ph2=.032*X-.017*Y
    s,c=np.sin(ph),np.cos(ph);s2,c2=np.sin(ph2),np.cos(ph2)
    amp=np.minimum(1,m*1.6)
    p0=open_encoder(out,1800)
    fixed=(mask==0);assert fixed.mean()>.28
    motion=[]
    try:
        for i in range(1800):
            t=2*math.pi*i/1800
            wave=s*math.cos(3*t)+c*math.sin(3*t)
            wave2=s2*math.cos(5*t)+c2*math.sin(5*t)
            dx=(2.7*wave+1.2*wave2)*amp;dy=(-2.0*wave+1.1*wave2)*amp
            warped=cv2.remap(roi,X+dx,Y+dy,cv2.INTER_LINEAR,borderMode=cv2.BORDER_REFLECT_101).astype(np.float32)
            # Gentle traveling incandescent bands, only in hot material; no rock warping.
            brightness=(5*wave+3*wave2+4*math.sin(2*t))*a
            warped[:,:,2]+=brightness;warped[:,:,1]+=brightness*.64;warped[:,:,0]+=brightness*.12
            img=base.copy()
            img[y:y+h,x:x+w]=np.clip(roi*(1-m[:,:,None])+warped*m[:,:,None],0,255).astype(np.uint8)
            if i in (0,450,900,1350,1799):
                assert np.array_equal(img[fixed],base[fixed])
                motion.append(float(np.mean(np.abs(img.astype(np.float32)-base.astype(np.float32)))))
            p0.stdin.write(img.tobytes())
        close_encoder(p0)
    except BaseException:p0.kill();p0.wait();raise
    cv2.imwrite(str(out.parent/'motion-mask.png'),np.uint8(mask*255))
    return {'fixedRockPixelFraction':float(fixed.mean()),'unencodedFixedPixelsExact':True,'motionSamples':motion,'method':'Reference still + masked periodic lava-texture flow and heat modulation. Artistic motion reconstruction, not stabilized original moving footage.'}
def motion_video(p,out,c):
    cap=cv2.VideoCapture(str(p));fps=cap.get(cv2.CAP_PROP_FPS)
    assert fps>=15
    start=round(c['start']*fps);count=round(c['duration']*fps)
    cap.set(cv2.CAP_PROP_POS_FRAMES,start)
    # Store only source frames; render all interpolated frames at FHD using optical flow.
    frames=[]
    for i in range(count):
        ok,f=cap.read()
        if not ok:break
        assert f.shape[1]>=W and f.shape[0]>=H
        if f.shape[:2]!=(H,W):f=cv2.resize(f,(W,H),interpolation=cv2.INTER_AREA)
        if c.get('credit'):
            # Preserve the source's required visible credit; do not strip it.
            # Original ESA footage already has a credit, so only add if needed outside video later.
            pass
        frames.append(f)
    cap.release();assert len(frames)>=count-2 and len(frames)>80
    dis=cv2.DISOpticalFlow_create(cv2.DISOPTICAL_FLOW_PRESET_MEDIUM)
    dis.setUseSpatialPropagation(True)
    Y,X=np.mgrid[:H,:W].astype(np.float32)
    cycle=30//c['cycles'];fade=2 if c['cycles']==1 else 1.5
    k=int(fade*60);n=cycle*60+k
    buf=[];prev=-1;flow1=flow2=None
    enc=open_encoder(out.parent/'cycle.webm',cycle*60)
    def gray(f):return cv2.cvtColor(cv2.resize(f,(640,360),interpolation=cv2.INTER_AREA),cv2.COLOR_BGR2GRAY)
    def resizeflow(q):return cv2.resize(q,(W,H),interpolation=cv2.INTER_LINEAR)*3
    try:
        for j in range(n):
            pos=(len(frames)-1)*j/(n-1)
            i=min(int(pos),len(frames)-2);u=pos-i
            A,B=frames[i],frames[i+1]
            if i!=prev:
                ga,gb=gray(A),gray(B);flow1=resizeflow(dis.calc(ga,gb,None));flow2=resizeflow(dis.calc(gb,ga,None));prev=i
            wa=cv2.remap(A,X-flow1[:,:,0]*u,Y-flow1[:,:,1]*u,cv2.INTER_LINEAR,borderMode=cv2.BORDER_REFLECT101)
            wb=cv2.remap(B,X-flow2[:,:,0]*(1-u),Y-flow2[:,:,1]*(1-u),cv2.INTER_LINEAR,borderMode=cv2.BORDER_REFLECT101)
            f=cv2.addWeighted(wa,1-u,wb,u,0)
            if c.get('credit'):
                # Mild detail restoration, not synthetic UHD.
                f=cv2.addWeighted(f,1.18,cv2.GaussianBlur(f,(0,0),.85),-.18,0)
            if j<k:buf.append(f.copy());continue
            if j>=n-k:
                q=j-(n-k);a=smooth(q/max(k-1,1))
                f=cv2.addWeighted(f,1-a,buf[q],a,0)
            if c.get('credit'):
                text=c['credit'];font=cv2.FONT_HERSHEY_SIMPLEX
                (tw,th),bl=cv2.getTextSize(text,font,.55,1)
                cv2.rectangle(f,(W-tw-38,H-th-42),(W-18,H-16),(14,14,14),-1)
                cv2.putText(f,text,(W-tw-29,H-25),font,.55,(245,245,245),1,cv2.LINE_AA)
            enc.stdin.write(f.tobytes())
        close_encoder(enc)
    except BaseException:enc.kill();enc.wait();raise
    ff(['-stream_loop',str(c['cycles']-1),'-i',str(out.parent/'cycle.webm'),'-map','0:v:0','-c','copy','-frames:v','1800',str(out)])
    (out.parent/'cycle.webm').unlink()
    return {'method':'Bidirectional DIS motion-compensated interpolation; full-resolution warps; smoothstep loop dissolve. Mild edge restoration for 033.','sourceFps':fps,'sourceFrames':len(frames),'cycles':c['cycles'],'cycleSeconds':cycle,'sourceExcerptSeconds':c['duration']}
def audit(p,out):
    d=json.loads(subprocess.check_output(['ffprobe','-v','error','-count_frames','-show_streams','-show_format','-of','json',str(p)]));v=d['streams'][0]
    assert len(d['streams'])==1 and (v['codec_name'],v['width'],v['height'],v['avg_frame_rate'],int(v['nb_read_frames']))==('vp9',W,H,'60/1',1800)
    assert abs(float(d['format']['duration'])-30)<.05
    subprocess.run(['ffmpeg','-v','error','-xerror','-i',str(p),'-f','null','-'],check=True)
    cap=cv2.VideoCapture(str(p));frames=[]
    for i in (0,180,360,540,720,900,1080,1440,1799):
        cap.set(cv2.CAP_PROP_POS_FRAMES,i);ok,f=cap.read();assert ok
        if i==360:cv2.imwrite(str(out/'poster.webp'),f,[cv2.IMWRITE_WEBP_QUALITY,94])
        frames.append(cv2.resize(f,(480,270)))
    cap.release()
    cv2.imwrite(str(out/'contact-sheet.jpg'),np.vstack([np.hstack(frames[k:k+3]) for k in (0,3,6)]))
    a=frames[0].astype(np.float32);motion=[float(np.mean(np.abs(f.astype(np.float32)-a))) for f in frames[1:]]
    assert max(motion)>.04 and motion[-1]<18,motion
    return {'technicalSpec':v,'renderedFrames':1800,'sampleMotionMAE':motion,'loopBoundaryMAE':motion[-1],'outputSha256':sha(p)}
def main(i,out):
    c=CFG[str(i)];out.mkdir(parents=True,exist_ok=True)
    work=out.parent/'input';work.mkdir(exist_ok=True)
    prior=Path(c['prior'])
    for n in ('opsis-wallpaper.json','index.html','ATTRIBUTION.txt'):shutil.copyfile(prior/n,out/n)
    p=source(c,work);dest=out/'wallpaper.webm'
    info=fixed_lava(p,dest) if i==19 else motion_video(p,dest,c)
    rep=audit(dest,out)
    m=json.loads((out/'opsis-wallpaper.json').read_text());m['Collection']='OPSIS R15 REVIEW';(out/'opsis-wallpaper.json').write_text(json.dumps(m,indent=2))
    with (out/'ATTRIBUTION.txt').open('a') as f:
        f.write('\nR15 modification: '+info['method']+'\n')
        if i==65:f.write('Credit must appear legibly beside the video in gallery/preview and installer, not in desktop video pixels. © Giles Laurent, gileslaurent.com, License CC BY-SA 4.0.\n')
    if i==65:
        (out/'CREDITS.html').write_text('<!doctype html><meta charset="utf-8"><title>Aurora Curtain credits</title><figure><video controls loop muted playsinline src="wallpaper.webm" style="max-width:100%"></video><figcaption>© Giles Laurent, <a href="https://gileslaurent.com">gileslaurent.com</a>, License <a href="https://creativecommons.org/licenses/by-sa/4.0/">CC BY-SA</a> · adapted by OPSIS</figcaption></figure>',encoding='utf-8')
    rep.update({'id':m['WallpaperId'],'source':c,'sourceSha256':sha(p),'correction':info,'status':'REVIEW_ONLY','productionAdmission':False,'visualApproval':False,'hostPlaybackVerified':False})
    (out/'verification.json').write_text(json.dumps(rep,indent=2,ensure_ascii=False))
    print(json.dumps(rep,ensure_ascii=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('id',type=int,choices=[19,33,65]);a.add_argument('out',type=Path);q=a.parse_args();main(q.id,q.out)
