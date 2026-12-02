from pathlib import Path
import argparse,json
from engine import encode
from quality import technical_report
from scenes import SCENES
p=argparse.ArgumentParser();p.add_argument('--scene',choices=list(SCENES)+['all'],default='all');p.add_argument('--recipe',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--preview',action='store_true');p.add_argument('--width',type=int,default=1920);p.add_argument('--height',type=int,default=1080);p.add_argument('--fps',type=int,default=60);p.add_argument('--duration',type=int,default=30);a=p.parse_args();a.output.mkdir(exist_ok=True,parents=True)
if a.recipe:
 from plate import PlateScene
 scene=PlateScene(a.recipe,a.width,a.height,a.duration);path=a.output/f'OPSIS-Cinematic-{a.recipe.stem}.webm'
 if a.preview:
  import cv2;cv2.imwrite(str(path.with_suffix('.jpg')),scene.frame(7.5))
 else:
  report=technical_report(path,a.width,a.height,a.fps,a.duration,encode(scene,path,a.width,a.height,a.fps,a.duration));path.with_suffix('.json').write_text(json.dumps(report,indent=2));print('verified',path,flush=True)
 raise SystemExit(0)
for name,typ in SCENES.items():
 if a.scene not in ['all',name]:continue
 scene=typ(a.width,a.height,a.duration)
 path=a.output/f'OPSIS-Cinematic-{name}.webm'
 if a.preview:
  import cv2;cv2.imwrite(str(path.with_suffix('.jpg')),scene.frame(7.5));continue
 report=technical_report(path,a.width,a.height,a.fps,a.duration,encode(scene,path,a.width,a.height,a.fps,a.duration));path.with_suffix('.json').write_text(json.dumps(report,indent=2));print('verified',path,flush=True)
