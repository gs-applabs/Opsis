#!/usr/bin/env python3
"""Stabilize actual lava footage using only global camera transforms on static rock.
No synthetic animation, texture displacement, frozen plate, reverse playback or dissolve.
"""
import argparse,hashlib,json,math,subprocess
from pathlib import Path
import cv2,numpy as np
W,H=1920,1080
URL='https://upload.wikimedia.org/wikipedia/commons/f/f3/Flowing_Lava_at_Kilauea%2C_Hawaii.webm'
HASH='244d9151b9038258e821f5ba34f75ed65488594dd02cfaa011691d7d2a120333'
cv2.setNumThreads(2)
def sha(p):
    with open(p,'rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def ff(a):subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y',*a],check=True)
def read_gray(f):
    return cv2.cvtColor(cv2.resize(f,(960,540),interpolation=cv2.INTER_AREA),cv2.COLOR_BGR2GRAY)
def rock_mask():
    # Fixed regions checked against all twelve source samples; do not track the lava or crust being formed.
    m=np.zeros((540,960),np.uint8)
    m[30:130,20:920]=255
    m[130:260,20:140]=255
    m[130:480,865:940]=255
    return m
def register(p):
    cap=cv2.VideoCapture(str(p));fps=cap.get(cv2.CAP_PROP_FPS)
    assert 29<fps<31
    cap.set(cv2.CAP_PROP_POS_FRAMES,round(17*fps))
    ok,first=cap.read();assert ok and first.shape==(H,W,3)
    cap.set(cv2.CAP_PROP_POS_FRAMES,0)
    ref=read_gray(first);mask=rock_mask();orb=cv2.ORB_create(4000,fastThreshold=12)
    k0,d0=orb.detectAndCompute(ref,mask)
    bf=cv2.BFMatcher(cv2.NORM_HAMMING)
    matrices=[];res=[];inliers=[]
    n=int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
    assert n>=round(30*fps)
    for i in range(n):
        ok,f=cap.read()
        if not ok:break
        g=read_gray(f)
        k,d=orb.detectAndCompute(g,None)
        assert d is not None
        good=[]
        for pair in bf.knnMatch(d,d0,k=2):
            if len(pair)==2 and pair[0].distance<.75*pair[1].distance:
                a=pair[0];good.append(a)
        assert len(good)>=25,(i,'insufficient rock features',len(good))
        a=np.float32([k[x.queryIdx].pt for x in good]);b=np.float32([k0[x.trainIdx].pt for x in good])
        M,ins=cv2.estimateAffinePartial2D(a,b,method=cv2.RANSAC,ransacReprojThreshold=2.0,maxIters=3000,confidence=.999,refineIters=15)
        assert M is not None and ins.sum()>=20,(i,'registration failed')
        pred=cv2.transform(a[:,None,:],M)[:,0,:]
        err=np.linalg.norm(pred-b,axis=1)[ins.ravel()!=0]
        res.append(float(np.median(err))*2);inliers.append(int(ins.sum()))
        s=math.hypot(M[0,0],M[1,0])
        assert .85<s<1.18 and abs(M[0,2])<180 and abs(M[1,2])<140,(i,M)
        M[:,2]*=2
        matrices.append(M)
    cap.release()
    # Compute the largest fixed 16:9 crop across multiple chronological 30s excerpts.
    # A translated crop is valid; insisting on the optical center wasted the usable
    # intersection. No synthetic border, dynamic crop, or local motion deformation.
    corners=np.float32([[0,0],[W-1,0],[W-1,H-1],[0,H-1]])
    quads=[cv2.transform(corners[:,None,:],M)[:,0,:] for M in matrices]
    count=round(30*fps);best=None
    for start in range(0,len(matrices)-count+1,max(1,round(fps/2))):
        poly=corners.copy()
        for q in quads[start:start+count]:
            _,inter=cv2.intersectConvexConvex(poly,q)
            if inter is None:break
            poly=cv2.convexHull(inter.reshape(-1,2)).reshape(-1,2)
        else:
            for frac in np.arange(.99,.50,-.005):
                ww=int(W*frac)//2*2;hh=int(H*frac)//2*2
                if best and ww*hh<best[0]:break
                # Feasible center is intersection of four translated copies of
                # the common source polygon (each rectangle corner constraint).
                feasible=None
                for dx,dy in [(-ww/2-3,-hh/2-3),(ww/2+3,-hh/2-3),(ww/2+3,hh/2+3),(-ww/2-3,hh/2+3)]:
                    shifted=poly-np.float32([dx,dy])
                    if feasible is None:feasible=shifted
                    else:
                        _,it=cv2.intersectConvexConvex(feasible,shifted)
                        if it is None:feasible=None;break
                        feasible=cv2.convexHull(it.reshape(-1,2)).reshape(-1,2)
                if feasible is None:continue
                center=feasible.mean(axis=0)
                x=round(float(center[0])-ww/2);y=round(float(center[1])-hh/2)
                q=[(x,y),(x+ww-1,y),(x+ww-1,y+hh-1),(x,y+hh-1)]
                if not all(cv2.pointPolygonTest(poly,(float(a),float(b)),False)>=0 for a,b in q):continue
                score=ww*hh
                if best is None or score>best[0]:
                    best=(score,start,(x,y,ww,hh))
                break
    if best is None:raise ValueError('No valid fixed crop for thirty seconds')
    _,start,crop=best
    matrices=matrices[start:start+count];res=res[start:start+count];inliers=inliers[start:start+count]
    assert np.percentile(res,95)<3.5,(np.percentile(res,95),'poor rock registration')
    print('Chosen source frame',start,'fixed crop',crop,'median rock residual',float(np.median(res)),flush=True)
    return fps,matrices,crop,res,inliers,start
def render(p,out,fps,matrices,crop,start):
    x,y,w,h=crop;cap=cv2.VideoCapture(str(p));cap.set(cv2.CAP_PROP_POS_FRAMES,start)
    # Preserve the chronological native samples. Duplicate to 60 FPS for compatibility,
    # not interpolated local lava shapes. Actual motion remains native ~30 FPS.
    enc=subprocess.Popen(['ffmpeg','-hide_banner','-loglevel','error','-y','-f','rawvideo','-pix_fmt','bgr24','-s','1920x1080','-r',str(len(matrices)/30),'-i','-','-vf','fps=60','-frames:v','1800','-an','-c:v','libvpx-vp9','-deadline','realtime','-cpu-used','7','-row-mt','1','-threads','4','-crf','20','-b:v','17M','-maxrate','20M','-bufsize','25M','-pix_fmt','yuv420p',str(out/'wallpaper.webm')],stdin=subprocess.PIPE)
    sheet=[];rawsheet=[]
    try:
        for i,M in enumerate(matrices):
            ok,f=cap.read();assert ok
            a=cv2.warpAffine(f,M,(W,H),flags=cv2.INTER_CUBIC)
            a=cv2.resize(a[y:y+h,x:x+w],(W,H),interpolation=cv2.INTER_CUBIC)
            if i in np.linspace(0,len(matrices)-1,12,dtype=int):
                sheet.append(cv2.resize(a,(480,270)));rawsheet.append(cv2.resize(f,(480,270)))
            if i==len(matrices)//3:cv2.imwrite(str(out/'poster.webp'),a,[cv2.IMWRITE_WEBP_QUALITY,94])
            enc.stdin.write(a.tobytes())
        enc.stdin.close();assert enc.wait()==0
    except BaseException:enc.kill();enc.wait();raise
    finally:cap.release()
    for name,frames in [('contact-sheet.jpg',sheet),('original-contact-sheet.jpg',rawsheet)]:
        cv2.imwrite(str(out/name),np.vstack([np.hstack(frames[k:k+3]) for k in range(0,12,3)]))
def main():
    a=argparse.ArgumentParser();a.add_argument('out',type=Path);a.add_argument('--source',type=Path);q=a.parse_args()
    out=q.out;out.mkdir(parents=True,exist_ok=True)
    p=q.source or out.parent/'original-lava.webm'
    if not q.source:subprocess.run(['curl','-fL','--retry','2','--max-time','420','-A','OPSIS wallpaper review; attribution preserved',URL,'-o',str(p)],check=True)
    assert sha(p)==HASH,'Original source hash mismatch'
    fps,M,crop,res,inliers,start=register(p);render(p,out,fps,M,crop,start)
    dest=out/'wallpaper.webm'
    d=json.loads(subprocess.check_output(['ffprobe','-v','error','-count_frames','-show_streams','-show_format','-of','json',str(dest)]));v=d['streams'][0]
    assert len(d['streams'])==1 and (v['codec_name'],v['width'],v['height'],v['avg_frame_rate'],int(v['nb_read_frames']))==('vp9',W,H,'60/1',1800)
    assert abs(float(d['format']['duration'])-30)<.05
    subprocess.run(['ffmpeg','-v','error','-xerror','-i',str(dest),'-f','null','-'],check=True)
    # The natural change in molten material is deliberately not reversed or dissolved at loop reset.
    report={'id':'opsis-100-019','status':'REVIEW_ONLY','productionAdmission':False,'sourceSha256':sha(p),'sourceUrl':URL,'outputSha256':sha(dest),'sourceFps':fps,'sourceFrames':len(M),'renderedFrames':1800,'technicalSpec':v,'registrationMedianRockResidualPixels':float(np.median(res)),'registrationP95RockResidualPixels':float(np.percentile(res,95)),'minimumInliers':min(inliers),'fixedCrop':list(crop),'cropRescaledToFHD':True,'motion':'Chronological original frames; camera-only global similarity transforms; frame repetition to 60fps; no synthetic motion','loop':'Natural reset at 30 seconds; seamless transition not claimed','sourceExcerptStart':start/fps,'sourceExcerptSeconds':30}
    (out/'verification.json').write_text(json.dumps(report,indent=2))
    (out/'camera-transforms.json').write_text(json.dumps({'crop':list(crop),'affineMatrices':[m.tolist() for m in M],'rockResidualPixels':res,'inliers':inliers}))
    (out/'opsis-wallpaper.json').write_text(json.dumps({'WallpaperId':'opsis-100-019','Name':'Volcanic Crater','Author':'Christoph Strässler; OPSIS camera stabilization','Category':'Nature','Collection':'OPSIS R16 REVIEW','Description':'Original Kilauea lava footage, camera stabilized; CC BY-SA 2.0','Properties':[]},ensure_ascii=False,indent=2))
    (out/'index.html').write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;background:#000;overflow:hidden}video{width:100%;height:100%;object-fit:cover}</style><video autoplay muted loop playsinline poster="poster.webp" src="wallpaper.webm"></video>')
    (out/'ATTRIBUTION.txt').write_text('Christoph Strässler — Flowing Lava at Kilauea, Hawaii\nhttps://commons.wikimedia.org/wiki/File:Flowing_Lava_at_Kilauea%2C_Hawaii.webm\n'+URL+'\nCC BY-SA 2.0 https://creativecommons.org/licenses/by-sa/2.0/\nModifications: global camera stabilization, fixed crop, 30s excerpt, frame-rate conversion by repetition, silent VP9. Adapted media CC BY-SA 2.0.\n',encoding='utf-8')
    print(json.dumps(report,indent=2))
if __name__=='__main__':main()
