"""Embedded opaque glTF 2.0 materials and skinned normals. Unsupported semantics fail closed."""
import cv2 as cv
import numpy as np
from gltf_motion import GLBMotion
from pbr_scene import Material,unit

class GLBPBR(GLBMotion):
    def __init__(self,path):
        super().__init__(path)
        if self.doc.get('extensionsRequired'):raise ValueError('required glTF extensions unsupported')
        self._materials={};self._images={}
    def texture(self,info):
        if info.get('texCoord',0)!=0 or info.get('extensions'):raise ValueError('only TEXCOORD_0 without texture transforms supported')
        t=self.doc['textures'][info['index']];i=t['source'];s=self.doc.get('samplers',[])[t['sampler']] if 'sampler' in t else {}
        if any(s.get(k,10497)!=10497 for k in ('wrapS','wrapT')):raise ValueError('only repeat texture addressing supported')
        if i not in self._images:
            im=self.doc['images'][i]
            if 'bufferView' not in im or 'uri' in im:raise ValueError('only embedded images supported')
            v=self.doc['bufferViews'][im['bufferView']];off=v.get('byteOffset',0);end=off+v['byteLength']
            if off<0 or end>len(self.bin):raise ValueError('image bounds')
            raw=cv.imdecode(np.frombuffer(self.bin[off:end],np.uint8),cv.IMREAD_UNCHANGED)
            if raw is None or raw.dtype!=np.uint8 or raw.ndim!=3 or raw.shape[2] not in (3,4):raise ValueError('invalid embedded RGB image')
            self._images[i]=raw[:,:,:3][:,:,::-1].astype(np.float32)/255
        return self._images[i]
    def material(self,index):
        if index not in self._materials:
            m={} if index is None else self.doc['materials'][index];p=m.get('pbrMetallicRoughness',{})
            if m.get('alphaMode','OPAQUE')!='OPAQUE' or m.get('extensions') or any(k in m for k in ('normalTexture','occlusionTexture','emissiveTexture')):raise ValueError('unsupported alpha, material extension or auxiliary texture')
            col=p.get('baseColorFactor',[1,1,1,1]);rough=float(p.get('roughnessFactor',1))
            if not 0<=rough<=1:raise ValueError('invalid roughness')
            self._materials[index]=Material(base_color=tuple(col[:3]),metallic=p.get('metallicFactor',1),roughness=max(.04,rough),emissive=tuple(m.get('emissiveFactor',[0,0,0])),base_texture=self.texture(p['baseColorTexture']) if 'baseColorTexture' in p else None,mr_texture=self.texture(p['metallicRoughnessTexture']) if 'metallicRoughnessTexture' in p else None)
        return self._materials[index]
    def surface(self,node_index,t,primitive_index=0,animation=0):
        node=self.nodes[node_index];p=self.doc['meshes'][node['mesh']]['primitives'][primitive_index];a=p['attributes'];v,faces=self.primitive(node_index,t,primitive_index,animation)
        if 'COLOR_0' in a:raise ValueError('vertex color unsupported')
        uv=self.accessor(a['TEXCOORD_0']).astype(float) if 'TEXCOORD_0' in a else None
        if uv is not None:uv[:,1]=1-uv[:,1] # glTF top-left -> renderer bottom-left
        normals=None
        if 'NORMAL' in a:
            n=self.accessor(a['NORMAL']).astype(float);world=self.pose(t,animation)
            if 'skin' in node:
                skin=self.doc['skins'][node['skin']];joints=skin['joints'];ib=self.accessor(skin['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1) if 'inverseBindMatrices' in skin else np.repeat(np.eye(4)[None],len(joints),axis=0);mats=world[joints]@ib
                ji=self.accessor(a['JOINTS_0']).astype(int);wt=self.accessor(a['WEIGHTS_0']).astype(float);wt/=wt.sum(1,keepdims=True)
                # Inverse transpose of per-vertex blended linear transform.
                blend=np.einsum('nkij,nk->nij',mats[ji,:,:],wt)[:,:3,:3];normals=unit(np.einsum('nji,nj->ni',np.linalg.pinv(blend),n))
            else:normals=unit(n@np.linalg.pinv(world[node_index,:3,:3]))
        return v,faces,self.material(p.get('material')),uv,normals
    def surfaces(self,node_index,t,animation=0):
        return [self.surface(node_index,t,i,animation) for i in range(len(self.doc['meshes'][self.nodes[node_index]['mesh']]['primitives']))]
