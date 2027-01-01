"""Blender 5.3 review assembly. Leave the shipping Library and GLB unchanged."""
from pathlib import Path
import math
import re
import sys

import bpy
import numpy as np
from mathutils import Vector

art = Path(__file__).resolve().parent
out = art.parents[2]/'artifacts'/'cryoposes'
renders = out/'soft-foil'
renders.mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(art/'Library.blend'))
bpy.context.preferences.filepaths.save_version = 0
scene = bpy.context.scene
source = bpy.data.collections['Frozen']
for collection in scene.collection.children:
    collection.hide_render = collection.hide_viewport = True
names = ('Classic','Reach','Brace','Catnap','Flip')
font = (art.parent/'carbon-nite-nite.lib'/'DotMatrix.cs').read_text(encoding='utf8')
glyphs = {k:int(v,16) for k,v in re.findall("'([A-Z])' => 0x([0-9a-f]+)",font)}

def glowing(name, color, power):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    tree = mat.node_tree
    emit = tree.nodes.new('ShaderNodeEmission')
    emit.inputs['Color'].default_value = (*color,1)
    emit.inputs['Strength'].default_value = power
    tree.links.new(emit.outputs[0],tree.nodes.get('Material Output').inputs[0])
    return mat

led = glowing('Readout',(.03,.78,1),3.8)
green = glowing('Occupied',(.04,1,.2),2.4)
strip = glowing('Cool perimeter',(.06,.44,.86),1.6)
glass = bpy.data.materials.new('Review window')
glass.use_nodes = True
tree = glass.node_tree
pane = tree.nodes.new('ShaderNodeBsdfTransparent')
pane.inputs[0].default_value = (.81,.935,1,1)
tree.links.new(pane.outputs[0],tree.nodes.get('Material Output').inputs[0])

def label(name,collection):
    vs,fs = [],[]
    for i,char in enumerate(name.upper()):
        for c in range(5):
            for r in range(7):
                if not glyphs[char] & (1<<(8*c+r)):
                    continue
                x = .0092*(6*i+c-(6*len(name)-2)/2)
                z = .873+.0092*(3-r)
                fs.append(tuple(range(len(vs),len(vs)+4)))
                vs.extend((x+u*.0038,-1.001,z+v*.0038) for u,v in [(-1,-1),(1,-1),(1,1),(-1,1)])
    mesh = bpy.data.meshes.new(name+' label')
    mesh.from_pydata(vs,[],fs)
    mesh.materials.append(led)
    collection.objects.link(bpy.data.objects.new(name+' panel',mesh))

def sculpt(obj,name):
    me = obj.data = obj.data.copy()
    me.name = name+' casting'
    depths = np.loadtxt(out/name/'relief.txt').ravel()
    assert len(me.vertices) == len(depths) == 1995 and depths.max()<.23
    for v,d in zip(me.vertices,depths):
        v.co.y = -d
    if name!='Classic':
        for loop in me.uv_layers.active.data:
            loop.uv.x = (loop.uv.x-.5)*2
    me.update()
    mat = me.materials[0] = me.materials[0].copy()
    mat.name = name+' foil'
    for node in mat.node_tree.nodes:
        if node.type=='TEX_IMAGE':
            path = out/name/node.image.name.replace('CNN_', 'CNN_' if name=='Classic' else name+'_')
            space = node.image.colorspace_settings.name
            node.image = bpy.data.images.load(str(path))
            node.image.colorspace_settings.name = space

def area(group,name,where,target,energy,size,color):
    light = bpy.data.lights.new(name,'AREA')
    light.energy = energy
    light.color = color
    light.shape = 'DISK'
    light.size = size
    obj = bpy.data.objects.new(name,light)
    group.objects.link(obj)
    obj.location = where
    obj.rotation_euler = (Vector(target)-Vector(where)).to_track_quat('-Z','Y').to_euler()

groups = []
for name in names:
    col = bpy.data.collections.new(name)
    scene.collection.children.link(col)
    groups.append(col)
    for ref in list(source.objects):
        obj = ref.copy()
        col.objects.link(obj)
        kind = ref.data.name.removeprefix('CNN_')
        obj.name = name+' '+kind
        if kind=='Imprint':
            sculpt(obj,name)
        elif kind in ('Occupied','Lights','Pane'):
            obj.material_slots[0].link = 'OBJECT'
            obj.material_slots[0].material = {'Pane':glass,'Lights':strip,'Occupied':green}[kind]
    label(name,col)
    for sign in [-1,1]:
        area(col,name+' rail',(0,-.956,.715*sign),(0,-.66,0),1.15,.36,(.18,.58,1))
    # Studio softboxes light the metal and leave the occluded wrinkles legible.
    area(col,name+' key',(-.86,-2.25,1.24),(0,-.68,.08),32,.86,(1,.91,.81))
    area(col,name+' reflection',(-.42,-2.65,.42),(0,-.69,.1),12,.46,(.9,.97,1))
    area(col,name+' edge',(.91,-1.84,.24),(0,-.74,.08),11,.62,(.64,.82,1))

world = bpy.data.worlds.new('Review studio')
scene.world = world
world.use_nodes = True
tree = world.node_tree
back = tree.nodes.get('Background')
back.inputs[0].default_value = (.33,.4,.53,1)
back.inputs[1].default_value = .27
path = tree.nodes.new('ShaderNodeLightPath')
mix = tree.nodes.new('ShaderNodeMixRGB')
mix.inputs[1].default_value = (.33,.4,.53,1)
mix.inputs[2].default_value = (.012,.021,.036,1)
tree.links.new(path.outputs['Is Camera Ray'],mix.inputs[0])
tree.links.new(mix.outputs[0],back.inputs[0])

camera = bpy.data.objects.new('Review camera',bpy.data.cameras.new('Front'))
scene.collection.objects.link(camera)
scene.camera = camera
camera.data.type = 'ORTHO'
camera.location = (0,-7,0)
camera.rotation_euler.x = math.pi/2
scene.render.engine = 'CYCLES'
scene.cycles.samples = 6 if 'draft' in sys.argv else 14
scene.cycles.max_bounces = 4
scene.view_settings.exposure = -.8
scene.cycles.use_denoising = True
scene.view_settings.view_transform = 'AgX'
scene.view_settings.look = 'AgX - Medium High Contrast'
scene.render.image_settings.file_format = 'PNG'
scene.render.resolution_percentage = 60 if 'draft' in sys.argv else 100

origins = {obj:obj.location.copy() for col in groups for obj in col.objects}

def arrange(layout,scale,w,h,file):
    for col,(x,z) in zip(groups,layout):
        for obj in col.objects:
            obj.location = origins[obj]+Vector((x,0,z))
    scene.render.resolution_x,scene.render.resolution_y = w,h
    camera.data.ortho_scale = scale
    scene.render.filepath = str(renders/file)

if 'lineup' not in sys.argv:
    arrange([(-4.2,0),(-.78,1.025),(.78,1.025),(-.78,-1.025),(.78,-1.025)],4.20,1728,2240,'Four-poses.png')
    bpy.ops.render.render(write_still=True)
if 'draft' not in sys.argv:
    arrange([((i-2)*1.56,0) for i in range(5)],7.86,3540,990,'Five-poses.png')
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=str(renders/'Carbon-Nite-Nite-Poses.blend'),compress=True)
    bpy.ops.render.render(write_still=True)
