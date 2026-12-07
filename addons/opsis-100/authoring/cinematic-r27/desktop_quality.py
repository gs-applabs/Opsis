"""Conservative technical screening, not human aesthetic or eye-safety certification."""
import argparse,json,subprocess
from pathlib import Path
import numpy as np
def measure(path):
    raw=subprocess.check_output(['ffmpeg','-v','error','-xerror','-i',str(path),'-vf','fps=12,scale=320:180','-pix_fmt','rgb24','-f','rawvideo','-'])
    frames=np.frombuffer(raw,np.uint8).reshape(-1,180,320,3).astype(np.float32)/255
    assert len(frames)>=24
    # Rec.709 luminance proxy in encoded space, not calibrated monitor luminance.
    l=frames @ np.array([.2126,.7152,.0722],np.float32)
    d=np.abs(np.diff(l,axis=0))
    left=l[:,:,:112]
    m={'samples':len(l),'bright_fraction_p95':float(np.percentile((l>.85).mean(axis=(1,2)),95)),
       'frame_luminance_delta_p99':float(np.percentile(np.abs(np.diff(l.mean(axis=(1,2)))),99)),
       'motion_p95':float(np.percentile(d.mean(axis=(1,2)),95)),
       'left_zone_motion_p95':float(np.percentile(d[:,:,:112].mean(axis=(1,2)),95)),
       'left_zone_high_contrast_edges_p95':float(np.percentile((np.abs(np.diff(left,axis=2))>.15).mean(axis=(1,2)),95)),
       'loop_delta':float(np.abs(l[0]-l[-1]).mean()),
       'motion_span':float(np.abs(l[0]-l[len(l)//2]).mean())}
    limits={'bright_fraction_p95':.08,'frame_luminance_delta_p99':.012,'motion_p95':.025,'left_zone_motion_p95':.012,'left_zone_high_contrast_edges_p95':.045,'loop_delta':.025}
    checks={k:m[k]<=v for k,v in limits.items()}
    checks['nonstatic']=m['motion_span']>.0005
    return {'metrics':m,'heuristicLimits':limits,'checks':checks,'technicalScreenPass':all(checks.values()),'visualApproval':False,'productionAdmission':False,'note':'No claim of eye safety, realism or icon readability certification. Human desktop review mandatory.'}
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('video',type=Path);a.add_argument('report',type=Path);q=a.parse_args()
    v=measure(q.video);q.report.write_text(json.dumps(v,indent=2));print(json.dumps(v,indent=2))
    if not v['technicalScreenPass']:raise SystemExit(1)
