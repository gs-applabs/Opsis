#!/usr/bin/env python3
"""Verify selected video and generate a four-frame visual review sheet."""
import argparse, hashlib, json, subprocess
from pathlib import Path
from PIL import Image,ImageDraw
import render

def probe(path):
 return json.loads(subprocess.check_output(['ffprobe','-v','error','-show_streams','-show_format','-of','json',str(path)]))
def audio_packets(path):
 return json.loads(subprocess.check_output(['ffprobe','-v','error','-select_streams','a:0','-show_packets','-show_data_hash','sha256','-show_entries','packet=data_hash','-of','json',str(path)]))['packets']
def main():
 p=argparse.ArgumentParser();p.add_argument('variant',choices=tuple(render.VARIANTS));p.add_argument('video',type=Path);p.add_argument('master',type=Path);a=p.parse_args()
 info=probe(a.video); streams=info['streams']; vid=next(s for s in streams if s['codec_type']=='video'); aud=next(s for s in streams if s['codec_type']=='audio')
 assert (vid['width'],vid['height'],vid['avg_frame_rate'],vid['codec_name'])==(1920,1080,'20/1','vp9'),vid
 assert aud['codec_name']=='opus' and aud['channels']==2,aud
 assert abs(float(info['format']['duration'])-15)<.1
 assert audio_packets(a.video)==audio_packets(a.master),'Original approved Opus packet data must be unchanged'
 rows=render.app_rows(a.variant); keys=[r[1] for r in rows]; slot=render.VARIANTS[a.variant]['slot']
 assert len(rows)==len(set(keys))==8
 assert ('opsis' in keys and slot not in keys) if slot else 'opsis' not in keys
 for t in (0,1.8,2.5):
  assert render.draw(t,variant=a.variant).tobytes()==render.draw(t).tobytes(),'Opening Spectrum scene changed'
 sheet=Image.new('RGB',(960,570),(9,14,26)); d=ImageDraw.Draw(sheet)
 for n,t in enumerate((1.8,6,11.4,14.4)):
  import io
  raw=subprocess.check_output(['ffmpeg','-v','error','-ss',str(t),'-i',str(a.video),'-frames:v','1','-f','image2pipe','-vcodec','png','-'])
  frame=Image.open(io.BytesIO(raw)).convert('RGB').resize((480,270),Image.Resampling.LANCZOS)
  x=(n%2)*480;y=(n//2)*285;sheet.paste(frame,(x,y));d.text((x+8,y+270),f'{a.variant} | {t:.1f}s',fill='white')
 sheet.save(a.video.with_suffix('.jpg'),quality=92)
 result={'id':a.variant,'sha256':hashlib.sha256(a.video.read_bytes()).hexdigest(),'width':1920,'height':1080,'fps':20,'duration':info['format']['duration'],'opus_packets':len(audio_packets(a.video)),'opening_source_frames_identical':True,'opening_lineup':[r[0] for r in rows],'caption':render.VARIANTS[a.variant]['caption'],'logo':render.VARIANTS[a.variant]['logo'],'visual_review':'required'}
 a.video.with_suffix('.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');print(json.dumps(result,ensure_ascii=False))
if __name__=='__main__':main()
