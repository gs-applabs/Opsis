import os,cv2,numpy as np,subprocess as sp,glob,concurrent.futures as cf
from PIL import Image,ImageFont,ImageDraw
cv2.setNumThreads(1)
W,H=1920,1080; N=W*H*3//2; SRC='/mnt/data/r4work'; OUT='/mnt/data/r5work'; os.makedirs(OUT,exist_ok=True)
old='Χρονολόγιο'; new='Χρονικολόγιο'
def glyph(word,font,size):
 f=ImageFont.truetype('/usr/share/fonts/truetype/lato/'+font+'.ttf',size); b=f.getbbox(word); p=Image.new('L',(b[2]-b[0]+8,b[3]-b[1]+8)); ImageDraw.Draw(p).text((4-b[0],4-b[1]),word,font=f,fill=255); a=np.asarray(p); ys,xs=np.where(a>12); return a[ys.min():ys.max()+1,xs.min():xs.max()+1]
def get_y(path):return cv2.cvtColor(cv2.imread(path),cv2.COLOR_BGR2GRAY)
orb=np.clip((get_y('/mnt/data/orbit.png')[295:335,1304:1475].astype('float32')-24)/210,0,1); orb[orb<.05]=0
hero=np.clip((get_y('/mnt/data/hero.png')[552:681,618:1298].astype('float32')-18)/228,0,1); hero[hero<.025]=0
def make_new(font,size,ow,oh):
 a=glyph(old,font,size); b=glyph(new,font,size); return cv2.resize(b,(round(ow*b.shape[1]/a.shape[1]),oh),interpolation=cv2.INTER_AREA).astype('float32')/255
orbnew=make_new('Lato-Semibold',30,158,29); heronew=make_new('Lato-Heavy',124,666,115)
tpl=(cv2.resize(orb,None,fx=.5,fy=.5)*255).astype('uint8'); ot=(orb*255).astype('uint8'); om=cv2.dilate((orb>.10).astype('uint8'),np.ones((3,3),np.uint8)); hm=cv2.dilate((hero>.035).astype('uint8'),np.ones((5,5),np.uint8)); outer=hero>.85; outer[:,105:565]=False

def patch_orb(y,i):
 if not 64<=i<=194:return
 x0,y0=1000,235; r=y[y0:510,x0:1560]; small=cv2.resize(r,None,fx=.5,fy=.5,interpolation=cv2.INTER_AREA); hp=cv2.subtract(small,cv2.GaussianBlur(small,(0,0),3)); mat=cv2.matchTemplate(hp,tpl,cv2.TM_CCOEFF_NORMED); _,score,_,(x,yy)=cv2.minMaxLoc(mat)
 h,w=orb.shape
 if i<=66 or i>=186:
  # At the two ends of the orbit the label is partly occluded by the hero sphere.
  # Fit the visible part only, near the trajectory extrapolated from adjacent frames.
  coords={64:(1112,409),65:(1120,403),66:(1130,397),186:(1090,431),187:(1074,441),188:(1056,454),189:(1038,465),190:(1020,477),191:(1002,490),192:(984,501),193:(966,514),194:(948,526)}
  px,py=coords[i]; q=y[230:700,700:1250]; n,l,st,_=cv2.connectedComponentsWithStats((q>65).astype('uint8')); j=1+np.argmax(st[1:,4]); ys,xs=np.where(l==j); hull=cv2.convexHull(np.column_stack([xs+700,ys+230]).astype('int32')); cover=np.zeros((H,W),np.uint8);cv2.fillConvexPoly(cover,hull,1); cover=cv2.dilate(cover,np.ones((3,3),np.uint8)); best=(-1,None)
  for cy in range(py-6,py+7,2):
   for cx in range(px-8,px+9,2):
    z=y[cy:cy+h,cx:cx+w]; vis=(1-cover[cy:cy+h,cx:cx+w]).astype('float32'); a=orb*vis
    if np.sum(a*a)<30:continue
    hi=cv2.subtract(z,cv2.GaussianBlur(z,(0,0),3)).astype('float32')*vis; val=np.sum(hi*a)/(np.sqrt(np.sum(hi*hi)*np.sum(a*a))+1e-6)
    if val>best[0]:best=(val,(cx,cy))
  if best[1] is None or best[0]<.35:return
  x,yy=best[1]; vis=1-cover[yy:yy+h,x:x+w]; mask=om*vis
 else:
  if score<.44:return
  xx=x*2; yy*=2; sx=max(0,xx-3); sy=max(0,yy-3); rr=r[sy:yy+orb.shape[0]+4,sx:xx+orb.shape[1]+4]; high=cv2.subtract(rr,cv2.GaussianBlur(rr,(0,0),5)); m=cv2.matchTemplate(high,ot,cv2.TM_CCOEFF_NORMED); _,s,_,(dx,dy)=cv2.minMaxLoc(m); x=x0+sx+dx; yy=y0+sy+dy
  vis=np.ones((h,w),np.uint8);mask=om;cover=None
 roi=y[yy:yy+h,x:x+w]; bg=cv2.inpaint(roi,mask,2,cv2.INPAINT_TELEA); v=orb*vis; alpha=np.clip(np.sum((roi.astype('float32')-bg)*v)/max(np.sum(v*v),1)/190,0,1)
 if alpha<.015:return
 roi[:]=bg; nh,nw=orbnew.shape; nx=round(x+w/2-nw/2); ny=yy+5; d=y[ny:ny+nh,nx:nx+nw]; a=orbnew*alpha
 if cover is not None:a=a*(1-cover[ny:ny+nh,nx:nx+nw])
 d[:]=np.clip(d*(1-a)+218*a,0,255).astype('uint8')
# Reconstruct the two original title layers independently, avoiding ghost glyphs.
HX0,HX1,HY0,HY1=536,1384,548,686
orig=np.zeros((HY1-HY0,HX1-HX0),np.float32); orig[4:4+hero.shape[0],618-HX0:1298-HX0]=hero
ops=np.clip((get_y('/mnt/data/opsis-title.png')[HY0:HY1,HX0:HX1].astype('float32')-20)/225,0,1); ops[ops<.035]=0
newmask=np.zeros_like(orig); nh,nw=heronew.shape; newmask[560-HY0:560-HY0+nh,(W-nw)//2-HX0:(W-nw)//2-HX0+nw]=heronew
oldonly=(orig>.92)&(ops<.05); opsonly=(ops>.92)&(orig<.05)
def patch_hero(arr,y,i):
 if i<256:return
 r=y[HY0:HY1,HX0:HX1]; bg0=float(np.median(r[0])); bg1=float(np.median(r[-1])); base=(bg0+bg1)/2
 strength=np.clip((np.median(r[oldonly])-base)/(230-base),0,1)
 ops_strength=np.clip((np.median(r[opsonly])-base)/(230-base),0,1)
 if i>=270:strength=1.;ops_strength=0.
 # feather the rectangular reconstruction into the existing background.
 for plane,k,target in [(y,1,230),(arr[W*H:W*H+W*H//4].reshape(H//2,W//2),2,132),(arr[W*H+W*H//4:].reshape(H//2,W//2),2,123)]:
  x0,x1,y0,y1=HX0//k,HX1//k,HY0//k,HY1//k; r=plane[y0:y1,x0:x1]; hh,ww=r.shape
  top=np.mean(plane[y0-3:y0,x0:x1],axis=0); bottom=np.mean(plane[y1:y1+3,x0:x1],axis=0); t=np.linspace(0,1,hh)[:,None]; bg=top[None,:]*(1-t)+bottom[None,:]*t
  op=cv2.resize(ops,(ww,hh),interpolation=cv2.INTER_AREA)*ops_strength; ne=cv2.resize(newmask,(ww,hh),interpolation=cv2.INTER_AREA)*strength
  final=(bg*(1-op)+target*op)*(1-ne)+target*ne
  feather=np.minimum(np.minimum(np.arange(hh)+1,hh-np.arange(hh))[:,None],np.minimum(np.arange(ww)+1,ww-np.arange(ww))[None,:]); feather=np.clip(feather/(5/k),0,1)
  r[:]=np.clip(r*(1-feather)+final*feather,0,255).astype('uint8')
def run(f):
 name=os.path.basename(f); dest=OUT+'/'+name; chron='-chronikologio.' in name
 dec=sp.Popen(['ffmpeg','-v','error','-threads','2','-i',f,'-map','0:v:0','-f','rawvideo','-pix_fmt','yuv420p','-'],stdout=sp.PIPE,bufsize=N*2)
 enc=sp.Popen(['ffmpeg','-v','error','-y','-f','rawvideo','-pix_fmt','yuv420p','-s','1920x1080','-r','20','-i','-','-i',f,'-map','0:v:0','-map','1:a:0','-c:a','copy','-c:v','libvpx-vp9','-deadline','realtime','-cpu-used','8','-row-mt','1','-threads','2','-crf','20','-b:v','0','-pix_fmt','yuv420p',dest],stdin=sp.PIPE,bufsize=N*2)
 i=0
 while True:
  raw=dec.stdout.read(N)
  if len(raw)!=N:break
  arr=np.frombuffer(raw,np.uint8).copy(); y=arr[:W*H].reshape(H,W)
  if chron:patch_hero(arr,y,i)
  else:patch_orb(y,i)
  enc.stdin.write(arr); i+=1
 enc.stdin.close(); assert enc.wait()==0; assert dec.wait()==0; assert i==300,(name,i)
 print('DONE',name,flush=True)
 return dest
if __name__=='__main__':
 fs=sorted(glob.glob(SRC+'/*.webm')); fs.sort(key=lambda f:('chronikologio' not in f,'kombos' not in f,f))
 if len(os.sys.argv)>1:fs=[f for f in fs if any(a in f for a in os.sys.argv[1:])]
 with cf.ThreadPoolExecutor(max_workers=2) as ex: list(ex.map(run,fs))
