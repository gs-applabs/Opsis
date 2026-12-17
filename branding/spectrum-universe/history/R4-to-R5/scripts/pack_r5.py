import pathlib,subprocess as sp,hashlib,json,cv2,numpy as np,zipfile
from PIL import Image,ImageDraw
src=pathlib.Path('/mnt/data/r4work'); out=pathlib.Path('/mnt/data/r5work'); pack=pathlib.Path('/mnt/data/Spectrum-V2-Footer-R5-all-apps.zip'); checks=[]; qa=[]; audiohash=lambda p:sp.check_output(['ffmpeg','-v','error','-i',str(p),'-map','0:a:0','-c','copy','-f','hash','-hash','sha256','-']).decode().strip()
with zipfile.ZipFile(pack,'w',zipfile.ZIP_DEFLATED,compresslevel=1) as z:
 for f in sorted(out.glob('*.webm')):
  old=src/f.name; name=f.name.replace('-R4-','-R5-'); m=json.loads(old.with_suffix('.json').read_text()); m=json.loads(json.dumps(m,ensure_ascii=False).replace('Χρονολόγιο','Χρονικολόγιο')); p=json.loads(sp.check_output(['ffprobe','-v','error','-count_packets','-show_entries','stream=codec_name,width,height,r_frame_rate,nb_read_packets:format=duration','-of','json',str(f)])); v,a=p['streams']; assert (v['width'],v['height'],v['r_frame_rate'],v['nb_read_packets'],a['nb_read_packets'],p['format']['duration'])==(1920,1080,'20/1','300','751','15.028000'),p; assert audiohash(f)==audiohash(old),f.name
  h=hashlib.sha256(f.read_bytes()).hexdigest(); checks.append(h+'  '+name);m.update(sha256=h,opening_source_frames_identical=False,visual_review='sampled frames reviewed; full playback review recommended',revision='R5 title spelling correction; original video re-encoded, original Opus packets retained',audio_payload_sha256=audiohash(f).split('=')[1]); m['footer_transition_verified']=False;m['direct_hero_transition_verified']=False;m['orbit_glyph_consistency_verified']=False
  z.write(f,name); z.writestr(name.replace('.webm','.json'),json.dumps(m,ensure_ascii=False,indent=2)+'\n')
  cap=cv2.VideoCapture(str(f)); sheet=Image.new('RGB',(960,1140),(10,13,22)); dr=ImageDraw.Draw(sheet)
  for i,t in enumerate([1.8,6,11.1,12.1,12.4,12.9,13.4,14.4]):
   cap.set(cv2.CAP_PROP_POS_FRAMES,round(t*20));ok,fr=cap.read();assert ok;fr=cv2.resize(fr,(480,270),interpolation=cv2.INTER_AREA);x=i%2*480;y=i//2*285;sheet.paste(Image.fromarray(cv2.cvtColor(fr,cv2.COLOR_BGR2RGB)),(x,y));dr.text((x+8,y+271),f'{m["id"]} | {t:.1f}s',fill='white');
   if i==1 and m['id']!='chronikologio':qa.append((m['id'],fr[65:90,310:390].copy()))
  cap.release(); jpg=out/name.replace('.webm','.jpg');sheet.save(jpg,quality=92);z.write(jpg,jpg.name);print('VERIFIED',m['id'],flush=True)
 z.writestr('SHA256SUMS.txt','\n'.join(checks)+'\n')
 z.writestr('R5-CHANGELOG.txt','R5: Χρονολόγιο → Χρονικολόγιο in the final title and orbit labels.\n9 WEBM videos; 1920x1080, 20fps, 300 frames, 15.028 seconds, 751 Opus packets each.\nOriginal audio payload hashes verified identical. Video re-encoded from supplied R4; original rendering source not supplied. Sampled-frame review, not exhaustive playback certification.\n')
with zipfile.ZipFile(pack) as z:assert z.testzip() is None; assert len([n for n in z.namelist() if n.endswith('.webm')])==9
print(pack,pack.stat().st_size)
