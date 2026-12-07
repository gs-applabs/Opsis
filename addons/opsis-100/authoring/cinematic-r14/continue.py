import argparse,hashlib,io,json,subprocess,zipfile
from pathlib import Path
from urllib.parse import quote
import cv2,numpy as np
ROOT=Path(__file__).parent
CFG=json.loads((ROOT/'sources.json').read_text())
PINS=json.loads((ROOT/'preserve-pins.json').read_text())
def run(a):return subprocess.check_output(a)
def ff(a):subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y',*a],check=True)
def sha(p,alg='sha256'):
    with open(p,'rb') as f:return hashlib.file_digest(f,alg).hexdigest()
def probe(p):
    d=json.loads(run(['ffprobe','-v','error','-count_frames','-show_streams','-show_format','-of','json',str(p)]))
    return d,next(x for x in d['streams'] if x['codec_type']=='video')
def validate(p):
    d,v=probe(p)
    assert (v['codec_name'],v['width'],v['height'],v['avg_frame_rate'],int(v['nb_read_frames']))==('vp9',1920,1080,'60/1',1800),v
    assert len(d['streams'])==1 and abs(float(d['format']['duration'])-30)<.05
    subprocess.run(['ffmpeg','-v','error','-xerror','-i',str(p),'-f','null','-'],check=True)
    return v
def frame(p,t):
    b=run(['ffmpeg','-v','error','-ss',str(t),'-i',str(p),'-frames:v','1','-vf','scale=480:270','-f','image2pipe','-vcodec','png','-threads','1','-'])
    f=cv2.imdecode(np.frombuffer(b,np.uint8),1);assert f is not None
    return f
def audit(p,out):
    frames=[frame(p,t) for t in (0,3,7.5,12,15,19,23,27,29.95)]
    first=frames[0].astype(np.float32)
    mae=[float(np.mean(np.abs(first-f.astype(np.float32)))) for f in frames[1:]]
    cv2.imwrite(str(out/'contact-sheet.jpg'),np.vstack([np.hstack(frames[k:k+3]) for k in (0,3,6)]))
    assert mae[-1]<18 and max(mae)>.2,mae
    return mae
def save(i,out):
    pin=next(x for x in PINS if x['id']==i);out.mkdir(parents=True,exist_ok=True)
    b=run(['gh','api','repos/gs-applabs/Opsis/actions/artifacts/'+str(pin['artifact'])+'/zip'])
    assert hashlib.sha256(b).hexdigest()==pin['archive']
    with zipfile.ZipFile(io.BytesIO(b)) as z:
        assert z.testzip() is None
        if 'source-contact-sheet.jpg' in z.namelist(): (out/'source-contact-sheet.jpg').write_bytes(z.read('source-contact-sheet.jpg'))
        for n in ('wallpaper.webm','poster.webp','contact-sheet.jpg','index.html','opsis-wallpaper.json','verification.json','ATTRIBUTION.txt'):
            (out/n).write_bytes(z.read(n))
    p=out/'wallpaper.webm';assert sha(p)==pin['video']
    prior=json.loads((out/'verification.json').read_text())
    assert prior['id']==f'opsis-100-{i:03d}'
    if p.stat().st_size>90_000_000:
        original=out/'original.webm';p.rename(original)
        ff(['-i',str(original),'-an','-c:v','libvpx-vp9','-deadline','good','-cpu-used','5','-row-mt','1','-threads','4','-b:v','17M','-maxrate','20M','-bufsize','30M','-crf','24','-pix_fmt','yuv420p',str(p)])
        # Original bytes remain in hash-pinned artifact. Compact candidate must pass size & motion again.
        assert p.stat().st_size<90_000_000
        # Compare actual sampled frames, not a claimed lossless conversion.
        errors=[float(np.mean(np.abs(frame(p,t).astype(np.float32)-frame(original,t).astype(np.float32)))) for t in (0,7.5,15,22.5,29.95)]
        assert max(errors)<12,errors
        prior['compactAdaptation']={'originalSha256':pin['video'],'sampledPixelMAE':errors,'originalArtifact':pin['artifact'],'lossless':False}
        original.unlink()
    prior['technicalSpec']=validate(p);prior['sampleMotionMAE']=audit(p,out);prior['outputSha256']=sha(p);prior['productionAdmission']=False
    (out/'verification.json').write_text(json.dumps(prior,indent=2))
def adapt(i,out):
    c=CFG[str(i)];out.mkdir(parents=True,exist_ok=True)
    p=out.parent/'source'
    n=c.get('file')
    if n:
        n=n.replace(' ','_');h=hashlib.md5(n.encode()).hexdigest();url='https://upload.wikimedia.org/wikipedia/commons/'+h[0]+'/'+h[:2]+'/'+quote(n,safe='')
    else:url=c['url']
    subprocess.run(['curl','-fL','--retry','2','--max-time','420','--max-filesize','700000000','-A','OPSIS wallpaper review; attribution preserved',url,'-o',str(p)],check=True)
    if c.get('sha1'):assert sha(p,'sha1')==c['sha1']
    if c.get('sourceHash'):assert sha(p)==c['sourceHash']
    d=json.loads(run(['ffprobe','-v','error','-show_streams','-show_format','-of','json',str(p)]))
    v=next(x for x in d['streams'] if x['codec_type']=='video')
    assert int(v['width'])>=1920 and int(v['height'])>=1080
    start=c['start'];length=min(c['maxSeconds'],float(d['format']['duration'])-start-.05)
    assert length>=4
    frames=[frame(p,float(t)) for t in np.linspace(start,start+length-.1,12)]
    cv2.imwrite(str(out/'source-contact-sheet.jpg'),np.vstack([np.hstack(frames[k:k+3]) for k in range(0,12,3)]))
    if c.get('previewOnly'):
        (out/'source-check.json').write_text(json.dumps({'id':i,'source':c,'sourceSha256':sha(p),'status':'PREVIEW_ONLY'},indent=2));return
    cycles=c['cycles'];cycle=30//cycles;fade=1.5;duration=cycle+fade
    # Use frame-local camera stabilization only for the flagged forest shot; no zoom or enlargement.
    stabilizer='deshake=rx=32:ry=32:edge=original,' if c.get('stabilize') else ''
    # Retiming is limited to one shorter cycle; repeat full encoded cycle, never a frozen frame.
    vf=f'trim=start={start}:duration={length},{stabilizer}setpts=(PTS-STARTPTS)*{duration/length},scale=1920:1080:force_original_aspect_ratio=increase:flags=lanczos,crop=1920:1080,setsar=1,framerate=fps=60:interp_start=0:interp_end=255:scene=100,format=yuv420p,tpad=stop_mode=clone:stop_duration=0.15'
    if c.get('visibleCredit'):
        text=c['visibleCredit'];assert all(x.isalnum() or x in ' /().,-' for x in text)
        vf+=",drawtext=fontfile=/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf:text='"+text+"':fontsize=21:fontcolor=white:box=1:boxcolor=black@0.55:boxborderw=6:x=w-tw-24:y=h-th-24"
    f=f'[0:v]{vf},split=2[a][b];[a]trim=start_frame=90:end_frame={int(duration*60)},setpts=PTS-STARTPTS,fps=60[body];[b]trim=end_frame=90,setpts=PTS-STARTPTS,fps=60[head];[body][head]xfade=transition=fade:duration={fade}:offset={cycle-fade},format=yuv420p,tpad=stop_mode=clone:stop_duration=0.1[v]'
    clip=out.parent/'cycle.webm'
    ff(['-i',str(p),'-filter_complex_threads','1','-filter_complex',f,'-map','[v]','-an','-c:v','libvpx-vp9','-deadline','good','-cpu-used','5','-row-mt','1','-threads','4','-crf','23','-b:v','10M','-maxrate','16M','-bufsize','24M','-frames:v',str(cycle*60),str(clip)])
    dest=out/'wallpaper.webm'
    ff(['-stream_loop',str(cycles-1),'-i',str(clip),'-map','0:v:0','-c','copy','-frames:v','1800',str(dest)])
    spec=validate(dest);motion=audit(dest,out)
    # Check within-cycle motion as well (30s samples can coincide with repeated cycle).
    assert float(np.mean(np.abs(frame(dest,0).astype(np.float32)-frame(dest,cycle*.37).astype(np.float32))))>.15
    assert dest.stat().st_size<90_000_000,'Review output exceeds preservation cap'
    ff(['-ss','2','-i',str(dest),'-frames:v','1','-c:v','libwebp','-quality','92',str(out/'poster.webp')])
    (out/'index.html').write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;overflow:hidden;background:#000}video{width:100%;height:100%;object-fit:cover}</style><video autoplay muted loop playsinline poster="poster.webp" src="wallpaper.webm"></video>')
    (out/'opsis-wallpaper.json').write_text(json.dumps({'WallpaperId':f'opsis-100-{i:03d}','Name':c['name'],'Author':c['credit'],'Category':c['category'],'Collection':'OPSIS R14 REVIEW','Description':'Credited footage adaptation; repeated shorter cycle, review only','Properties':[]},indent=2))
    (out/'ATTRIBUTION.txt').write_text(c['credit']+'\n'+c['page']+'\n'+url+'\n'+c['license']+'\nModified: retiming, interpolation, looping, optional camera stabilization, VP9 encoding. No endorsement.\n')
    (out/'verification.json').write_text(json.dumps({'id':f'opsis-100-{i:03d}','source':c,'sourceSha256':sha(p),'sourceExcerptSeconds':length,'cameraStabilizationApplied':bool(c.get('stabilize')),'sourceFps':v['avg_frame_rate'],'cycleSeconds':cycle,'cycles':cycles,'renderedFrames':1800,'technicalSpec':spec,'sampleMotionMAE':motion,'outputSha256':sha(dest),'status':'REVIEW_ONLY','productionAdmission':False},indent=2))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('mode',choices=['save','adapt']);a.add_argument('id',type=int);a.add_argument('out',type=Path);q=a.parse_args();(save if q.mode=='save' else adapt)(q.id,q.out)
