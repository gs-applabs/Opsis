"""Fog Valley R23: scan the whole timeline; never trust the earlier fixed top crop."""
import importlib.util,json,subprocess,csv,io,math,shutil,re
from pathlib import Path
import cv2,numpy as np
ROOT=Path(__file__).parent
spec=importlib.util.spec_from_file_location('r16',ROOT.parent/'cinematic-r16-weather'/'render.py')
r=importlib.util.module_from_spec(spec);spec.loader.exec_module(r)
out=Path('out');out.mkdir(exist_ok=True)
url='https://upload.wikimedia.org/wikipedia/commons/8/80/Fog_disappears_over_Koblenz_%28in_Germany%29_in_September_2016_%28time_laps%29.webm'
source=Path('source.webm')
subprocess.run(['curl','-fL','--retry','2','--max-time','420',url,'-o',str(source)],check=True)
assert r.sha(source,'sha1')=='ffccdad2f419366ef768e0b810921376a6bbbee5'
d,v=r.probe(source);assert (v['width'],v['height'])==(1920,1080)
duration=float(d['format']['duration'])
# The source is not accessible to the interactive authoring runtime. One OCR pass
# over a full-timeline contact sheet provides candidate text locations, not final visual approval.
W,H=960,540;G=12;cols=4
times=np.arange(.15,duration-.1,.5).tolist()
rows=math.ceil(len(times)/cols)
sheet=np.full((rows*(H+G),cols*(W+G),3),127,np.uint8)
cap=cv2.VideoCapture(str(source))
for i,t in enumerate(times):
    cap.set(cv2.CAP_PROP_POS_MSEC,t*1000);ok,f=cap.read();assert ok,(i,t)
    x=(i%cols)*(W+G);y=(i//cols)*(H+G)
    sheet[y:y+H,x:x+W]=cv2.resize(f,(W,H),interpolation=cv2.INTER_AREA)
cap.release()
cv2.imwrite(str(out/'source-full-timeline.jpg'),sheet,[cv2.IMWRITE_JPEG_QUALITY,95])
tsv=subprocess.check_output(['tesseract',str(out/'source-full-timeline.jpg'),'stdout','-l','eng','--psm','11','tsv'],text=True,stderr=subprocess.DEVNULL)
(out/'source-text.tsv').write_text(tsv)
boxes=[];words=[]
for a in csv.DictReader(io.StringIO(tsv),delimiter='\t'):
    word=a.get('text','').strip()
    if not word or float(a['conf'])<30 or not re.search(r'[A-Za-z0-9]',word):continue
    x,y,w,h=[int(a[k]) for k in ('left','top','width','height')]
    col=x//(W+G);row=y//(H+G);i=row*cols+col
    if i>=len(times):continue
    xx=x-col*(W+G);yy=y-row*(H+G)
    if xx+w>W or yy+h>H:continue
    # conservative padding includes antialiasing and adjacent characters
    boxes.append([i,max(0,2*xx-32),max(0,2*yy-32),min(1920,2*(xx+w)+32),min(1080,2*(yy+h)+32)])
    words.append({'time':times[i],'text':word,'confidence':float(a['conf']),'box':boxes[-1][1:]})
(out/'text-locations.json').write_text(json.dumps(words,indent=2))
assert any(re.search(r'increas|speed|factor',x['text'],re.I) for x in words),'Known speed caption not detected; cannot safely certify removal'
# Find a single constant 16:9 crop that excludes every detected text box,
# including captions that appear later. If impossible, choose a conservative
# contiguous text-free excerpt rather than deforming the fog.
rects=[b[1:] for b in boxes]
crop=None
for w in range(1920,1535,-16):
    h=w*9//16
    if h%2:continue
    opts=[]
    for y in range(0,1080-h+1,2):
        for x in range(0,1920-w+1,2):
            if all(x+w<=a or x>=c or y+h<=b or y>=d for a,b,c,d in rects):
                opts.append((abs(x-(1920-w)/2)+abs(y-(1080-h)/2),x,y))
    if opts:
        _,x,y=min(opts);crop=(x,y,w,h);break
if crop:
    start=.3;length=min(24,duration-start-.8);method='fixed crop excluding all sampled text boxes'
else:
    dirty={j for i,*_ in boxes for j in (i-2,i-1,i,i+1,i+2)}
    clean=[];run=[]
    for i,t in enumerate(times):
        if i not in dirty:run.append(i)
        elif run:clean.append(run);run=[]
    if run:clean.append(run)
    best=max(clean,key=len,default=[])
    assert len(best)>=20,'No safe crop or sufficiently long text-free excerpt'
    start=times[best[0]]+.25;length=times[best[-1]]-start-.25
    assert length>=9
    crop=(0,0,1920,1080);method='contiguous sampled text-free excerpt with guard interval'
x,y,w,h=crop
# Preserve chronological motion; no frame-specific image warping.
vf=f'trim=start={start}:duration={length},crop={w}:{h}:{x}:{y},setpts=(PTS-STARTPTS)*{31.5/length},scale=1920:1080:flags=lanczos,setsar=1,framerate=fps=60:interp_start=0:interp_end=255:scene=100,format=yuv420p,tpad=stop_mode=clone:stop_duration=0.15'
f=f'[0:v]{vf},split=2[a][b];[a]trim=start_frame=90:end_frame=1890,setpts=PTS-STARTPTS,fps=60[body];[b]trim=end_frame=90,setpts=PTS-STARTPTS,fps=60[head];[body][head]xfade=transition=fade:duration=1.5:offset=28.5,format=yuv420p,tpad=stop_mode=clone:stop_duration=0.1[v]'
dest=out/'wallpaper.webm'
r.ff(['-i',str(source),'-filter_complex_threads','1','-filter_complex',f,'-map','[v]','-an','-c:v','libvpx-vp9','-deadline','good','-cpu-used','5','-row-mt','1','-threads','4','-crf','20','-b:v','10M','-frames:v','1800',str(dest)])
vout=r.validate(dest);motion=r.audit(dest,out)
r.ff(['-ss','2','-i',str(dest),'-frames:v','1','-c:v','libwebp','-quality','92',str(out/'poster.webp')])
# Full output timeline sheet for actual visual review; OCR is not proof of no text.
frames=[r.frame(dest,t) for t in np.arange(.1,30,.5)]
cv2.imwrite(str(out/'output-full-timeline.jpg'),np.vstack([np.hstack(frames[k:k+6]) for k in range(0,60,6)]))
credit=(ROOT.parent/'cinematic-r21'/'Fog-Valley-ATTRIBUTION.txt').read_text().replace('OPSIS R21 fixed crop removing embedded on-image credit','OPSIS R23 text-region exclusion and/or clean source excerpt')
(out/'ATTRIBUTION.txt').write_text(credit)
(out/'opsis-wallpaper.json').write_text(json.dumps({'WallpaperId':'opsis-100-066','Name':'Fog Valley','Author':'Renepick','Category':'Weather','Collection':'OPSIS R23 REVIEW','Description':'Original fog time-lapse adapted under CC BY-SA 4.0; see ATTRIBUTION.txt','Properties':[]},indent=2))
(out/'index.html').write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;overflow:hidden;background:#000}video{width:100%;height:100%;object-fit:cover}</style><video autoplay muted loop playsinline poster="poster.webp" src="wallpaper.webm"></video>')
report={'id':'opsis-100-066','revision':'R23','status':'REVIEW_ONLY','productionAdmission':False,'sourceUrl':url,'sourceSha256':r.sha(source),'outputSha256':r.sha(dest),'technicalSpec':vout,'fixedCrop':list(crop),'sourceExcerpt':[start,length],'method':method,'sourceSamples':len(times),'detectedWords':len(words),'sampleMotionMAE':motion,'textFreeVisualCertification':False,'license':'CC BY-SA 4.0','author':'Renepick'}
(out/'verification.json').write_text(json.dumps(report,indent=2))
print(json.dumps(report,indent=2))
