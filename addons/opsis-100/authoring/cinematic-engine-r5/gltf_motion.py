"""Offline glTF 2.0 animation subset: GLB, linear/step TRS channels and linear skinning.
Supports cubic Hermite TRS in addition to linear/step. Rejects sparse, morph and external resources. No network.
"""
import json,struct
from pathlib import Path
import numpy as np

TYPES={5120:'i1',5121:'u1',5122:'<i2',5123:'<u2',5125:'<u4',5126:'<f4'}
SIZES={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}

def quaternion(q):
    q=np.asarray(q,dtype=float);n=np.linalg.norm(q)
    if n<1e-12:raise ValueError('zero quaternion')
    return q/n

def slerp(a,b,u):
    a,b=quaternion(a),quaternion(b);d=float(a@b)
    if d<0:b=-b;d=-d
    if d>.9995:return quaternion((1-u)*a+u*b)
    th=np.arccos(np.clip(d,-1,1));return (np.sin((1-u)*th)*a+np.sin(u*th)*b)/np.sin(th)

def trs(t,r,s):
    x,y,z,w=quaternion(r);m=np.eye(4);m[:3,:3]=np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])*np.asarray(s)[None,:];m[:3,3]=t;return m

class GLBMotion:
    def __init__(self,path):
        data=Path(path).read_bytes();magic,version,size=struct.unpack_from('<4sII',data)
        if magic!=b'glTF' or version!=2 or size!=len(data):raise ValueError('invalid GLB2')
        self.bin=b'';self.doc=None;i=12
        while i<len(data):
            n,k=struct.unpack_from('<I4s',data,i);i+=8;chunk=data[i:i+n];i+=n
            if len(chunk)!=n:raise ValueError('truncated chunk')
            if k==b'JSON':self.doc=json.loads(chunk)
            elif k==b'BIN\x00':self.bin=chunk
        if self.doc is None:raise ValueError('missing GLB JSON')
        if any('uri' in b for b in self.doc.get('buffers',[])) or len(self.doc.get('buffers',[]))>1:raise ValueError('external/multiple buffers unsupported')
        self.nodes=self.doc.get('nodes',[]);self.parents={}
        for i,node in enumerate(self.nodes):
            for j in node.get('children',[]):
                if j in self.parents:raise ValueError('multiple parents')
                self.parents[j]=i
        self.animations=self.doc.get('animations',[])
    def accessor(self,index):
        a=self.doc['accessors'][index]
        if 'sparse' in a or 'bufferView' not in a:raise ValueError('sparse/implicit accessor unsupported')
        v=self.doc['bufferViews'][a['bufferView']];dt=np.dtype(TYPES[a['componentType']]);k=SIZES[a['type']];stride=v.get('byteStride',k*dt.itemsize);offset=v.get('byteOffset',0)+a.get('byteOffset',0);n=a['count'];end=offset+(n-1)*stride+k*dt.itemsize if n else offset
        if stride<k*dt.itemsize or offset<0 or end>min(len(self.bin),v.get('byteOffset',0)+v['byteLength']):raise ValueError('accessor bounds')
        q=np.ndarray((n,k),dtype=dt,buffer=self.bin,offset=offset,strides=(stride,dt.itemsize)).copy()
        if a.get('normalized') and dt.kind in 'iu':q=np.maximum(q.astype(float)/np.iinfo(dt).max,-1)
        return q
    def pose(self,t,animation=0):
        nodes=self.nodes;values=[{k:np.asarray(n.get(k,d),float) for k,d in [('translation',[0,0,0]),('rotation',[0,0,0,1]),('scale',[1,1,1])]} for n in nodes];changed=set()
        if self.animations:
            anim=self.animations[animation];samplers=anim['samplers']
            for c in anim['channels']:
                n=c['target']['node'];kind=c['target']['path'];s=samplers[c['sampler']];method=s.get('interpolation','LINEAR')
                if kind not in values[n] or method not in ('LINEAR','STEP','CUBICSPLINE') or 'matrix' in nodes[n]:raise ValueError('unsupported channel')
                ts=self.accessor(s['input']).ravel();vs=self.accessor(s['output']);
                if not len(ts) or len(vs)!=len(ts)*(3 if method=='CUBICSPLINE' else 1) or not np.isfinite(ts).all() or not np.isfinite(vs).all() or np.any(np.diff(ts)<=0):raise ValueError('invalid keyframes')
                i=int(np.clip(np.searchsorted(ts,t,side='right')-1,0,len(ts)-1));j=min(i+1,len(ts)-1);u=0 if j==i or method=='STEP' else float(np.clip((t-ts[i])/(ts[j]-ts[i]),0,1))
                if method=='CUBICSPLINE':
                    # glTF tangents are derivatives per second, not control points.
                    dt=ts[j]-ts[i];a,b=vs[3*i+1],vs[3*j+1];m0,m1=vs[3*i+2]*dt,vs[3*j]*dt
                    q=(2*u**3-3*u*u+1)*a+(u**3-2*u*u+u)*m0+(-2*u**3+3*u*u)*b+(u**3-u*u)*m1
                    values[n][kind]=quaternion(q) if kind=='rotation' else q
                else:values[n][kind]=slerp(vs[i],vs[j],u) if kind=='rotation' else vs[i]*(1-u)+vs[j]*u
                changed.add(n)
        local=[np.asarray(n['matrix']).reshape(4,4).T if 'matrix' in n else trs(v['translation'],v['rotation'],v['scale']) for n,v in zip(nodes,values)];world={};visiting=set()
        def visit(i):
            if i in visiting:raise ValueError('cyclic hierarchy')
            if i not in world:
                visiting.add(i);world[i]=visit(self.parents[i])@local[i] if i in self.parents else local[i];visiting.remove(i)
            return world[i]
        return np.array([visit(i) for i in range(len(nodes))])
    def primitive(self,node_index,t,primitive_index=0,animation=0):
        node=self.nodes[node_index];p=self.doc['meshes'][node['mesh']]['primitives'][primitive_index];a=p['attributes'];pos=self.accessor(a['POSITION']);world=self.pose(t,animation);hom=np.column_stack([pos,np.ones(len(pos))]);
        if p.get('mode',4)!=4 or p.get('targets'):raise ValueError('triangles only; no morphs')
        idx=self.accessor(p['indices']).ravel() if 'indices' in p else np.arange(len(pos));faces=idx.reshape(-1,3)
        if 'skin' in node:
            skin=self.doc['skins'][node['skin']];joints=skin['joints'];ib=self.accessor(skin['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1) if 'inverseBindMatrices' in skin else np.repeat(np.eye(4)[None],len(joints),axis=0);mats=world[joints]@ib
            if 'JOINTS_1' in a or 'WEIGHTS_1' in a:raise ValueError('more than four joint weights unsupported')
            ji=self.accessor(a['JOINTS_0']).astype(int);wt=self.accessor(a['WEIGHTS_0']).astype(float);ws=wt.sum(1,keepdims=True)
            if np.any(ws<=0) or np.any(ji<0) or np.any(ji>=len(joints)):raise ValueError('invalid skin weights/joints')
            result=np.einsum('nkij,nj,nk->ni',mats[ji],hom,wt/ws)
        else:result=hom@world[node_index].T
        return result[:,:3],faces
