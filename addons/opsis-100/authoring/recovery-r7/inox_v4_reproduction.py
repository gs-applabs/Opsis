import cv2,numpy as np, subprocess, math, sys, os
from pathlib import Path
from scipy.interpolate import CubicSpline
cv2.setNumThreads(2)
W,H=1920,1080; N=3600
D=os.environ.get('OPSIS_OUTPUT','out'); Path(D).mkdir(parents=True,exist_ok=True)
source=os.environ['OPSIS_SPECTRUM_SOURCE']
cap=cv2.VideoCapture(source);ok,src=cap.read();assert ok and src.shape==(H,W,3)
assert abs(cap.get(cv2.CAP_PROP_FPS)-60)<0.01, 'Expected 60 FPS source'
assert int(cap.get(cv2.CAP_PROP_FRAME_COUNT))==N, 'Expected 3600 source frames'
# native resolution geometry, full closed route
ctrl=np.array([[-5.7,1.9,2.7],[-3.9,3.1,4.35],[-.7,3.1,4.8],[3.0,2.9,4.15],[5.6,1.7,3.0],[5.6,-.9,1.7],[3.6,-2.7,1.15],[.5,-2.8,2.1],[-2.1,-1.7,3.25],[-3.6,-.3,2.45],[-1.1,.9,1.3],[2.0,.45,2.0],[3.1,-.7,3.25],[.9,-1.35,4.1],[-3.0,-2.3,4.35],[-5.75,-1.4,3.2],[-6.15,.1,1.55],[-5.7,1.9,2.7]])
s=CubicSpline(np.arange(len(ctrl)),ctrl,bc_type='periodic',axis=0);ts=np.linspace(0,len(ctrl)-1,2501);p=s(ts);lens=np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))];total=lens[-1]
view=np.array([0,-.88,.475]);view/=np.linalg.norm(view);vert=np.array([0,-view[2],view[1]]);scale=120.;origin=np.array([W/2,H*.83]);
def proj(p):return np.stack([origin[0]+scale*p[...,0],origin[1]+scale*(p@vert)],axis=-1)
def dep(p):return p@view
def basis(t):
 v=s(t,1);v/=np.linalg.norm(v,axis=-1,keepdims=True);side=np.cross(v,[0,0,1]);side/=np.linalg.norm(side,axis=-1,keepdims=True);return side,np.cross(side,v)
# Render circular tube mesh with normal-based chrome reflection into native 1080p z buffer.
from numba import njit
@njit(cache=True)
def raster(v,c,f,im,zbuf):
 for tri in f:
  a,b,d=v[tri[0]],v[tri[1]],v[tri[2]];ca,cb,cd=c[tri[0]],c[tri[1]],c[tri[2]]
  den=(b[1]-d[1])*(a[0]-d[0])+(d[0]-b[0])*(a[1]-d[1]);
  if abs(den)<1e-9:continue
  for y in range(max(0,int(math.floor(min(a[1],b[1],d[1])))),min(im.shape[0],int(math.ceil(max(a[1],b[1],d[1])))+1)):
   for x in range(max(0,int(math.floor(min(a[0],b[0],d[0])))),min(im.shape[1],int(math.ceil(max(a[0],b[0],d[0])))+1)):
    u=((b[1]-d[1])*(x-d[0])+(d[0]-b[0])*(y-d[1]))/den;w=((d[1]-a[1])*(x-d[0])+(a[0]-d[0])*(y-d[1]))/den;k=1-u-w
    if u>=-1e-6 and w>=-1e-6 and k>=-1e-6:
     z=u*a[2]+w*b[2]+k*d[2]
     if z>zbuf[y,x]:
      zbuf[y,x]=z
      for q in range(3):im[y,x,q]=min(255,max(0,int(u*ca[q]+w*cb[q]+k*cd[q])))
rail=np.zeros((H,W,3),np.uint8);depth=np.full((H,W),-1e6,np.float32)
def tube(p,r,ns=20):
 p=np.asarray(p);t=np.gradient(p,axis=0);t/=np.maximum(1e-8,np.linalg.norm(t,axis=1,keepdims=True));ref=np.tile([0.,0.,1.],(len(p),1));ref[np.abs(t[:,2])>.9]=[0,1,0];a=np.cross(t,ref);a/=np.maximum(1e-8,np.linalg.norm(a,axis=1,keepdims=True));b=np.cross(a,t);ang=np.arange(ns)*2*np.pi/ns;n=a[:,None,:]*np.cos(ang)[None,:,None]+b[:,None,:]*np.sin(ang)[None,:,None];v=p[:,None,:]+r*n;refl=2*(n@view)[...,None]*n-view;z=refl[...,2];x=refl[...,0];y=refl[...,1];l=np.clip(24+50*np.maximum(z,0)+165*np.exp(-((z-.58)/.18)**2)+100*np.exp(-((z+.26)/.08)**2)+60*np.exp(-((x+.65)/.12)**2)+26*np.exp(-((y-.7)/.25)**2),12,255);c=np.stack([np.minimum(l*1.04+4,255),np.minimum(l*1.01+2,255),l*.97],-1);i=np.arange(len(p)-1)[:,None]*ns+np.arange(ns)[None,:];j=np.arange(len(p)-1)[:,None]*ns+(np.arange(ns)[None,:]+1)%ns;f=np.concatenate([np.stack([i,j,i+ns],-1).reshape(-1,3),np.stack([j,j+ns,i+ns],-1).reshape(-1,3)]);v=v.reshape(-1,3);raster(np.c_[proj(v),dep(v)],c.reshape(-1,3),f,rail,depth)
R=.43;sample=np.linspace(0,len(ctrl)-1,1201);center=s(sample);a,b=basis(sample)
for theta in np.linspace(-np.pi/2,np.pi/2,7):tube(center+R*(np.sin(theta)*a-np.cos(theta)*b),.046 if abs(theta)>1.5 else .032,24)
for t in np.interp(np.arange(0,total,.48),lens,ts):
 q=s(t);a,b=basis(t);theta=np.linspace(-np.pi/2,np.pi/2,30);tube(q+R*(np.sin(theta)[:,None]*a-np.cos(theta)[:,None]*b),.034)
for t in np.interp(np.arange(.3,total,2.6),lens,ts):
 q=s(t);a,b=basis(t);top=q-R*b;foot=top.copy();foot[2]=.04;tube(np.linspace(foot,top,8),.049);tube(np.linspace(foot+[-.20,0,0],foot+[.20,0,0],6),.065)
mask=(depth>-1e5).astype(np.uint8)*255
# preserve actual original colour and movement on sides; reconstruct hidden central background by reflecting sides
L=820; U=1100; blend=np.linspace(0,1,U-L,dtype=np.float32)[None,:,None];blend=blend*blend*(3-2*blend)
def compose(src):
 im=np.empty_like(src); im[:,:470]=src[:,:470];im[:,1450:]=src[:,1450:];im[:,470:U]=cv2.resize(src[:,230:470][:,::-1],(U-470,H));r=cv2.resize(src[:,1450:1690][:,::-1],(1450-L,H));im[:,U:1450]=r[:,U-L:];im[:,L:U]=np.uint8(im[:,L:U]*(1-blend)+r[:,:U-L]*blend);cv2.copyTo(rail,mask,im);return im
rad=47;d=rad*2+5;yy,xx=np.mgrid[:d,:d].astype(np.float32);rr=np.sqrt((xx-(d-1)/2)**2+(yy-(d-1)/2)**2);alpha=np.clip(rad+.45-rr,0,1);surf=np.sqrt(np.maximum(0,rad*rad-rr*rr))/scale;rot=round(2*total/(2*np.pi*(rad/scale)))
def ball(im,src,i):
 f=i/N;phase=2*f+.016*np.sin(4*np.pi*f);q=s(np.interp((phase%1)*total,lens,ts));x,y=np.rint(proj(q)).astype(int);z=dep(q);x0=x-d//2;y0=y-d//2
 if not (0<=x0<=W-d and 0<=y0<=H-d):return im
 tex=cv2.resize(src[38:938,498:1398],(2*rad,2*rad),interpolation=cv2.INTER_AREA);M=cv2.getRotationMatrix2D((rad-.5,rad-.5),-360*rot*phase/2,1);M[:,2]+=2.5;tex=cv2.warpAffine(tex,M,(d,d),flags=cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE);a=alpha*(z+surf>=depth[y0:y0+d,x0:x0+d]-.015);roi=im[y0:y0+d,x0:x0+d];roi[:]=np.uint8(roi*(1-a[:,:,None])+tex*a[:,:,None]);return im
base=compose(src);cv2.imwrite(D+'/OPSIS-Inox-V4-reproduction-preview.png',ball(base.copy(),src,0));print('preview',flush=True)
if '--preview' in sys.argv:sys.exit()
cmd=['ffmpeg','-hide_banner','-loglevel','error','-y','-f','rawvideo','-pix_fmt','bgr24','-s','1920x1080','-r','60','-i','-','-an','-c:v','libvpx-vp9','-deadline','realtime','-cpu-used','7','-row-mt','1','-crf','24','-b:v','0','-pix_fmt','yuv420p','-threads','4',D+'/OPSIS-Inox-Rails-V4-reproduction-REVIEW.webm'];proc=subprocess.Popen(cmd,stdin=subprocess.PIPE)
for i in range(N):
 if i:
  ok,tmp=cap.read()
  if not ok: raise RuntimeError(f'Source ended at frame {i}')
  src=tmp;base=compose(src)
 proc.stdin.write(ball(base.copy(),src,i).tobytes())
 if i%600==0:print(i,flush=True)
proc.stdin.close();assert proc.wait()==0;cap.release();print('DONE',flush=True)