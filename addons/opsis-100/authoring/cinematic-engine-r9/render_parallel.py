"""Ordered independent render chunks. Each boundary is an integer second."""
from pathlib import Path
import argparse,subprocess,concurrent.futures,tempfile,json
from quality import technical_report
from scenes import SCENES
import cv2 as cv
import numpy as np

def chunk(args):
 name,w,h,fps,d,start,end,path=args
 cv.setNumThreads(1);s=SCENES[name](w,h,d)
 p=subprocess.Popen(['ffmpeg','-hide_banner','-loglevel','error','-y','-f','rawvideo','-pix_fmt','bgr24','-s',f'{w}x{h}','-r',str(fps),'-i','-','-an','-c:v','libvpx-vp9','-pix_fmt','yuv420p','-b:v','0','-crf','25','-deadline','realtime','-cpu-used','8','-row-mt','1','-threads','1','-g',str(fps*5),str(path)],stdin=subprocess.PIPE)
 try:
  for i in range(start,end):
   p.stdin.write(s.frame(i/fps).tobytes())
   if (i-start)%150==0:print(f'chunk {start}: {i-start}/{end-start}',flush=True)
  p.stdin.close()
  if p.wait()!=0:raise RuntimeError('ffmpeg failed')
 except BaseException:
  p.kill();p.wait();raise
 return path

def run(name,path,w=1920,h=1080,fps=60,d=30,workers=3):
 path=Path(path).resolve();path.parent.mkdir(parents=True,exist_ok=True);s=SCENES[name](w,h,d)
 a=s.frame(0);assert np.array_equal(a,s.frame(d));cv.imwrite(str(path.with_suffix('.webp')),a,[cv.IMWRITE_WEBP_QUALITY,94]);del s,a
 with tempfile.TemporaryDirectory(dir=path.parent) as tmp:
  root=Path(tmp);workers=min(workers,d);bounds=[i*d//workers*fps for i in range(workers+1)];jobs=[(name,w,h,fps,d,bounds[i],bounds[i+1],root/f'{i}.webm') for i in range(workers)]
  with concurrent.futures.ProcessPoolExecutor(max_workers=workers) as pool:segments=list(pool.map(chunk,jobs))
  manifest=root/'concat.txt';manifest.write_text(''.join(f"file '{p.name}'\n" for p in segments));subprocess.run(['ffmpeg','-v','error','-y','-f','concat','-safe','0','-i',str(manifest),'-c','copy',str(path)],check=True)
 report=technical_report(path,w,h,fps,d);path.with_suffix('.json').write_text(json.dumps(report,indent=2));return report
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('--scene',required=True,choices=list(SCENES));p.add_argument('--output',type=Path,required=True);p.add_argument('--workers',type=int,default=3);a=p.parse_args();print(json.dumps(run(a.scene,a.output,workers=a.workers),indent=2),flush=True)
