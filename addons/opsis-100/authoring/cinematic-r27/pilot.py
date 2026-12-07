"""Original 3D fog valley concept. No imported assets. Blender 4.x Cycles."""
import bpy, math, sys, os
from mathutils import Vector
from mathutils.noise import fractal
from pathlib import Path
out=Path(sys.argv[sys.argv.index('--')+1]);out.mkdir(parents=True,exist_ok=True)
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
s=bpy.context.scene
s.render.engine='CYCLES';s.cycles.samples=24;s.cycles.use_denoising=True
s.render.resolution_x=960;s.render.resolution_y=540;s.render.resolution_percentage=100
s.render.fps=12;s.frame_start=1;s.frame_end=48
s.view_settings.view_transform='AgX';s.view_settings.exposure=-.25
s.render.image_settings.file_format='PNG';s.render.film_transparent=False
world=bpy.data.worlds.new('Overcast dawn');world.use_nodes=True;s.world=world
bg=world.node_tree.nodes.get('Background');bg.inputs['Color'].default_value=(.38,.46,.54,1);bg.inputs['Strength'].default_value=.48
def track(o,target):o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(0,-19,8.4));cam=bpy.context.object;track(cam,(1,12,4.0));cam.data.lens=48;cam.data.clip_end=160;s.camera=cam
bpy.ops.object.light_add(type='SUN',location=(7,5,12));sun=bpy.context.object;sun.rotation_euler=(math.radians(38),math.radians(-18),math.radians(-42));sun.data.energy=1.15;sun.data.angle=math.radians(18);sun.data.color=(1,.87,.71)
def terrain(x,y):
    # Sloping valley sides with irregular erosion-like multiscale relief.
    center=2.2*math.sin(y*.085)+1.4*math.sin(y*.17)
    d=x-center
    edge=1-math.exp(-((abs(d)/10)**2))
    large=fractal(Vector((x*.075,y*.085,1.3)),1.0,2.1,5,noise_basis='PERLIN_ORIGINAL')
    detail=fractal(Vector((x*.28,y*.25,4.1)),1.1,2.0,4,noise_basis='PERLIN_ORIGINAL')
    ridge=math.exp(-((d+13)/9)**2)*2.8+math.exp(-((d-16)/8)**2)*4.5
    return -.7+edge*(4.4+ridge+2.7*large+.48*detail)+.12*detail+max(0,y-18)*.025
n=220;verts=[];faces=[]
for j in range(n):
    y=-14+j*82/(n-1)
    for i in range(n):
        x=-38+i*76/(n-1);verts.append((x,y,terrain(x,y)))
for j in range(n-1):
    for i in range(n-1):
        a=j*n+i;faces.append((a,a+1,a+n+1,a+n))
mesh=bpy.data.meshes.new('Eroded valley mesh');mesh.from_pydata(verts,[],faces);mesh.update()
obj=bpy.data.objects.new('Valley',mesh);s.collection.objects.link(obj)
for poly in mesh.polygons:poly.use_smooth=True
mat=bpy.data.materials.new('Muted moss and rock');mat.use_nodes=True;nt=mat.node_tree;bs=nt.nodes.get('Principled BSDF');bs.inputs['Roughness'].default_value=.94
tex=nt.nodes.new('ShaderNodeTexNoise');tex.inputs['Scale'].default_value=1.8;tex.inputs['Detail'].default_value=5;tex.inputs['Roughness'].default_value=.74
coord=nt.nodes.new('ShaderNodeTexCoord');nt.links.new(coord.outputs['Object'],tex.inputs['Vector'])
ramp=nt.nodes.new('ShaderNodeValToRGB');ramp.color_ramp.elements[0].position=.23;ramp.color_ramp.elements[0].color=(.025,.045,.04,1);ramp.color_ramp.elements[1].position=.8;ramp.color_ramp.elements[1].color=(.13,.15,.13,1);nt.links.new(tex.outputs['Fac'],ramp.inputs[0]);nt.links.new(ramp.outputs[0],bs.inputs['Base Color'])
bump=nt.nodes.new('ShaderNodeBump');bump.inputs['Strength'].default_value=.35;bump.inputs['Distance'].default_value=.16;nt.links.new(tex.outputs['Fac'],bump.inputs['Height']);nt.links.new(bump.outputs[0],bs.inputs['Normal']);obj.data.materials.append(mat)
# Volume with gentle altitude attenuation and slowly varying 4D noise.
bpy.ops.mesh.primitive_cube_add(size=2,location=(0,22,1.7));fog=bpy.context.object;fog.scale=(38,43,3.8);bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
fm=bpy.data.materials.new('Soft valley mist');fm.use_nodes=True;nd=fm.node_tree.nodes;lk=fm.node_tree.links;nd.clear()
outn=nd.new('ShaderNodeOutputMaterial');vol=nd.new('ShaderNodeVolumePrincipled');vol.inputs['Color'].default_value=(.68,.74,.78,1);vol.inputs['Anisotropy'].default_value=.35
tc=nd.new('ShaderNodeTexCoord');sep=nd.new('ShaderNodeSeparateXYZ');lk.new(tc.outputs['Generated'],sep.inputs[0])
height=nd.new('ShaderNodeMapRange');height.inputs['From Min'].default_value=.18;height.inputs['From Max'].default_value=1;height.inputs['To Min'].default_value=1;height.inputs['To Max'].default_value=0;lk.new(sep.outputs['Z'],height.inputs['Value'])
noise=nd.new('ShaderNodeTexNoise');noise.noise_dimensions='4D';noise.inputs['Scale'].default_value=.46;noise.inputs['Detail'].default_value=2;lk.new(tc.outputs['Object'],noise.inputs['Vector'])
# Tiny cyclic noise variation, constant illumination and fixed camera.
for frame,val in [(1,.2),(25,.28),(49,.2)]:noise.inputs['W'].default_value=val;noise.inputs['W'].keyframe_insert('default_value',frame=frame)
mul=nd.new('ShaderNodeMath');mul.operation='MULTIPLY';lk.new(height.outputs[0],mul.inputs[0]);lk.new(noise.outputs['Fac'],mul.inputs[1])
density=nd.new('ShaderNodeMath');density.operation='MULTIPLY';density.inputs[1].default_value=.19;lk.new(mul.outputs[0],density.inputs[0]);lk.new(density.outputs[0],vol.inputs['Density']);lk.new(vol.outputs['Volume'],outn.inputs['Volume']);fog.data.materials.append(fm)
s.render.filepath=str(out/'frame-');bpy.ops.wm.save_as_mainfile(filepath=str(out/'original-valley.blend'))
bpy.ops.render.render(animation=True)
