#!/usr/bin/env python3
"""Source-based cinematic adaptations. No production admission; no claim of original NASA authorship.
Use authentic distinct full-HD motion sources, never the rejected R9 geometry.
"""
import argparse, hashlib, json, math, subprocess
from pathlib import Path
from fractions import Fraction
import cv2
import numpy as np
W,H,FPS,N=1920,1080,60,1800
ROOT=Path(__file__).parent
CFG=json.loads((ROOT/'sources.json').read_text())
def run(args):return subprocess.check_output(args)
def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def probe(p,frames=False):
    a=['ffprobe','-v','error']
    if frames:a+=['-count_frames']
    return json.loads(run(a+['-show_streams','-show_format','-of','json',str(p)]))
def ff(args):subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y',*args],check=True)
def frame(p,t):
    b=run(['ffmpeg','-v','error','-ss',str(t),'-i',str(p),'-frames:v','1','-vf','scale=480:270','-f','image2pipe','-vcodec','png','-threads','1','-'])
    f=cv2.imdecode(np.frombuffer(b,np.uint8),1)
    if f is None:raise ValueError('Frame decode failed')
    return f
def main(i,p,out):
    cfg=CFG[str(i)];out.mkdir(parents=True,exist_ok=True)
    if cfg.get('file'):
        from urllib.parse import quote
        n=cfg['file'].replace(' ','_');h=hashlib.md5(n.encode()).hexdigest();cfg['url']='https://upload.wikimedia.org/wikipedia/commons/'+h[0]+'/'+h[:2]+'/'+quote(n,safe='')
    assert cfg.get('render'), 'Preview-only source needs a verified excerpt first'
    if cfg.get('sha1'):
        with p.open('rb') as f:assert hashlib.file_digest(f,'sha1').hexdigest()==cfg['sha1'],'Source checksum mismatch'
    if cfg.get('inputSha256'):assert sha(p)==cfg['inputSha256'],'Source adaptation checksum mismatch'
    spec=probe(p);v=next(s for s in spec['streams'] if s['codec_type']=='video')
    w,h=int(v['width']),int(v['height']);dur=float(spec['format']['duration'])
    fps=float(Fraction(v['avg_frame_rate']))
    if min(w/1920,h/1080)<1 or dur<4 or fps<15:raise ValueError('Source fails native FHD/motion gate')
    crop='scale=1920:1080:force_original_aspect_ratio=increase:flags=lanczos,crop=1920:1080,setsar=1'
    # Loop a source explicitly described as periodic. Other footage receives a two-second
    # tail-to-head dissolve, not a ping-pong reversal. Review visible ghosts/cuts manually.
    mode=cfg['mode'];length=30 if mode=='native-loop' else 32
    # When a native loop includes a duplicate final frame, drop its extra frame from the source.
    start=float(cfg.get('start',0));effective=min(dur-start,float(cfg.get('maxSeconds',dur)))
    assert effective>=4,'Source excerpt too short'
    if mode=='native-loop' and v.get('nb_frames','').isdigit():
        count=int(v['nb_frames'])
        if count>2 and count%2==1:effective=(count-1)/fps
    rate=fps*effective/length
    interp='fps=60' if rate>=60 else 'framerate=fps=60:interp_start=0:interp_end=255:scene=100'
    normal=f'trim=start={start:.8f}:duration={effective:.8f},setpts=(PTS-STARTPTS)*{length/effective:.12f},{interp},{crop},format=yuv420p'
    if cfg.get('visibleCredit'):
        # Credit is legible and non-removable during playback, as required by the source.
        text=cfg['visibleCredit'];assert all(c.isalnum() or c in ' /().-' for c in text)
        normal+=",drawtext=fontfile=/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf:text='"+text+"':fontsize=21:fontcolor=white:box=1:boxcolor=black@0.55:boxborderw=6:x=w-tw-24:y=h-th-24"
    dest=out/'wallpaper.webm'
    enc=['-an','-sn','-dn','-c:v','libvpx-vp9','-deadline','realtime','-cpu-used','7','-row-mt','1','-threads','4','-crf','20','-b:v','0','-pix_fmt','yuv420p','-frames:v','1800',str(dest)]
    if mode=='native-loop':
        ff(['-i',str(p),'-map','0:v:0','-vf',normal+',tpad=stop_mode=clone:stop_duration=0.1',*enc])
    else:
        f=('[0:v]'+normal+',tpad=stop_mode=clone:stop_duration=0.1,split=2[a][b];'
            '[a]trim=start_frame=120:end_frame=1920,setpts=PTS-STARTPTS,fps=60[body];'
            '[b]trim=end_frame=120,setpts=PTS-STARTPTS,fps=60[head];'
            '[body][head]xfade=transition=fade:duration=2:offset=28,format=yuv420p,tpad=stop_mode=clone:stop_duration=0.05[video]')
        ff(['-i',str(p),'-filter_complex_threads','1','-filter_complex',f,'-map','[video]',*enc])
    d=probe(dest,True);s=next(x for x in d['streams'] if x['codec_type']=='video')
    assert len(d['streams'])==1 and (s['codec_name'],s['width'],s['height'],s['avg_frame_rate'],int(s['nb_read_frames']))==('vp9',W,H,'60/1',N),s
    assert abs(float(d['format']['duration'])-30)<.05
    subprocess.run(['ffmpeg','-v','error','-xerror','-i',str(dest),'-f','null','-'],check=True)
    times=[0,7.5,15,22.5,29.95]
    frames=[frame(dest,t) for t in times]
    a=frames[0].astype(np.float32)
    motion=[float(np.mean(np.abs(a-x.astype(np.float32)))) for x in frames[1:]]
    assert max(motion)>.20,'Insufficient measured motion'
    boundary=float(np.mean(np.abs(a-frames[-1].astype(np.float32))))
    # Bound hard loop cuts. The residual and the dissolve remain subject to visual review.
    assert boundary<18,(cfg['name'],boundary)
    cv2.imwrite(str(out/'contact-sheet.jpg'),np.hstack(frames))
    ff(['-ss','7.5','-i',str(dest),'-frames:v','1','-c:v','libwebp','-quality','92',str(out/'poster.webp')])
    manifest={'WallpaperId':f'opsis-100-{i:03d}','Name':cfg['name'],'Author':cfg['credit']+'; OPSIS wallpaper adaptation','Category':cfg.get('category','Space'),'Collection':'OPSIS Cinematic R12 REVIEW','Description':'Adapted from credited scientific animation. Visual, source rights and host playback acceptance pending.','Properties':[]}
    (out/'opsis-wallpaper.json').write_text(json.dumps(manifest,indent=2))
    (out/'index.html').write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;background:#000;overflow:hidden}video{width:100%;height:100%;object-fit:cover}</style><video autoplay muted loop playsinline poster="poster.webp" src="wallpaper.webm"></video>')
    report={'id':manifest['WallpaperId'],'source':cfg,'sourceSha256':sha(p),'sourceWidth':w,'sourceHeight':h,'sourceFps':fps,'sourceDuration':dur,'sourceExcerptStart':start,'sourceExcerptDuration':effective,'effectiveSourceFpsAfterRetime':rate,'frameRateMethod':interp,'sourceLoopMethod':mode,'loopBoundaryMAE':boundary,'sampleMotionMAE':motion,'renderedFrames':N,'outputSha256':sha(dest),'status':'REVIEW_ONLY','productionAdmission':False,'visualApproval':False,'hostPlaybackVerified':False,'technicalSpec':s,'sourceCreditRequired':True}
    (out/'verification.json').write_text(json.dumps(report,indent=2))
    (out/'ATTRIBUTION.txt').write_text(cfg['credit']+'\n'+cfg['page']+'\n'+cfg['url']+'\n'+cfg['license']+'\nSource-specific license applies; attribution and modifications are preserved.\nModified: retimed, silent, loop-adapted, VP9 encoded. No NASA endorsement.\n')
    print(json.dumps(report,indent=2))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('id',type=int);a.add_argument('source',type=Path);a.add_argument('output',type=Path);q=a.parse_args();main(q.id,q.source,q.output)
