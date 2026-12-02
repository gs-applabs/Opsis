"""CPU opaque PBR subset: linear-light GGX, UV/normal interpolation and directional shadows.
Camera space +Z forward; +Y down. RGB linear radiance internally, BGR8 at output.
Explicit textures, not automatic glTF material extraction. No indirect GI or volumetric ray tracing.
"""
from dataclasses import dataclass
import numpy as np
import cv2 as cv


def unit(x):
    x=np.asarray(x,float); return x/np.maximum(np.linalg.norm(x,axis=-1,keepdims=True),1e-12)

def srgb_to_linear(x):
    x=np.asarray(x,float);return np.where(x<=.04045,x/12.92,((np.maximum(x,0)+.055)/1.055)**2.4)

def linear_to_srgb(x):
    x=np.maximum(np.asarray(x,float),0);return np.where(x<=.0031308,12.92*x,1.055*x**(1/2.4)-.055)

@dataclass
class Material:
    base_color: tuple=(.8,.8,.8)
    metallic: float=0.
    roughness: float=.4
    emissive: tuple=(0.,0.,0.)
    base_texture: object=None # RGB sRGB in [0,1]
    mr_texture: object=None # RGB linear; G roughness, B metallic (glTF convention)
    alpha_mode: str="OPAQUE"
    opacity: float=1.
    alpha_cutoff: float=.5
    alpha_texture: object=None # linear scalar texture, stored HxWx1
    normal_texture: object=None # tangent-space RGB, linear
    normal_scale: float=1.
    occlusion_texture: object=None
    occlusion_strength: float=1.
    emissive_texture: object=None
    def __post_init__(self):
        for name in ('base_color','emissive'):
            a=np.asarray(getattr(self,name),float)
            if a.shape!=(3,) or not np.isfinite(a).all() or np.any(a<0) or (name=='base_color' and np.any(a>1)):raise ValueError('invalid '+name)
        if not (0<=self.metallic<=1 and .04<=self.roughness<=1):raise ValueError('invalid metallic/roughness')
        if self.alpha_mode not in ("OPAQUE","MASK","BLEND") or not 0<=self.opacity<=1 or not 0<=self.alpha_cutoff<=1 or not 0<=self.occlusion_strength<=1 or not np.isfinite(self.normal_scale):raise ValueError("invalid material alpha or texture factors")
        if self.alpha_texture is not None and (np.ndim(self.alpha_texture)!=3 or self.alpha_texture.shape[2]!=1 or min(self.alpha_texture.shape[:2])<1 or not np.isfinite(self.alpha_texture).all() or np.any((self.alpha_texture<0)|(self.alpha_texture>1))):raise ValueError("invalid alpha texture")
        for tex in (self.base_texture,self.mr_texture,self.normal_texture,self.occlusion_texture,self.emissive_texture):
            if tex is not None and (np.ndim(tex)!=3 or tex.shape[2]!=3 or min(tex.shape[:2])<1 or not np.isfinite(tex).all() or np.any((tex<0)|(tex>1))):raise ValueError('invalid texture')

def sample(tex,uv):
    # Repeat addressing. UV origin bottom left, image origin top left.
    uv=np.asarray(uv,float); h,w=tex.shape[:2]; u=(uv[:,0]%1)*w-.5;v=((1-uv[:,1])%1)*h-.5
    x=np.floor(u).astype(int);y=np.floor(v).astype(int);a=(u-x)[:,None];b=(v-y)[:,None]
    return (tex[y%h,x%w]*(1-a)+tex[y%h,(x+1)%w]*a)*(1-b)+(tex[(y+1)%h,x%w]*(1-a)+tex[(y+1)%h,(x+1)%w]*a)*b

def material_alpha(mat,uv):
    if mat.alpha_mode=='OPAQUE':return np.ones(len(uv))
    a=np.full(len(uv),mat.opacity,dtype=float)
    if mat.alpha_texture is not None:a*=sample(mat.alpha_texture,uv)[:,0]
    return a

def mapped_normal(mat,normal,uv,p,triangle_uv):
    if mat.normal_texture is None:return normal
    d1,d2=p[1]-p[0],p[2]-p[0];u1,u2=triangle_uv[1]-triangle_uv[0],triangle_uv[2]-triangle_uv[0]
    det=u1[0]*u2[1]-u1[1]*u2[0]
    if abs(det)<1e-10:return normal
    tangent=(d1*u2[1]-d2*u1[1])/det
    bitangent=(d2*u1[0]-d1*u2[0])/det
    tangent=unit(tangent-normal*(normal@tangent)[:,None]);b=unit(np.cross(normal,tangent));sign=np.where(b@bitangent<0,-1.,1.)
    # Renderer UV v is flipped relative to glTF. Restore glTF +V normal-map convention.
    b*=(-sign)[:,None]
    n=sample(mat.normal_texture,uv)*2-1;n[:,:2]*=mat.normal_scale
    return unit(tangent*n[:,0:1]+b*n[:,1:2]+normal*n[:,2:3])

def brdf(base,metal,rough,n,v,l,visibility=1.,intensity=2.5,ambient=.12):
    """Cook-Torrance GGX/Smith-Schlick, Schlick Fresnel, Lambert diffuse."""
    n,v,l=unit(n),unit(v),unit(l);h=unit(v+l)
    dot=lambda a,b: np.clip(np.sum(a*b,axis=-1),0,1)
    nl,nv,nh,vh=dot(n,l),dot(n,v),dot(n,h),dot(v,h)
    a2=np.maximum(rough,.04)**4
    D=a2/(np.pi*np.maximum((nh*nh*(a2-1)+1)**2,1e-10))
    k=(rough+1)**2/8
    G=nl/(nl*(1-k)+k)*nv/(nv*(1-k)+k)
    F0=.04*(1-metal[...,None])+base*metal[...,None]
    F=F0+(1-F0)*(1-vh[...,None])**5
    spec=D[...,None]*G[...,None]*F/np.maximum(4*nl*nv,1e-8)[...,None]
    diffuse=(1-F)*(1-metal[...,None])*base/np.pi
    return (diffuse+spec)*(nl*visibility*intensity)[...,None]+ambient*base*(1-.65*metal[...,None])

def clip(poly,near):
    # Attribute rows contain xyz, normal, uv. Linear clipping in camera space.
    out=[]
    for a,b in zip(poly,np.roll(poly,-1,axis=0)):
        x,y=a[2]>=near,b[2]>=near
        if x:out.append(a)
        if x!=y:out.append(a+(b-a)*((near-a[2])/(b[2]-a[2])))
    return np.asarray(out)

def coverage(xy,w,h):
    a,b,c=xy;x0=max(0,int(np.floor(xy[:,0].min())));x1=min(w,int(np.ceil(xy[:,0].max()))+1);y0=max(0,int(np.floor(xy[:,1].min())));y1=min(h,int(np.ceil(xy[:,1].max()))+1)
    if x0>=x1 or y0>=y1:return
    den=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
    if abs(den)<1e-12:return
    yy,xx=np.mgrid[y0:y1,x0:x1];xx=xx+.5;yy=yy+.5
    q=((b[1]-c[1])*(xx-c[0])+(c[0]-b[0])*(yy-c[1]))/den;r=((c[1]-a[1])*(xx-c[0])+(a[0]-c[0])*(yy-c[1]))/den;s=1-q-r
    inside=(q>=-1e-9)&(r>=-1e-9)&(s>=-1e-9)
    return (slice(y0,y1),slice(x0,x1)),np.stack([q,r,s],axis=-1),inside

class PBRScene:
    def __init__(self,w,h,focal,near=.05,light=(-.5,-.7,-1.),shadow_size=512,environment=None,exposure=1.,tone_map=False):
        if min(w,h,focal,near)<=0 or not 32<=shadow_size<=4096:raise ValueError('invalid camera/shadow map')
        self.w,self.h,self.focal,self.near=int(w),int(h),float(focal),float(near)
        if np.asarray(light).shape!=(3,) or not np.isfinite(light).all() or np.linalg.norm(light)<1e-9:raise ValueError('invalid light')
        self.light=unit(light);self.shadow_size=int(shadow_size);self.meshes=[]
        if not np.isfinite(exposure) or exposure<=0:raise ValueError("invalid exposure")
        self.environment=environment;self.exposure=float(exposure);self.tone_map=bool(tone_map)
    def add(self,v,faces,material=None,uv=None,normals=None,occlusion=None):
        v=np.asarray(v,float);faces=np.asarray(faces,int)
        if v.ndim!=2 or v.shape[1]!=3 or len(v)==0 or not np.isfinite(v).all() or faces.ndim!=2 or faces.shape[1]!=3 or not len(faces) or np.any((faces<0)|(faces>=len(v))):raise ValueError('invalid mesh')
        mat=material or Material()
        if uv is None and any(t is not None for t in (mat.base_texture,mat.mr_texture,mat.alpha_texture,mat.normal_texture,mat.occlusion_texture,mat.emissive_texture)):raise ValueError('textured mesh needs UV')
        uv=np.zeros((len(v),2)) if uv is None else np.asarray(uv,float)
        if uv.shape!=(len(v),2) or not np.isfinite(uv).all():raise ValueError('invalid UV')
        if normals is not None:
            normals=np.asarray(normals,float)
            if normals.shape!=v.shape or not np.isfinite(normals).all():raise ValueError('invalid normals')
        if occlusion is not None and (occlusion.shape!=(self.h,self.w) or not np.isfinite(occlusion).all() or np.any((occlusion<0)|(occlusion>1))):raise ValueError('invalid holdout')
        self.meshes.append((v,faces,mat,uv,normals,occlusion))
    def shadow_map(self):
        n=-self.light; ref=np.array([0.,1.,0.]) if abs(n[1])<.95 else np.array([1.,0.,0.]);x=unit(np.cross(ref,n));y=np.cross(n,x);basis=np.stack([x,y,n],axis=1)
        allp=np.concatenate([m[0]@basis for m in self.meshes]);lo=allp[:,:2].min(0);hi=allp[:,:2].max(0);span=max(float((hi-lo).max()),.01)*1.05;mid=(lo+hi)/2;scale=(self.shadow_size-2)/span
        def project(p):
            q=p@basis;return (q[...,:2]-mid)*scale+self.shadow_size/2,q[...,2]
        depth=np.full((self.shadow_size,self.shadow_size),np.inf)
        for v,faces,mat,uv,*_ in self.meshes:
            if mat.alpha_mode=="BLEND":continue # no opaque shadow from translucent surfaces
            xy,z=project(v)
            for ids in faces:
                c=coverage(xy[ids],self.shadow_size,self.shadow_size)
                if c is None:continue
                sl,b,mask=c;d=b@z[ids];r=depth[sl]
                if mat.alpha_mode=="MASK":mask[mask]=material_alpha(mat,b[mask]@uv[ids])>=mat.alpha_cutoff
                r[mask]=np.minimum(r[mask],d[mask])
        return depth,project,span/self.shadow_size
    def render(self,background):
        if background.shape!=(self.h,self.w,3) or background.dtype!=np.uint8:raise ValueError('expected BGR8 background')
        if not self.meshes:return background.copy(),np.full((self.h,self.w),np.inf)
        sm,project,texel=self.shadow_map();depth=np.full((self.h,self.w),np.inf);out=background.copy()
        # Opaque and cutout surfaces establish depth first. Transparent fragments
        # are then sorted per pixel far-to-near, independent of mesh order.
        fragments=[];fragment_count=0
        for v,faces,mat,uv,normals,occ in sorted(self.meshes,key=lambda m:m[2].alpha_mode=='BLEND'):
            for ids in faces:
                p=v[ids];fn=unit(np.cross(p[1]-p[0],p[2]-p[0]));nn=np.tile(fn,(3,1)) if normals is None else normals[ids]
                poly=clip(np.column_stack([p,nn,uv[ids]]),self.near)
                for i in range(1,len(poly)-1):
                    q=poly[[0,i,i+1]];z=q[:,2];xy=q[:,:2]/z[:,None]*self.focal+[self.w/2,self.h/2];c=coverage(xy,self.w,self.h)
                    if c is None:continue
                    sl,b,mask=c; inv=b/z;d=1/np.maximum(inv.sum(-1),1e-12);dr=depth[sl];mask&=d<dr
                    if occ is not None:mask&=occ[sl]<.5
                    if not mask.any():continue
                    attr=(inv[mask]*d[mask,None])@q;pos=attr[:,:3];normal=unit(attr[:,3:6]);view=unit(-pos);normal=np.where((normal*view).sum(-1,keepdims=True)<0,-normal,normal)
                    opacity=material_alpha(mat,attr[:,6:]);keep=(opacity>=mat.alpha_cutoff) if mat.alpha_mode=='MASK' else (opacity>0)
                    if not keep.all():
                        mask[mask]=keep;attr=attr[keep];pos=pos[keep];normal=normal[keep];view=view[keep];opacity=opacity[keep]
                    if not len(pos):continue
                    normal=mapped_normal(mat,normal,attr[:,6:],p,uv[ids])
                    rgb=np.broadcast_to(np.asarray(mat.base_color,float),(len(pos),3)).copy();metal=np.full(len(pos),mat.metallic,dtype=float);rough=np.full(len(pos),mat.roughness,dtype=float)
                    if mat.base_texture is not None:rgb*=srgb_to_linear(sample(mat.base_texture,attr[:,6:]))
                    if mat.mr_texture is not None:
                        mr=sample(mat.mr_texture,attr[:,6:]);metal*=mr[:,2];rough=np.clip(rough*mr[:,1],.04,1)
                    sxy,sz=project(pos);ix=np.floor(sxy[:,0]).astype(int);iy=np.floor(sxy[:,1]).astype(int);vis=np.zeros(len(pos));bias=texel*(1.5+2*(1-np.clip(normal@self.light,0,1)))
                    for dy in (-1,0,1):
                        for dx in (-1,0,1):
                            xx=np.clip(ix+dx,0,self.shadow_size-1);yy=np.clip(iy+dy,0,self.shadow_size-1);vis+=(sz-bias<=sm[yy,xx])/9
                    ao=np.ones(len(pos)) if mat.occlusion_texture is None else 1-mat.occlusion_strength*(1-sample(mat.occlusion_texture,attr[:,6:])[:,0])
                    em=np.broadcast_to(np.asarray(mat.emissive,float),(len(pos),3)).copy()
                    if mat.emissive_texture is not None:em*=srgb_to_linear(sample(mat.emissive_texture,attr[:,6:]))
                    linear=brdf(rgb,metal,rough,normal,view,self.light,vis,ambient=0.)+em
                    if self.environment is not None:linear+=self.environment.shade(rgb,metal,rough,normal,view)*ao[:,None]
                    else:linear+=.12*rgb*(1-.65*metal[:,None])*ao[:,None]
                    linear*=self.exposure
                    if self.tone_map:linear=linear/(1+linear)
                    # Simple exposure clipping; no HDR output/tone-mapping claim.
                    if mat.alpha_mode=='BLEND':
                        yy,xx=np.nonzero(mask);pix=(yy+sl[0].start)*self.w+xx+sl[1].start
                        fragment_count+=len(pix)
                        if fragment_count>4_000_000:raise RuntimeError('transparent fragment budget exceeded; split scene or reduce resolution')
                        fragments.append((pix,d[mask],np.clip(linear[:,::-1],0,1),opacity))
                    else:out[sl][mask]=np.uint8(np.clip(linear_to_srgb(linear[:,::-1]),0,1)*255+.5);dr[mask]=d[mask]
        if fragments:
            pix,z,col,a=(np.concatenate([f[k] for f in fragments]) for k in range(4))
            order=np.lexsort((-z,pix));pix,z,col,a=pix[order],z[order],col[order],a[order]
            # Different triangles meeting at exactly the same projected edge may
            # produce duplicate fragments; keep one at a shared pixel and depth.
            keep=np.r_[True,(pix[1:]!=pix[:-1])|(np.abs(z[1:]-z[:-1])>1e-9)]
            pix,col,a=pix[keep],col[keep],a[keep]
            flat=out.reshape(-1,3);linear=srgb_to_linear(flat[np.unique(pix)].astype(float)/255)
            ids,first,counts=np.unique(pix,return_index=True,return_counts=True)
            for j in range(int(counts.max())):
                ok=counts>j;k=first[ok]+j;alpha=a[k,None];linear[ok]=linear[ok]*(1-alpha)+col[k]*alpha
            flat[ids]=np.uint8(np.clip(linear_to_srgb(linear),0,1)*255+.5)
        return out,depth

def rigid_transform(v,normals,spec,phase):
    """Integer periodic revolutions and sinusoidal translation; rotate normals too."""
    rev=spec.get('revolutions',1)
    if int(rev)!=rev:raise ValueError('integer revolutions required')
    axis=np.asarray(spec.get('axis',[0,1,0]),float);amp=np.asarray(spec.get('translation',[0,0,0]),float)
    if axis.shape!=(3,) or amp.shape!=(3,) or not np.isfinite(axis).all() or not np.isfinite(amp).all() or np.linalg.norm(axis)<1e-10:raise ValueError('invalid rigid motion')
    x,y,z=unit(axis);a=phase*int(rev);c=np.cos(a);s=np.sin(a);k=1-c
    R=np.array([[c+x*x*k,x*y*k-z*s,x*z*k+y*s],[y*x*k+z*s,c+y*y*k,y*z*k-x*s],[z*x*k-y*s,z*y*k+x*s,c+z*z*k]])
    return v@R.T,None if normals is None else normals@R.T,amp*np.sin(phase)
