import json, subprocess, sys
from pathlib import Path
p=Path(sys.argv[1])
d=json.loads(subprocess.check_output(['ffprobe','-v','error','-count_frames','-show_streams','-show_format','-of','json',str(p)]))
v=[s for s in d['streams'] if s['codec_type']=='video']
assert len(v)==1 and len(d['streams'])==1
s=v[0]
assert (s['codec_name'],s['width'],s['height'],s['avg_frame_rate'],int(s['nb_read_frames']))==('vp9',1920,1080,'60/1',3600),s
assert abs(float(d['format']['duration'])-60)<0.05
subprocess.run(['ffmpeg','-v','error','-xerror','-i',str(p),'-f','null','-'],check=True)
print('Verified VP9 1920x1080 60fps 3600 decoded frames, 60s. Visual and original-identity approval remain open.')
