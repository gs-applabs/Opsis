#!/usr/bin/env python3
"""Verify selected video and generate a six-frame visual review sheet."""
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
 # All versions must share the same central reveal and travelling slogan.
 for t in (10.4,11.1,12.0,12.7):
  assert render.draw(t,variant=a.variant).tobytes()==render.draw(t,variant='opsis').tobytes(),'Shared reveal diverged'
 start=render.footer_state(11.4);mid=render.footer_state(12.05);arrived=render.footer_state(12.7);final=render.footer_state(14.4)
 assert (start['y'],arrived['y'],final['y'])==(356,493,493)
 assert start['size']>mid['size']>arrived['size']==30
 assert start['y']<mid['y']<arrived['y']
 assert all(f['x']==render.W/2 for f in (start,mid,arrived,final))
 assert arrived['slogan_alpha']==1 and arrived['app_alpha']==0
 assert final['slogan_alpha']==1 and final['app_alpha']==1
 # Exact footer bounds, including the permanent slogan and GS App Labs, must
 # be identical across all applications. Only central app identity changes.
 end_frame=render.draw(14.4,variant=a.variant)
 shared=render.draw(14.4,variant='opsis')
 assert end_frame.crop((0,920,1920,1080)).tobytes()==shared.crop((0,920,1920,1080)).tobytes(),'Footer changed'
 if a.variant!='opsis':
  assert end_frame.crop((0,180,1920,830)).tobytes()!=shared.crop((0,180,1920,830)).tobytes(),'Central target did not change'
  assert end_frame.crop((100,650,1820,780)).tobytes()!=shared.crop((100,650,1820,780)).tobytes(),'Central app slogan did not change'
 # The centered slogan must not collide with the GS App Labs icon.
 half=render.caption_font(final['size']).getlength(render.SLOGAN)/render.S/2
 assert final['x']+half<808-22-12
 sheet=Image.new('RGB',(960,855),(9,14,26)); d=ImageDraw.Draw(sheet)
 for n,t in enumerate((1.8,6,11.1,12.05,12.7,14.4)):
  import io
  raw=subprocess.check_output(['ffmpeg','-v','error','-ss',str(t),'-i',str(a.video),'-frames:v','1','-f','image2pipe','-vcodec','png','-'])
  frame=Image.open(io.BytesIO(raw)).convert('RGB').resize((480,270),Image.Resampling.LANCZOS)
  x=(n%2)*480;y=(n//2)*285;sheet.paste(frame,(x,y));d.text((x+8,y+270),f'{a.variant} | {t:.1f}s',fill='white')
 sheet.save(a.video.with_suffix('.jpg'),quality=92)
 result={'id':a.variant,'sha256':hashlib.sha256(a.video.read_bytes()).hexdigest(),'width':1920,'height':1080,'fps':20,'duration':info['format']['duration'],'opus_packets':len(audio_packets(a.video)),'opening_source_frames_identical':True,'opening_lineup':[r[0] for r in rows],'caption':render.VARIANTS[a.variant]['caption'],'logo':render.VARIANTS[a.variant]['logo'],'common_title':'OPSIS','final_title':render.VARIANTS[a.variant]['title'],'shared_slogan':render.SLOGAN,'footer_center_x':480,'footer_y':493,'footer_persistent':True,'central_caption_y':356,'footer_transition_verified':True,'visual_review':'required'}
 a.video.with_suffix('.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');print(json.dumps(result,ensure_ascii=False))
if __name__=='__main__':main()
