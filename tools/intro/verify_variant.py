#!/usr/bin/env python3
"""Verify selected video and generate an eight-frame visual review sheet."""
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
 # Shared central reveal before the direct hero transition; the lower text
 # region remains shared while the application-specific icon transforms.
 for t in (10.4,11.1,12.0):
  assert render.draw(t,variant=a.variant).tobytes()==render.draw(t,variant='opsis').tobytes(),'Shared reveal diverged'
 assert render.draw(12.7,variant=a.variant).crop((0,540,1920,1080)).tobytes()==render.draw(12.7,variant='opsis').crop((0,540,1920,1080)).tobytes(),'Shared slogan changed during icon transition'
 # Inspect actual rendering calls, not just animation state metadata.
 from unittest.mock import patch
 target=render.app_logo(a.variant)
 samples=[11.95,12,12.05,12.2,12.4,12.6,12.8,13,13.2,13.4,13.55,13.6,14.4]
 weights=[render.hero_transition(t) for t in samples]
 assert weights[0]==weights[1]==0 and weights[-1]==weights[-2]==1
 assert all(x<=y for x,y in zip(weights,weights[1:]))
 for t,w in zip(samples,weights):
  with patch.object(render,'paste',wraps=render.paste) as calls:
   render.draw(t,variant=a.variant)
  objects=[call.args[1] for call in calls.call_args_list]
  if a.variant!='opsis':assert not any(o is render.blue for o in objects),'Unexpected intermediate OPSIS logo'
  if w>0:assert any(o is target for o in objects),'Target icon missing during transition'
  if w<1:assert any(o is render.orb for o in objects),'Spectrum disappeared early'
 # At the opening node stage, OPSIS must use the same drawn glyph path,
 # not the official bitmap. Confirm glyph has visible strokes.
 with patch.object(render,'paste',wraps=render.paste) as bitmaps, patch.object(render,'glyph',wraps=render.glyph) as glyphs:
  render.draw(6,variant=a.variant)
 assert not any(call.args[1] is render.blue for call in bitmaps.call_args_list),'Official OPSIS bitmap in orbit'
 assert any(call.args[1]=='opsis' for call in glyphs.call_args_list)==(a.variant!='opsis')
 glyph_image=Image.new('RGBA',(128,128))
 render.glyph(render.SD(glyph_image),'opsis',32,32,(116,207,255,255))
 assert glyph_image.getbbox() is not None,'Empty orbit glyph'
 # Test the rendered blend itself against direct endpoint composites:
 # halfway must equal the weighted blend, with no third logo layer.
 canvas=Image.new('RGBA',(640,640),(5,8,19,255))
 actual=canvas.copy(); render.draw_hero(actual,a.variant,(160,160),180,1,.5)
 expected_a=canvas.copy();render.paste(expected_a,render.orb,(160,160),159,1)
 expected_b=canvas.copy();render.paste(expected_b,target,(160,160),159,1)
 assert actual.tobytes()==Image.blend(expected_a,expected_b,.5).tobytes(),'Not a direct two-source blend'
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
 sheet=Image.new('RGB',(960,1140),(9,14,26)); d=ImageDraw.Draw(sheet)
 for n,t in enumerate((1.8,6,11.1,12.05,12.45,12.95,13.4,14.4)):
  import io
  raw=subprocess.check_output(['ffmpeg','-v','error','-ss',str(t),'-i',str(a.video),'-frames:v','1','-f','image2pipe','-vcodec','png','-'])
  frame=Image.open(io.BytesIO(raw)).convert('RGB').resize((480,270),Image.Resampling.LANCZOS)
  x=(n%2)*480;y=(n//2)*285;sheet.paste(frame,(x,y));d.text((x+8,y+270),f'{a.variant} | {t:.1f}s',fill='white')
 sheet.save(a.video.with_suffix('.jpg'),quality=92)
 result={'id':a.variant,'sha256':hashlib.sha256(a.video.read_bytes()).hexdigest(),'width':1920,'height':1080,'fps':20,'duration':info['format']['duration'],'opus_packets':len(audio_packets(a.video)),'opening_source_frames_identical':True,'opening_lineup':[r[0] for r in rows],'caption':render.VARIANTS[a.variant]['caption'],'logo':render.VARIANTS[a.variant]['logo'],'common_title':'OPSIS','final_title':render.VARIANTS[a.variant]['title'],'shared_slogan':render.SLOGAN,'footer_center_x':480,'footer_y':493,'footer_persistent':True,'central_caption_y':356,'footer_transition_verified':True,'direct_hero_transition_verified':True,'orbit_glyph_consistency_verified':True,'visual_review':'required'}
 a.video.with_suffix('.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');print(json.dumps(result,ensure_ascii=False))
if __name__=='__main__':main()
