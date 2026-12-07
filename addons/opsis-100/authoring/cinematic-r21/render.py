import importlib.util,json,subprocess
from pathlib import Path
import cv2,numpy as np
ROOT=Path(__file__).parent
spec=importlib.util.spec_from_file_location('r16',ROOT.parent/'cinematic-r16-weather'/'render.py')
r=importlib.util.module_from_spec(spec);spec.loader.exec_module(r)
out=Path('out');out.mkdir(exist_ok=True)
url='https://upload.wikimedia.org/wikipedia/commons/8/80/Fog_disappears_over_Koblenz_%28in_Germany%29_in_September_2016_%28time_laps%29.webm'
source=Path('source.webm')
subprocess.run(['curl','-fL','--retry','2','--max-time','420','-A','OPSIS wallpaper review; attribution preserved',url,'-o',str(source)],check=True)
assert r.sha(source,'sha1')=='ffccdad2f419366ef768e0b810921376a6bbbee5'
d,v=r.probe(source);assert (v['width'],v['height'])==(1920,1080)
# Original visible text is within the first ~66 rows at top left (confirmed from source thumbnail).
# Fixed crop preserves aspect ratio and excludes entire top 80 rows; no temporal inpainting or warping.
crop='1760:990:80:80'
vf='trim=start=0.3:duration=24,crop='+crop+',setpts=(PTS-STARTPTS)*1.3125,scale=1920:1080:flags=lanczos,setsar=1,framerate=fps=60:interp_start=0:interp_end=255:scene=100,format=yuv420p,tpad=stop_mode=clone:stop_duration=0.15'
f=f'[0:v]{vf},split=2[a][b];[a]trim=start_frame=90:end_frame=1890,setpts=PTS-STARTPTS,fps=60[body];[b]trim=end_frame=90,setpts=PTS-STARTPTS,fps=60[head];[body][head]xfade=transition=fade:duration=1.5:offset=28.5,format=yuv420p,tpad=stop_mode=clone:stop_duration=0.1[v]'
dest=out/'wallpaper.webm'
r.ff(['-i',str(source),'-filter_complex_threads','1','-filter_complex',f,'-map','[v]','-an','-c:v','libvpx-vp9','-deadline','good','-cpu-used','5','-row-mt','1','-threads','4','-crf','23','-b:v','10M','-maxrate','16M','-bufsize','24M','-frames:v','1800',str(dest)])
vout=r.validate(dest);motion=r.audit(dest,out)
r.ff(['-ss','2','-i',str(dest),'-frames:v','1','-c:v','libwebp','-quality','92',str(out/'poster.webp')])
before=r.frame(source,7.5);after=r.frame(dest,7.5);cv2.imwrite(str(out/'before-after.jpg'),np.hstack([before,after]))
(out/'ATTRIBUTION.txt').write_bytes((ROOT/'Fog-Valley-ATTRIBUTION.txt').read_bytes())
(out/'opsis-wallpaper.json').write_text(json.dumps({'WallpaperId':'opsis-100-066','Name':'Fog Valley','Author':'Renepick','Category':'Weather','Collection':'OPSIS R21 REVIEW','Description':'Cropped original fog time-lapse; CC BY-SA 4.0; see ATTRIBUTION.txt','Properties':[]},indent=2))
(out/'index.html').write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;overflow:hidden;background:#000}video{width:100%;height:100%;object-fit:cover}</style><video autoplay muted loop playsinline poster="poster.webp" src="wallpaper.webm"></video>')
(out/'verification.json').write_text(json.dumps({'id':'opsis-100-066','status':'REVIEW_ONLY','productionAdmission':False,'sourceUrl':url,'sourceSha256':r.sha(source),'outputSha256':r.sha(dest),'technicalSpec':vout,'fixedCrop':[80,80,1760,990],'cropRescaledToFHD':True,'sampleMotionMAE':motion,'textRemoval':'Top 80 original pixel rows excluded; visual confirmation required','license':'CC BY-SA 4.0','author':'Renepick'},indent=2))
