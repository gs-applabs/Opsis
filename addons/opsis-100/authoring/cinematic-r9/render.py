#!/usr/bin/env python3
"""Native FHD cinematic reinterpretations of ten legacy themes. REVIEW only.
Self-contained procedural assets, no paid API or external imagery. Fixed camera;
periodic motion on separate physical/artistic layers. Not astronomical simulation."""
import argparse, hashlib, json, math, subprocess
from pathlib import Path
import cv2
import numpy as np
W,H,FPS,SECONDS=1920,1080,60,30
TAU=2*math.pi
cv2.setNumThreads(1)
SCENES={4:"ferrofluid-halo",32:"nebula-nursery",33:"ringed-exoplanet",34:"asteroid-ballet",35:"titan-aurora",36:"orbital-station",37:"binary-suns",38:"comet-passage",39:"lunar-gateway",40:"cosmic-web"}
def noise(rng,w,h,octaves):
    a=np.zeros((h,w),np.float32)
    for k,g in octaves:
        a+=g*cv2.resize(rng.standard_normal((max(2,round(k*h/w)),k)).astype(np.float32),(w,h),interpolation=cv2.INTER_CUBIC)
    return a
def curve(a):
    a=np.clip(a,0,1);return a*a*(3-2*a)
def film(a):
    a=np.maximum(a,0)
    return np.uint8(np.clip((a*(2.51*a+.03)/(a*(2.43*a+.59)+.14))**(1/2.2)*255,0,255))
def grid(w,h):
    y,x=np.mgrid[:h,:w].astype(np.float32)
    return x,y
def bg(seed,kind=0):
    rng=np.random.default_rng(seed)
    x,y=grid(W,H); nx=(x-W/2)/W;ny=(y-H/2)/H
    f=noise(rng,W,H,[(5,.53),(17,.24),(43,.14),(130,.08),(410,.035)])
    band=np.exp(-((ny+.32*nx)/.22)**2)
    haze=np.maximum(f+.25,0)*band
    rgb=np.zeros((H,W,3),np.float32)+[.0014,.0008,.00065]
    rgb+=haze[:,:,None]*np.array([.008,.003,.0019],np.float32)
    if kind==1:
        f2=noise(rng,W,H,[(4,.55),(13,.28),(35,.12),(130,.06)])
        cloud=np.maximum(f+.25,0)**1.5*np.exp(-((nx+.12)**2/.25+(ny-.06)**2/.20))
        cloud2=np.maximum(f2+.12,0)**1.7*band
        rgb+=cloud[:,:,None]*np.array([.16,.037,.089],np.float32)
        rgb+=cloud2[:,:,None]*np.array([.052,.083,.15],np.float32)
        dust=np.clip(.7+.9*f2,0.12,1)
        rgb*=dust[:,:,None]
    for _ in range(3700):
        i,j=int(rng.integers(3,W-3)),int(rng.integers(3,H-3))
        b=float(rng.power(.20))*.45+.004
        c=np.array([1.13,.97,.77],np.float32) if rng.random()<.54 else np.array([.68,.87,1.10],np.float32)
        rgb[j,i]+=b*c
        if b>.23:
            rgb[j-1:j+2,i]+=b*c*.22;rgb[j,i-1:i+2]+=b*c*.22
    return film(rgb)
def blend(dst,src,alpha,cx,cy):
    h,w=alpha.shape[:2];x=round(cx-w/2);y=round(cy-h/2)
    l=max(x,0);r=min(x+w,W);u=max(y,0);b=min(y+h,H)
    if r<=l or b<=u:return
    q=src[u-y:b-y,l-x:r-x]; a=alpha[u-y:b-y,l-x:r-x,None].astype(np.float32)
    dst[u:b,l:r]=np.uint8(np.clip(dst[u:b,l:r]*(1-a)+q*a,0,255))
class Globe:
    def __init__(self,r,seed,style="gas",light=(-.62,-.42,.66)):
        self.r=r;d=2*r+4
        x,y=grid(d,d);x=(x-d/2)/r;y=(y-d/2)/r
        rr=x*x+y*y;z=np.sqrt(np.clip(1-rr,0,1))
        self.alpha=curve((1.012-np.sqrt(rr))*r)
        self.mx=((np.arctan2(x,z)/TAU+.5)*2048).astype(np.float32)
        self.my=((np.arcsin(np.clip(y,-1,1))/math.pi+.5)*1023).astype(np.float32)
        lx,ly,lz=light
        self.lit=np.clip(x*lx+y*ly+z*lz,0,1)
        self.limb=np.clip(1-z,0,1)**4
        rng=np.random.default_rng(seed)
        u,v=grid(2048,1024)
        n=noise(rng,2048,1024,[(5,.43),(19,.25),(67,.15),(240,.10),(640,.04)])
        n2=noise(rng,2048,1024,[(8,.50),(33,.24),(105,.12),(350,.07)])
        if style=="gas":
            band=.5+.5*np.sin(v*.042+3.1*n+1.6*np.sin(v*.014))
            f=np.clip(.46+.36*band+.22*n2,0,1)
            lo=np.array([.18,.24,.31]);hi=np.array([.56,.74,.91])
        elif style=="moon":
            f=np.clip(.47+.25*n+.13*n2,0,1)
            for _ in range(170):
                cx,cy=int(rng.integers(0,2048)),int(rng.integers(0,1024));rad=int(rng.integers(6,70))
                x0,x1=max(0,cx-rad-3),min(2048,cx+rad+4);y0,y1=max(0,cy-rad-3),min(1024,cy+rad+4)
                dx,dy=u[y0:y1,x0:x1]-cx,v[y0:y1,x0:x1]-cy
                dist=np.hypot(dx,dy)/rad
                f[y0:y1,x0:x1]+=(-.17*np.exp(-dist**4*2)+.18*np.exp(-((dist-1)/.09)**2)*(-dx/rad))
            f=np.clip(f,0,1);lo=np.array([.12,.13,.14]);hi=np.array([.72,.70,.67])
        elif style=="titan":
            f=np.clip(.48+.23*n+.12*np.sin(v*.026+3*n2),0,1)
            lo=np.array([.07,.18,.27]);hi=np.array([.25,.56,.89])
        elif style=="earth":
            f=np.clip(.50+.45*n,0,1)
            land=curve((f-.52)*13)
            c=np.array([.32,.11,.025])[None,None,:]*(1-land[:,:,None])+np.array([.08,.22,.18])[None,None,:]*land[:,:,None]
            cloud=curve((n2-.3)*2.5)
            self.tex=np.float32(c*(1-cloud[:,:,None]*.72)+cloud[:,:,None]*.63);return
        else:
            f=np.clip(.5+.32*n+.19*n2,0,1);lo=np.array([.09,.17,.28]);hi=np.array([.40,.63,.95])
        self.tex=np.float32(lo+(hi-lo)*f[:,:,None])
    def frame(self,t,cycles=1):
        col=cv2.remap(self.tex,self.mx+2048*t*cycles,self.my,cv2.INTER_LINEAR,borderMode=cv2.BORDER_WRAP)
        l=.035+.99*self.lit**.74
        col*=l[:,:,None]
        col+=self.limb[:,:,None]*self.lit[:,:,None]*np.array([.12,.055,.022],np.float32)
        return film(col),self.alpha
def glow(dst,cx,cy,r,col,amp=1):
    x0=max(0,int(cx-r*3));x1=min(W,int(cx+r*3)+1);y0=max(0,int(cy-r*3));y1=min(H,int(cy+r*3)+1)
    if x1<=x0 or y1<=y0:return
    x,y=grid(x1-x0,y1-y0);d=((x+x0-cx)**2+(y+y0-cy)**2)/(r*r)
    a=np.exp(-d*.8)*amp
    roi=dst[y0:y1,x0:x1]
    roi[:]=np.uint8(np.clip(roi+a[:,:,None]*np.array(col),0,255))
class Nebula:
    def __init__(self,seed=32,web=False):
        self.base=bg(seed,1);self.web=web
        rng=np.random.default_rng(seed+99)
        x,y=grid(W,H);nx=(x-W/2)/W;ny=(y-H/2)/H
        if web:
            # Cellular sheets with turbulent filaments, not a diagram.
            pts=rng.uniform(-.6,.6,(25,2))
            d1=np.full((H,W),99,np.float32);d2=d1.copy()
            for u,v in pts:
                d=(nx-u)**2+(ny-v)**2
                d2=np.minimum(d2,np.maximum(d1,d));d1=np.minimum(d1,d)
            fil=np.exp(-abs(np.sqrt(d2)-np.sqrt(d1))*58)
            fog=noise(rng,W,H,[(12,.55),(70,.26),(290,.13)])
            strength=fil*np.clip(.7+.8*fog,.03,1.4)
            self.base=np.uint8(np.clip(self.base+strength[:,:,None]*np.array([75,38,95]),0,255))
            self.centers=[(int((u+.5)*W),int((v+.5)*H),int(rng.integers(25,65))) for u,v in pts if abs(u)<.43 and abs(v)<.43]
        else:
            self.centers=[(590,415,95),(1030,480,135),(1320,670,85),(1180,275,45)]
    def frame(self,t):
        out=self.base.copy()
        for i,(x,y,r) in enumerate(self.centers):
            q=TAU*t*(i%3+1)+i
            glow(out,x+6*math.sin(q),y+4*math.cos(q),r,[21,13,28] if self.web else [28,17,34],.75+.25*math.sin(q))
        return out
class Ringed:
    def __init__(self):
        self.base=bg(33,1);self.globe=Globe(324,33,"gas")
        self.cx,self.cy=970,540
        x,y=grid(W,H);x-=self.cx;y-=self.cy
        a=-.23;u=x*math.cos(a)+y*math.sin(a);v=-x*math.sin(a)+y*math.cos(a)
        r=np.hypot(u,v/.37)
        rng=np.random.default_rng(133)
        tex=np.interp(r,np.arange(1400),np.clip(.46+.25*np.sin(np.arange(1400)*.19)+.13*np.sin(np.arange(1400)*.59)+rng.random(1400)*.22,0,1))
        rings=curve((r-385)/20)*(1-curve((r-760)/30))
        rings*=1-.91*np.exp(-((r-548)/11)**2)
        rings*=1-.80*np.exp(-((r-687)/6)**2)
        self.a=(rings*tex*.76).astype(np.float32)
        self.front=(v>0).astype(np.float32);self.r=r
        self.col=np.zeros((H,W,3),np.uint8);self.col[:]=[123,182,214]
        self.shadow=np.where((u>0)&(np.hypot(u,v)<470),.38,1).astype(np.float32)
        self.col=np.uint8(self.col*self.shadow[:,:,None])
    def frame(self,t):
        f=self.base.copy()
        a=self.a*(.93+.07*np.sin(self.r*.053-TAU*t))
        f=np.uint8(f*(1-a[:,:,None])+self.col*a[:,:,None])
        p,q=self.globe.frame(t);blend(f,p,q,self.cx,self.cy)
        a*=self.front
        return np.uint8(f*(1-a[:,:,None])+self.col*a[:,:,None])
class Asteroids:
    def __init__(self):
        self.base=bg(34,1);rng=np.random.default_rng(34);self.rocks=[]
        self.planet=Globe(228,87,"moon");p,a=self.planet.frame(0);blend(self.base,p,a,1460,330)
        for i in range(17):
            r=int(rng.integers(17,70));d=2*r+8
            x,y=grid(d,d);x=(x-d/2)/r;y=(y-d/2)/r
            ang=np.arctan2(y,x);rho=np.hypot(x,y)
            boundary=.84+.10*np.sin(ang*3+i)+.06*np.cos(ang*5+2*i)
            mask=curve((boundary-rho)*r)
            z=np.sqrt(np.clip(1-(rho/boundary)**2,0,1))
            grit=noise(rng,d,d,[(4,.45),(13,.23),(32,.16),(64,.08)])
            lit=np.clip(-x*.64-y*.45+z*.62,0,1)
            val=(.28+.32*np.clip(.5+grit,0,1))*(.10+.9*lit)
            c=film(val[:,:,None]*np.array([.75,.87,1.0]))
            self.rocks.append((c,mask,float(rng.uniform(0,TAU)),float(rng.uniform(280,870)),float(rng.uniform(85,240)),i%2+1))
    def frame(self,t):
        f=self.base.copy()
        for i,(p,a,k,rx,ry,n) in enumerate(self.rocks):
            ph=TAU*t*n+k
            cx=960+rx*math.cos(ph);cy=565+ry*math.sin(ph)+.12*(cx-960)
            M=cv2.getRotationMatrix2D((p.shape[1]/2,p.shape[0]/2),360*t*(1+i%3),1)
            pp=cv2.warpAffine(p,M,(p.shape[1],p.shape[0]))
            aa=cv2.warpAffine(a,M,(p.shape[1],p.shape[0]))
            blend(f,pp,aa,cx,cy)
        return f
class Titan:
    def __init__(self):
        self.base=bg(35);self.g=Globe(340,35,"titan")
        self.x,self.y=grid(W,H);self.x=(self.x-960)/960;self.y=(self.y-460)/460
        self.roi=np.s_[0:550,:]
    def frame(self,t):
        f=self.base.copy();x=self.x[self.roi];y=self.y[self.roi]
        a=TAU*t
        arc=-.27-.42*np.exp(-x*x*2.7)+.045*np.sin(x*11+a)+.024*np.sin(x*23-2*a)
        v=y-arc
        curtain=np.exp(-(v/.10)**2)*np.clip(.65+.26*np.sin(x*72+4*np.sin(x*8+a)),.05,1)
        curtain+=.35*np.exp(-((v+.12)/.12)**2)
        curtain*=np.exp(-x*x*1.6)
        f[self.roi]=np.uint8(np.clip(f[self.roi]+curtain[:,:,None]*np.array([50,135,28]),0,255))
        p,q=self.g.frame(t);blend(f,p,q,960,810)
        return f
def station_sprite(size,seed):
    # Detailed metallic habitat, trusses, radiators, windows and photovoltaic wings.
    rng=np.random.default_rng(seed);d=size;im=np.zeros((d,d,3),np.uint8);a=np.zeros((d,d),np.uint8)
    def rect(x0,y0,x1,y1,c):
        p=(int(x0*d),int(y0*d));q=(int(x1*d),int(y1*d))
        cv2.rectangle(im,p,q,c,-1,cv2.LINE_AA);cv2.rectangle(a,p,q,255,-1,cv2.LINE_AA)
    def line(x0,y0,x1,y1,c,w=2):
        p=(int(x0*d),int(y0*d));q=(int(x1*d),int(y1*d))
        cv2.line(im,p,q,c,w,cv2.LINE_AA);cv2.line(a,p,q,255,w,cv2.LINE_AA)
    rect(.12,.49,.88,.515,(133,149,160))
    for k in range(17):
        x=.12+k*.044;line(x,.49,x+.022,.515,(53,64,76),2);line(x,.515,x+.022,.49,(190,199,205),1)
    for j in [0,1]:
        for k in [0,1]:
            x=.08+.64*j+.10*k
            rect(x,.14,x+.085,.43,(37,63,103));rect(x,.57,x+.085,.86,(45,70,113))
            for y0 in [.14,.57]:
                for n in range(12):
                    y=y0+n*.024;line(x,y,x+.085,y,(105,130,156),1)
                for n in range(5):line(x+n*.017,y0,x+n*.017,y0+.29,(65,92,128),1)
            line(x+.042,.43,x+.042,.57,(169,177,188),3)
    for k,(x,y,w,h) in enumerate([(.30,.43,.12,.14),(.43,.39,.16,.22),(.60,.44,.12,.12),(.45,.28,.10,.11),(.46,.61,.09,.13)]):
        rect(x,y,x+w,y+h,(112,125,137))
        for n in range(17):
            yy=y+h*n/17;val=int(80+110*math.sin(math.pi*n/17))
            line(x,yy,x+w,yy,(val,val+4,min(val+15,255)),max(1,int(d*h/17)))
        for n in range(7):
            xx=x+w*(n+.5)/7;rect(xx-.003,y+.025,xx+.003,y+.033,(186,205,225))
        line(x,y,x+w,y,(216,224,230),2)
    for x,y in [(.37,.40),(.64,.39),(.55,.24)]:
        line(x,y,x,y-.10,(170,178,190),2);line(x-.03,y-.08,x+.03,y-.08,(184,192,201),2)
    return im,a.astype(np.float32)/255
class Station:
    def __init__(self,lunar=False):
        self.lunar=lunar;self.base=bg(39 if lunar else 36)
        self.g=Globe(460 if lunar else 515,39 if lunar else 36,"moon" if lunar else "earth")
        self.p,self.a=station_sprite(560 if lunar else 670,39 if lunar else 36)
    def frame(self,t):
        f=self.base.copy()
        p,a=self.g.frame(t);blend(f,p,a,1450 if self.lunar else 760,865 if self.lunar else 960)
        ph=TAU*t;angle=11*math.sin(ph)-14 if self.lunar else 8*math.sin(ph)+12
        h,w=self.a.shape;M=cv2.getRotationMatrix2D((w/2,h/2),angle,1)
        c=cv2.warpAffine(self.p,M,(w,h));alpha=cv2.warpAffine(self.a,M,(w,h))
        cx=720+65*math.sin(ph) if self.lunar else 1280+55*math.sin(ph)
        cy=370+20*math.cos(ph)
        blend(f,c,alpha,cx,cy)
        glow(f,cx,cy,11,[30,60,100],.4+.3*math.sin(ph*3))
        return f
class Star:
    def __init__(self,r,seed,color):
        self.r=r;d=r*4;self.color=np.array(color,np.float32)
        x,y=grid(d,d);x-=d/2;y-=d/2
        self.rho=np.hypot(x,y);self.th=np.arctan2(y,x)
        rng=np.random.default_rng(seed)
        n=noise(rng,d,d,[(11,.37),(39,.21),(132,.15),(330,.09)])
        self.n=np.float32(np.clip(.55+n,.05,1))
        self.disk=curve((r-self.rho)/2)
        self.edge=np.exp(-((self.rho-r)/6)**2)
        self.corona=np.exp(-np.maximum(self.rho-r,0)/(r*.38))*(1-self.disk)
    def frame(self,t):
        a=TAU*t
        loops=.5+.5*np.sin(13*self.th+2*np.sin(7*self.th+a)+a)
        f=self.disk*(.95+.75*self.n+.11*np.sin(self.rho*.14+8*self.n-a))+self.edge*.85+self.corona*(.05+.24*loops**3)
        return film(f[:,:,None]*self.color),np.clip(self.disk+self.edge*.9+self.corona*(.18+.48*loops**3),0,1)
class Binary:
    def __init__(self):
        self.base=bg(37,1);self.a=Star(171,37,[.07,.40,1.9]);self.b=Star(98,137,[1.32,.90,.48])
    def frame(self,t):
        f=self.base.copy();q=TAU*t
        for star,x,y in [(self.a,805+155*math.cos(q),510+52*math.sin(q)),(self.b,1140-210*math.cos(q),540-70*math.sin(q))]:
            p,a=star.frame(t);glow(f,x,y,star.r*1.12,[38,45,65],.6);blend(f,p,a,x,y)
        return f
class Comet:
    def __init__(self):
        self.base=bg(38,1);rng=np.random.default_rng(38)
        d=900;x,y=grid(d,420);u=x-710;v=y-210
        tail=np.exp(-np.maximum(-u,0)/210)*np.exp(-(v/(11+.12*np.maximum(-u,0)))**2)*(u<15)
        tail*=curve((u+710)/75)
        n=noise(rng,d,420,[(9,.35),(28,.23),(77,.12),(250,.07)])
        self.tail=tail*np.clip(.65+n,.08,1.2)
        self.x,self.y=u,v
    def frame(self,t):
        f=self.base.copy();q=TAU*t
        cx=960+530*math.sin(q);cy=525-190*math.cos(q)
        tail=self.tail*(.78+.22*np.sin(self.x*.035-TAU*t*3+self.y*.055))
        nucleus=np.exp(-(self.x**2+self.y**2)/45)
        rgb=film(tail[:,:,None]*np.array([.47,.31,.16])+nucleus[:,:,None]*2.6)
        alpha=np.clip(tail*.78+nucleus,0,1)
        M=cv2.getRotationMatrix2D((450,210),-22+7*math.sin(q),1)
        blend(f,cv2.warpAffine(rgb,M,(900,420)),cv2.warpAffine(alpha,M,(900,420)),cx,cy)
        return f
class Ferrofluid:
    def __init__(self):
        rng=np.random.default_rng(4);x,y=grid(W,H)
        x=(x-960)/500;y=(y-540)/500
        self.base=film((.008+.017*np.exp(-(x*x+y*y)*.65))[:,:,None]*np.array([.8,.87,1.]))
        d=900;u,v=grid(d,d);u=(u-d/2)/d*2;v=(v-d/2)/d*2
        self.r=np.hypot(u,v);self.a=np.arctan2(v,u)
        self.tex=noise(rng,d,d,[(9,.24),(32,.11),(110,.06),(380,.03)])
    def frame(self,t):
        a=TAU*t;r=self.r;th=self.a
        ridge=.54+.038*np.sin(th*19-a)+.018*np.sin(th*37+2*a)
        z=np.exp(-((r-ridge)/.13)**2)
        spikes=(.5+.5*np.sin(19*th-a+2*r))**5
        z*=.43+.58*spikes
        dy,dx=np.gradient(z)
        spec=np.clip(.5+dx*54-dy*32,0,1)
        light=(.016+.42*spec**7+.15*(1-spec)**13)*np.clip(z*2,0,1)
        rgb=film(light[:,:,None]*np.array([1.28,.96,.72])+np.clip(self.tex,0,1)[:,:,None]*z[:,:,None]*.015)
        f=self.base.copy();blend(f,rgb,curve(z*3),960,540)
        glow(f,960,540,95,[12,6,3],.3)
        return f
def scene(i):
    return {4:Ferrofluid,32:Nebula,33:Ringed,34:Asteroids,35:Titan,36:Station,37:Binary,38:Comet,39:lambda:Station(True),40:lambda:Nebula(40,True)}[i]()
def sha(p):
    with open(p,"rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def render(i,out,seconds=SECONDS):
    name=SCENES[i];out.mkdir(parents=True,exist_ok=True)
    s=scene(i);n=seconds*FPS
    first=s.frame(0);end=s.frame(1)
    assert first.shape==(H,W,3) and first.dtype==np.uint8
    loop=float(np.mean(np.abs(first.astype(np.float32)-end.astype(np.float32))))
    assert loop<1.0,(name,loop)
    path=out/"wallpaper.webm"
    p=subprocess.Popen(["ffmpeg","-hide_banner","-loglevel","error","-y","-f","rawvideo","-pix_fmt","bgr24","-s",f"{W}x{H}","-r",str(FPS),"-i","-","-an","-c:v","libvpx-vp9","-deadline","realtime","-cpu-used","7","-row-mt","1","-threads","4","-crf","23","-b:v","0","-pix_fmt","yuv420p",str(path)],stdin=subprocess.PIPE)
    movement=[]
    try:
        for j in range(n):
            f=first if j==0 else s.frame(j/n)
            if j in (n//4,n//2,3*n//4):
                movement.append(float(np.mean(np.abs(f.astype(np.float32)-first.astype(np.float32)))))
            if j==n//4:cv2.imwrite(str(out/"poster.webp"),f,[cv2.IMWRITE_WEBP_QUALITY,94])
            p.stdin.write(f.tobytes())
        p.stdin.close()
        if p.wait()!=0:raise RuntimeError("Encode failed")
    except BaseException:
        p.kill();p.wait();raise
    assert max(movement)>.025,(name,movement)
    spec=json.loads(subprocess.check_output(["ffprobe","-v","error","-count_frames","-select_streams","v:0","-show_entries","stream=codec_name,width,height,avg_frame_rate,nb_read_frames:format=duration","-of","json",str(path)]))
    v=spec["streams"][0]
    assert (v["codec_name"],v["width"],v["height"],v["avg_frame_rate"],int(v["nb_read_frames"]))==("vp9",W,H,"60/1",n),v
    assert abs(float(spec["format"]["duration"])-seconds)<.05
    subprocess.run(["ffmpeg","-v","error","-xerror","-i",str(path),"-f","null","-"],check=True)
    manifest={"WallpaperId":f"opsis-100-{i:03d}","Name":name.replace("-"," ").title(),"Author":"OPSIS","Category":"Abstract" if i==4 else "Space","Collection":"OPSIS Cinematic Reconstruction R9 REVIEW","Description":"Original cinematic reinterpretation of archived legacy theme. Visual acceptance pending.","Properties":[]}
    (out/"opsis-wallpaper.json").write_text(json.dumps(manifest,indent=2))
    (out/"index.html").write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0;width:100%;height:100%;background:#000;overflow:hidden}video{width:100%;height:100%;object-fit:cover}</style><video autoplay muted loop playsinline poster="poster.webp" src="wallpaper.webm"></video>')
    report={"id":manifest["WallpaperId"],"scene":name,"status":"REVIEW_ONLY","nativeFrameResolution":[W,H],"renderedFrames":n,"duration":seconds,"format":spec,"sourceLoopMeanAbsoluteError":loop,"motionSampleMeanAbsoluteErrors":movement,"sha256":sha(path),"visualApproval":False,"actualHostPlayback":False,"technique":"Procedural textured cinematic scene and periodic motion; artistic approximation, not physical simulation."}
    (out/"verification.json").write_text(json.dumps(report,indent=2))
    print(json.dumps(report),flush=True)
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("id",type=int,choices=SCENES);p.add_argument("output",type=Path);p.add_argument("--seconds",type=int,default=30);p.add_argument("--preview",action="store_true");a=p.parse_args()
    if a.preview:
        a.output.mkdir(parents=True,exist_ok=True);cv2.imwrite(str(a.output/"preview.png"),scene(a.id).frame(.25))
    else:render(a.id,a.output,a.seconds)
