"""Deterministic impulse contacts for spheres and ground plane. No angular
momentum, friction, mesh collisions, or continuous collision detection."""
import numpy as np

class SphereWorld:
    def __init__(self,positions,velocities,radii,masses,gravity=(0,-9.81,0),restitution=.8):
        self.p=np.array(positions,dtype=float,copy=True);self.v=np.array(velocities,dtype=float,copy=True);self.r=np.array(radii,float);m=np.array(masses,float);self.g=np.array(gravity,float);self.e=float(restitution)
        n=len(self.r)
        if self.p.shape!=(n,3) or self.v.shape!=(n,3) or m.shape!=(n,) or self.g.shape!=(3,) or not all(np.isfinite(a).all() for a in (self.p,self.v,self.r,m,self.g)) or min(self.r)<=0 or min(m)<=0 or not 0<=self.e<=1:raise ValueError('invalid bodies')
        self.inv=1/m
    def step(self,dt,substeps=8):
        if not 0<dt<=.2 or not 1<=substeps<=128:raise ValueError('invalid timestep')
        d=dt/substeps
        for _ in range(substeps):
            self.v+=self.g*d;self.p+=self.v*d
            for i in range(len(self.r)):
                for j in range(i):
                    delta=self.p[i]-self.p[j];dist=np.linalg.norm(delta);gap=self.r[i]+self.r[j]-dist
                    if gap<=0:continue
                    n=delta/dist if dist>1e-12 else np.array([1.,0,0]);den=self.inv[i]+self.inv[j]
                    self.p[i]+=n*gap*self.inv[i]/den;self.p[j]-=n*gap*self.inv[j]/den
                    speed=np.dot(self.v[i]-self.v[j],n)
                    if speed<0:
                        impulse=-(1+self.e)*speed/den;self.v[i]+=impulse*self.inv[i]*n;self.v[j]-=impulse*self.inv[j]*n
            for i in range(len(self.r)):
                if self.p[i,1]<self.r[i]:
                    self.p[i,1]=self.r[i]
                    if self.v[i,1]<0:self.v[i,1]*=-self.e
        return self.p.copy()
