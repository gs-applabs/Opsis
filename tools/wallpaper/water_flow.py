"""OPSIS offline wallpaper production: reference-guided overshot-wheel water.
Analytic projected gravity/advection approximation, not a Navier-Stokes solver.
Uses a single liquid discharge/impact/river phase; never copies background scenery
as a smoke or water texture. Requires numpy and OpenCV (existing production deps).
References: https://commons.wikimedia.org/wiki/File:Storckensohn_water_wheel.ogv
https://commons.wikimedia.org/wiki/File:Oberschlaechtiges_Wasserrad.ogv
"""
from dataclasses import dataclass
import math
import cv2 as cv
import numpy as np

@dataclass(frozen=True)
class Stream:
    x: float; y: float; end_y: float; vx: float; vy: float; gravity: float
    width: float; spread: float; strength: float = 1.
    def travel_time(self, y):
        d = np.maximum(0., np.asarray(y) - self.y)
        return 2*d/(self.vy+np.sqrt(self.vy*self.vy+2*self.gravity*d))
    def position(self, age):
        return self.x+self.vx*age, self.y+self.vy*age+.5*self.gravity*age*age

class WheelDischarge:
    """Coherent liquid ribbons, paddle spill, ballistic spray and advected foam.
    Coordinates are projected screen pixels, with +y pointing downstream/down.
    Tune the profile to the scene and keep rigid objects in the caller's mask.
    """
    def __init__(self, streams, box, foam_box, impact, period=30., wheel_period=10., seed=20261208):
        self.streams=streams;self.box=box;self.foam_box=foam_box;self.period=period;self.wheel_period=wheel_period;self.impact=impact
        rng=np.random.default_rng(seed);self.rng=rng
        # Independent procedural fluid density (never a cropped source image).
        n=np.zeros((4096,256),np.float32)
        for h,w,a in [(96,14,.32),(384,49,.33),(1024,113,.23),(4096,256,.12)]:
            v=rng.random((h,w),dtype=np.float32);n+=a*cv.resize(v,(256,4096),interpolation=cv.INTER_LINEAR)
        self.noise=n;self.fields=[]
        self.filaments=cv.resize(rng.random((1536,81),dtype=np.float32),(256,4096),interpolation=cv.INTER_LINEAR)
        x,y,w,h=box; yy,xx=np.indices((h,w),np.float32);self.xx=xx;self.yy=yy
        X=xx+x;Y=yy+y
        for s in streams:
            age=s.travel_time(Y).astype(np.float32);centre=s.x+s.vx*age
            progress=np.clip((Y-s.y)/(s.end_y-s.y),0,1)
            width=s.width+s.spread*progress**1.25
            cross=((X-centre)/width).astype(np.float32)
            edge=np.clip((Y-s.y+1)/7,0,1)*np.clip((s.end_y-Y+3)/12,0,1)
            self.fields.append((s,age,progress,cross,edge.astype(np.float32)))
        self.spray=rng.random((240,5),dtype=np.float32)
        fx,fy,fw,fh=foam_box;fyv,fxv=np.indices((fh,fw),np.float32)
        self.fx=fxv+fx-impact[0];self.fy=fyv+fy-impact[1]
        z=np.maximum(self.fy,0);cw=15+.49*z
        self.foam_env=np.zeros_like(self.fx);self.impact_env=np.zeros_like(self.fx)
        for stream in self.streams:
            ix,iy=stream.position(float(stream.travel_time(stream.end_y)))
            dx=fxv+fx-ix;dy=fyv+fy-iy;z=np.maximum(dy,0);cw=12+.55*z
            self.foam_env=np.maximum(self.foam_env,np.exp(-((dx+.23*z)/cw)**2)*np.exp(-z/48)*np.clip((dy+5)/7,0,1))
            self.impact_env=np.maximum(self.impact_env,np.exp(-(dx/18)**2-(dy/5)**2))
    def sample(self,u,v):
        return cv.remap(self.noise,np.mod(u,255).astype(np.float32),np.mod(v,4096).astype(np.float32),cv.INTER_LINEAR,borderMode=cv.BORDER_WRAP)
    @staticmethod
    def over(dst,color,alpha):
        a=np.clip(alpha,0,1)[...,None].astype(np.float32);dst[:]=np.clip(dst*(1-a)+color*a,0,255).astype(np.uint8)
    def apply(self,frame,t,foam_allowed=None):
        x,y,w,h=self.box;roi=frame[y:y+h,x:x+w];phase=(t%self.period)/self.period
        density=np.zeros((h,w),np.float32);spec=np.zeros_like(density)
        for s,age,q,cross,edge in self.fields:
            # Advect along material travel time: upstream features move DOWNWARD.
            v=(phase-age/self.period)*4096
            n=self.sample(cross*50+128+8*q,v)
            fine=self.sample(cross*115+91,v*3+173)
            filament=cv.remap(self.filaments,np.mod(cross*82+128+5*q,256).astype(np.float32),np.mod(v*2+371,4096).astype(np.float32),cv.INTER_LINEAR,borderMode=cv.BORDER_WRAP)
            broad=self.sample(cross*25+124,v+551)
            bend=(broad-.5)*(.5+.5*q)
            z=np.abs(cross-bend)
            envelope=np.clip((1.12-z)/.50,0,1)**1.25*edge
            envelope*=np.clip((1.24-z+.32*(n-.5))/.55,0,1)
            bucket=.86+.14*np.cos(2*np.pi*12*(t-age)/self.wheel_period)
            breakup=np.clip((n-.23)*2.1,0,1)
            crest=np.clip((.65*filament+.35*fine-.30)*2.8,0,1)**.7
            a=envelope*(.27+.41*breakup+.40*crest)*bucket*s.strength
            density=1-(1-density)*(1-np.clip(a,0,.91))
            spec=np.maximum(spec,envelope*crest*(.64+.36*n)*s.strength)
        refr=self.sample(self.xx*2.7+31,self.yy*3.1-phase*4096)
        back=cv.remap(roi,(self.xx+(refr-.5)*2.1*density).astype(np.float32),(self.yy+.8*density).astype(np.float32),cv.INTER_LINEAR,borderMode=cv.BORDER_REFLECT_101)
        level=np.clip(.31+.95*spec,0,1)[...,None]
        tint=np.array([145,159,175],np.float32)+(np.array([244,250,255],np.float32)-np.array([145,159,175],np.float32))*level
        rgb=back*(.18-.12*level)+tint*(.82+.12*level)
        self.over(roi,rgb,density)
        drops=np.zeros((h,w),np.uint8)
        for j,(offset,side,sz,rate,spread) in enumerate(self.spray):
            s=self.streams[j%len(self.streams)];life=float(s.travel_time(s.end_y));q=(offset+(t%self.period)*round((.8+.4*rate)*self.period)/self.period)%1;age=q*life
            px,py=s.position(age);px+=(side-.5)*(s.width*2+age*32);py+=2*(spread-.5)
            px-=x;py-=y
            if 1<px<w-1 and 1<py<h-2:
                intensity=int((55+165*sz)*min(1,q*12)*(1-.55*q));r=1 if sz<.86 else 2
                cv.ellipse(drops,(round(px*16),round(py*16)),(r*10,round((1.1+2.6*q)*16)),10,0,360,intensity,-1,cv.LINE_AA,4)
        self.over(roi,np.array([222,231,237],np.float32),drops.astype(np.float32)/255*.72)
        fx,fy,fw,fh=self.foam_box;out=frame[fy:fy+fh,fx:fx+fw]
        n=self.sample(self.fx*2.5+128,(self.fy*2.9-phase*4096*2))
        fine=self.sample(self.fx*6.1+21,self.fy*5.4-phase*4096*3)
        patches=np.clip((n-.47)*3.2,0,1)*(.35+.65*fine)
        foam=self.foam_env*patches*.80+self.impact_env*(.49+.44*fine)
        if foam_allowed is not None:foam*=foam_allowed
        self.over(out,np.array([218,224,225],np.float32),foam)
