"""Loopable prescribed boat path, approximate dispersive wake and hydrostatic pose.
Not a coupled Navier-Stokes or rigid-hull solver. World coordinates X,Y(up),Z.
"""
import numpy as np
from waves import WaveField

class BoatPath:
    def __init__(self,duration,center=(2.,2.),radius=1.,cycles=1):
        if not np.isfinite([duration,*center,radius,cycles]).all() or duration<=0 or radius<=0 or int(cycles)!=cycles or cycles<1:raise ValueError('invalid boat path')
        self.duration=duration;self.center=np.asarray(center,float);self.radius=radius;self.omega=2*np.pi*cycles/duration
    def sample(self,t):
        p=self.omega*(t%self.duration);c,s=np.cos(p),np.sin(p)
        return self.center+self.radius*np.array([c,s]),self.radius*self.omega*np.array([-s,c])

class WakeField(WaveField):
    def __init__(self,boat, strength=.10,wavelength=.65,decay=2.,**kwargs):
        super().__init__(**kwargs)
        if not np.isfinite([strength,wavelength,decay]).all() or strength<0 or min(wavelength,decay)<=0:raise ValueError('invalid wake')
        if not np.isclose(boat.duration,self.duration):raise ValueError('duration mismatch')
        self.boat=boat;self.strength=strength;self.wavelength=wavelength;self.decay=decay
    def wake(self,x,z,t):
        pos,v=self.boat.sample(t);forward=v/np.linalg.norm(v);d=np.stack(np.broadcast_arrays(np.asarray(x)-pos[0],np.asarray(z)-pos[1]),-1)
        aft=-d@forward;side=d@np.array([-forward[1],forward[0]])
        s=np.maximum(aft,0);width=.16+.34*s
        env=(1-np.exp(-s*s/.12))*np.exp(-s/self.decay)
        flank=np.exp(-((np.abs(side)-width)/(.12+.12*s))**2)
        h=self.strength*env*flank*np.sin(2*np.pi*(s+.5*np.abs(side))/self.wavelength)
        return h,np.clip(env*flank*(.5+.5*np.cos(2*np.pi*s/self.wavelength)),0,1)
    def sample(self,x,z,t):
        h,n,v=super().sample(x,z,t);e=1e-4;w,_=self.wake(x,z,t)
        dx=(self.wake(np.asarray(x)+e,z,t)[0]-self.wake(np.asarray(x)-e,z,t)[0])/(2*e)
        dz=(self.wake(x,np.asarray(z)+e,t)[0]-self.wake(x,np.asarray(z)-e,t)[0])/(2*e)
        dt=(self.wake(x,z,t+e)[0]-self.wake(x,z,t-e)[0])/(2*e)
        normal=np.stack([n[...,0]/n[...,1]-dx,np.ones_like(h),n[...,2]/n[...,1]-dz],-1);normal/=np.linalg.norm(normal,axis=-1,keepdims=True)
        return h+w,normal,v+dt
    def pose(self,t,draft=.1):
        pos,v=self.boat.sample(t);h,n,_=super().sample(*pos,t);f=np.array([v[0],0,v[1]]);f-=n*np.dot(f,n);f/=np.linalg.norm(f);right=np.cross(n,f)
        return np.array([pos[0],h-draft,pos[1]]),np.column_stack([right,n,f])
