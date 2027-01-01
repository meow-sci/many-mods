"""Build the reusable hardware library in an empty Blender 5.3 session."""
from pathlib import Path
from math import pi, sin, cos
from random import Random
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parent
rng = Random(785)
scene = bpy.context.scene
for obj in list(scene.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
for group in list(scene.collection.children):
    bpy.data.collections.remove(group)

mat = bpy.data.materials.new("Out of Lifeline")
mat.use_nodes = True
nodes, links = mat.node_tree.nodes, mat.node_tree.links
shader = nodes.get("Principled BSDF")
for i, channel in enumerate(("Diffuse","ORM","Normal")):
    tex = nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(str(root / f"OL_{channel}.png"))
    tex.location = (-720, 300-i*350)
    if i:
        tex.image.colorspace_settings.name = "Non-Color"
    if i == 0:
        links.new(tex.outputs[0], shader.inputs["Base Color"])
    elif i == 1:
        sep = nodes.new("ShaderNodeSeparateColor")
        sep.location = (-330,-80)
        links.new(tex.outputs[0], sep.inputs[0])
        links.new(sep.outputs[1], shader.inputs["Roughness"])
        links.new(sep.outputs[2], shader.inputs["Metallic"])
    else:
        bump = nodes.new("ShaderNodeNormalMap")
        bump.location = (-330,-390)
        links.new(tex.outputs[0], bump.inputs["Color"])
        links.new(bump.outputs[0], shader.inputs["Normal"])

pieces = []
def piece(at, dims, tile, bevel=0, axis=(0,0,1), sides=0):
    if sides:
        bpy.ops.mesh.primitive_cylinder_add(vertices=sides, radius=.5, depth=1)
    else:
        bpy.ops.mesh.primitive_cube_add(size=1)
    obj = bpy.context.object
    me = obj.data
    uv = me.uv_layers.active.data
    for f in me.polygons:
        index = rng.choice(tile) if isinstance(tile,range) else tile
        # Face-local edge masks stay on the physical edges, even after beveling.
        axes = sorted(range(3), key=lambda a: abs(f.normal[a]))[:2]
        axes.sort(key=lambda a: -dims[a])
        flip = rng.choice((-1,1))
        for j in f.loop_indices:
            v = me.vertices[me.loops[j].vertex_index].co
            u,w = v[axes[0]]*flip, v[axes[1]]
            if sides and abs(f.normal.z)<.9:
                u *= .92
                if sides >= 12:
                    f.use_smooth = True
                    # Unwrap the whole barrel continuously instead of stretching a tile per facet.
                    from math import atan2
                    w = atan2(v.y,v.x)/(2*pi)
                    if w < -.49 and f.normal.y > 0:
                        w += 1
                    u = v.z
            uv[j].uv = ((index%2+.5+.984*u)/2, 1-(index//2+.5+.984*w)/2)
    obj.scale = dims
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if bevel:
        mod = obj.modifiers.new("Machined edges","BEVEL")
        mod.width = bevel
        mod.segments = 1
        bpy.ops.object.modifier_apply(modifier=mod.name)
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = Vector(axis).to_track_quat('Z','Y')
    obj.location = at
    pieces.append(obj)

def rod(a,b,d,t=12,s=12):
    delta = Vector(b)-Vector(a)
    piece((Vector(a)+Vector(b))*.5, (d,d,delta.length),t,0,delta,s)

def finish(name):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in pieces:
        ob.select_set(True)
    ob = bpy.context.view_layer.objects.active = pieces[0]
    bpy.ops.object.join()
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    ob.name = ob.data.name = "OL_"+name
    ob.data.materials.append(mat)
    col = bpy.data.collections.new(ob.name)
    scene.collection.children.link(col)
    for c in list(ob.users_collection):
        c.objects.unlink(ob)
    col.objects.link(ob)
    pieces.clear()

# KSA +Y along the rail, -Z out from the mounting surface.
def cheek(x, tile):
    profile = [(-.012,-.065),(-.112,-.027),(-.125,-.015),(-.125,.015),(-.112,.027),(-.012,.065)]
    vs = [(x+w,y,z) for w in (-.012,.012) for y,z in profile]
    faces = [[*range(6)], list(reversed(range(6,12)))]
    for i in range(6):
        j=(i+1)%6
        faces.append([i,i+6,j+6,j])
    mesh = bpy.data.meshes.new("Gusset")
    mesh.from_pydata(vs,[],faces)
    mesh.update()
    uv = mesh.uv_layers.new()
    for f in mesh.polygons:
        for j in f.loop_indices:
            p = mesh.vertices[mesh.loops[j].vertex_index].co
            if f.index < 2:
                u,v = (-p.y-.012)/.113, p.z/(.13-.08*(-p.y-.012)/.113)+.5
            else:
                u,v = (p.x-x)/.024+.5, float(j in f.loop_indices[2:])
            uv.data[j].uv = ((tile+.012+.976*u)/2,1-(.012+.976*v)/2)
    ob = bpy.data.objects.new("Gusset",mesh)
    scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    mod=ob.modifiers.new("Rolled edges","BEVEL")
    mod.width,mod.segments=.003,1
    bpy.ops.object.modifier_apply(modifier=mod.name)
    pieces.append(ob)

import json
parts=[]
for mm in (250,500,1000,2000):
    length=mm*.001
    half=length/2
    rod((-half,-.092,0),(half,-.092,0),.034,2,16)
    for sign in (-1,1):
        x=(half-.033)*sign
        piece((x,-.008,0),(.058,.016,.164),int(sign>0),.004)
        cheek(x,int(sign<0))
        for side in (-1,1):
            a=x+side*.015
            rod((a-.004,-.092,0),(a+.004,-.092,0),.046,2,12)
            z=side*.069
            rod((x,-.016,z),(x,-.024,z),.018,2,6)
    name=f"Anchor{mm}"
    finish(name)
    parts.append(dict(id=name,label=f"{length:g} m",collection="OL_"+name,source="Library.blend"))
(root/'showcase.json').write_text(json.dumps(dict(title='Out of Lifeline   /   Tether Anchor',size=[580,300],
    samples=10,views=['oblique','face'],view_directions={'oblique':[1.8,-1.2,.85],'face':[0,-1,.18]},profiles=['ksa'],parts=parts),indent=2))
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(root / "Library.blend"), compress=True,relative_remap=True)
