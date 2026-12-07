#!/usr/bin/env python3
"""Measure actual video motion and loop boundary without asserting visual approval."""
import argparse,hashlib,json,subprocess
from pathlib import Path
import numpy as np

def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def verify(p):
    meta=json.loads(p.with_suffix('.json').read_text())
    assert meta['sha256']==sha(p) and meta['productionAdmission'] is False
    probe=json.loads(subprocess.check_output(['ffprobe','-v','error','-count_frames','-show_streams','-show_format','-of','json',str(p)]));v=probe['streams'][0]
    assert len(probe['streams'])==1 and v['codec_name']=='vp9'
    assert (v['width'],v['height'],int(v['nb_read_frames']),v['avg_frame_rate'])==(meta['width'],meta['height'],meta['frames'],f"{meta['fps']}/1")
    assert abs(float(probe['format']['duration'])-meta['seconds'])<.05
    raw=subprocess.check_output(['ffmpeg','-v','error','-xerror','-i',str(p),'-vf','scale=240:135','-pix_fmt','rgb24','-f','rawvideo','-'])
    a=np.frombuffer(raw,np.uint8).reshape(-1,135,240,3).astype(np.int16)
    assert len(a)==meta['frames']
    step=np.abs(np.diff(a,axis=0)).mean(axis=(1,2,3));seam=float(np.abs(a[-1]-a[0]).mean());span=float(np.abs(a[0]-a[len(a)//2]).mean())
    assert np.max(step)>.01 and span>.01,(p,step.max(),span)
    return dict(meta,decodedFrames=len(a),frameMotionMedianMAE=round(float(np.median(step)),4),frameMotionMaxMAE=round(float(step.max()),4),loopBoundaryMAE=round(seam,4),midpointMAE=round(span,4),loopVisuallyCertified=False)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('folder',type=Path);a.add_argument('--expect',type=int,required=True);a.add_argument('--output',type=Path,required=True);q=a.parse_args()
    v=[verify(p) for p in sorted(q.folder.glob('opsis-100-*.webm'))];assert len(v)==q.expect and len({x['sha256'] for x in v})==len(v)
    q.output.write_text(json.dumps({'revision':'R26','verifiedVideos':len(v),'decodedFrames':sum(x['decodedFrames'] for x in v),'productionAdmission':False,'visualApproval':False,'videos':v},indent=2));print(json.dumps([(x['id'],x['frameMotionMedianMAE'],x['loopBoundaryMAE'],x['midpointMAE']) for x in v]))
