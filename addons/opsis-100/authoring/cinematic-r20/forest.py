"""Camera-only registration of the real redwood footage; reject weak tracking."""
import hashlib,json,subprocess
from pathlib import Path
import cv2,numpy as np
from urllib.parse import quote
def render(r,out):
    out.mkdir(parents=True,exist_ok=True)
    name='Redwood Memorial Grove 1 2017-07-07.webm';n=name.replace(' ','_');h=hashlib.md5(n.encode()).hexdigest()
    url='https://upload.wikimedia.org/wikipedia/commons/'+h[0]+'/'+h[:2]+'/'+quote(n,safe='')
    source=out.parent/'redwood.webm'
    subprocess.run(['curl','-fL','--retry','2','--max-time','420',url,'-o',str(source)],check=True)
    assert r.sha(source)=='fc94cee2e0e3837dc42039f1d6a4f1f25d6d3c5a6883a6cbb0a4a15b915d3118'
    cap=cv2.VideoCapture(str(source));fps=cap.get(cv2.CAP_PROP_FPS)
    assert 20<=fps<=120
    cap.set(cv2.CAP_PROP_POS_FRAMES,round(.2*fps))
    ok,ref=cap.read();assert ok and ref.shape==(1080,1920,3)
    gray=lambda f:cv2.cvtColor(cv2.resize(f,(960,540),interpolation=cv2.INTER_AREA),cv2.COLOR_BGR2GRAY)
    orb=cv2.ORB_create(5000,fastThreshold=10);k0,d0=orb.detectAndCompute(gray(ref),None)
    bf=cv2.BFMatcher(cv2.NORM_HAMMING);M=[];errs=[];inliers=[]
    cap.set(cv2.CAP_PROP_POS_FRAMES,round(.2*fps))
    count=round(7.5*fps)
    for i in range(count):
        ok,f=cap.read();assert ok
        k,d=orb.detectAndCompute(gray(f),None);assert d is not None
        pairs=[a for pair in bf.knnMatch(d,d0,k=2) if len(pair)==2 for a,b in [pair] if a.distance<.72*b.distance]
        assert len(pairs)>=35,(i,'few matches')
        a=np.float32([k[x.queryIdx].pt for x in pairs]);b=np.float32([k0[x.trainIdx].pt for x in pairs])
        m,ins=cv2.estimateAffinePartial2D(a,b,method=cv2.RANSAC,ransacReprojThreshold=1.6,maxIters=3000,confidence=.999)
        assert m is not None and ins.sum()>=30,(i,'registration')
        idx=ins.ravel()!=0;err=np.linalg.norm(cv2.transform(a[:,None,:],m)[:,0,:]-b,axis=1)[idx]
        errs.append(float(np.median(err))*2);inliers.append(int(ins.sum()));m[:,2]*=2
        M.append(m)
    cap.release()
    assert np.percentile(errs,95)<3.5
    # Fixed centered crop, never dynamic zoom; validate original bounds for every frame.
    for scale in (.96,.92,.88,.84,.80):
        w=int(1920*scale)//16*16;h=w*9//16;x=(1920-w)//2;y=(1080-h)//2
        corners=np.float32([[x,y],[x+w-1,y],[x+w-1,y+h-1],[x,y+h-1]])
        if all(np.all((q:=cv2.transform(corners[:,None,:],cv2.invertAffineTransform(m))[:,0,:])>2) and np.all(q<np.array([1918,1078])) for m in M):break
    else:raise ValueError('No safe fixed crop')
    intermediate=out.parent/'registered.mkv'
    enc=subprocess.Popen(['ffmpeg','-hide_banner','-loglevel','error','-y','-f','rawvideo','-pix_fmt','bgr24','-s','1920x1080','-r',str(fps),'-i','-','-c:v','ffv1','-threads','4',str(intermediate)],stdin=subprocess.PIPE)
    cap=cv2.VideoCapture(str(source));cap.set(cv2.CAP_PROP_POS_FRAMES,round(.2*fps))
    try:
        for m in M:
            ok,f=cap.read();assert ok
            f=cv2.warpAffine(f,m,(1920,1080),flags=cv2.INTER_CUBIC)
            enc.stdin.write(cv2.resize(f[y:y+h,x:x+w],(1920,1080),interpolation=cv2.INTER_CUBIC).tobytes())
        enc.stdin.close();assert enc.wait()==0
    except BaseException:enc.kill();enc.wait();raise
    finally:cap.release()
    # Chronological forward motion; short dissolve only after global registration.
    duration=11.5;fade=1.5;cycle=10
    vf=f'setpts=(PTS-STARTPTS)*{duration/(count/fps)},framerate=fps=60:interp_start=0:interp_end=255:scene=100,format=yuv420p,tpad=stop_mode=clone:stop_duration=0.15'
    fc=f'[0:v]{vf},split=2[a][b];[a]trim=start_frame=90:end_frame=690,setpts=PTS-STARTPTS,fps=60[body];[b]trim=end_frame=90,setpts=PTS-STARTPTS,fps=60[head];[body][head]xfade=transition=fade:duration=1.5:offset=8.5,format=yuv420p,tpad=stop_mode=clone:stop_duration=0.1[v]'
    clip=out.parent/'cycle.webm';dest=out/'wallpaper.webm'
    r.ff(['-i',str(intermediate),'-filter_complex_threads','1','-filter_complex',fc,'-map','[v]','-an','-c:v','libvpx-vp9','-deadline','good','-cpu-used','5','-row-mt','1','-threads','4','-crf','23','-b:v','10M','-frames:v','600',str(clip)])
    r.ff(['-stream_loop','2','-i',str(clip),'-c','copy','-frames:v','1800',str(dest)])
    v=r.validate(dest);motion=r.audit(dest,out)
    assert dest.stat().st_size<90_000_000
    r.ff(['-ss','2','-i',str(dest),'-frames:v','1','-c:v','libwebp','-quality','92',str(out/'poster.webp')])
    (out/'verification.json').write_text(json.dumps({'id':'opsis-100-014','status':'REVIEW_ONLY','productionAdmission':False,'sourceSha256':r.sha(source),'outputSha256':r.sha(dest),'technicalSpec':v,'sampleMotionMAE':motion,'fixedCrop':[x,y,w,h],'registrationP95Pixels':float(np.percentile(errs,95)),'minInliers':min(inliers),'sourceFPS':fps,'loop':'three forward cycles, registered dissolve; visual ghosting check pending'},indent=2))
    (out/'opsis-wallpaper.json').write_text(json.dumps({'WallpaperId':'opsis-100-014','Name':'Redwood Canopy','Author':'Fastily','Category':'Nature','Collection':'OPSIS R20 REVIEW','Properties':[]},indent=2))
    (out/'ATTRIBUTION.txt').write_text('Fastily — Redwood Memorial Grove 1 2017-07-07\nhttps://commons.wikimedia.org/wiki/File:Redwood_Memorial_Grove_1_2017-07-07.webm\n'+url+'\nCC BY-SA 4.0 https://creativecommons.org/licenses/by-sa/4.0/\nModified: global camera registration, fixed crop, frame interpolation and repeated loop. Same license.\n')
    (out/'index.html').write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;overflow:hidden;background:#000}video{width:100%;height:100%;object-fit:cover}</style><video autoplay muted loop playsinline poster="poster.webp" src="wallpaper.webm"></video>')
