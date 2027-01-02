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
    if len(pieces)>1:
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
import sys
sys.path.insert(0,str(root.parents[2]/"tools/modeling"))
import oops_placard as badge

# Rounded profiles are surfaces of revolution. The coil uses only the exposed
# ridges, with a continuous cloth UV across each group of adjacent turns.
def surface(name, grid, tile, repeats=1):
    rows,cols=len(grid),len(grid[0])
    mesh=bpy.data.meshes.new(name)
    faces=[]
    for i in range(rows-1):
        for j in range(cols):
            a=i*cols+j
            b=i*cols+(j+1)%cols
            faces.append((a,b,b+cols,a+cols))
    mesh.from_pydata([v for row in grid for v in row],[],faces)
    mesh.update()
    uv=mesh.uv_layers.new()
    for f in mesh.polygons:
        i,j=divmod(f.index,cols)
        f.use_smooth=True
        step=(rows-1)//repeats
        for k,(u,v) in zip(f.loop_indices,((0,0),(1,0),(1,1),(0,1))):
            uv.data[k].uv=((tile%2+.03125+.9375*(j+u)/cols)/2,
                           (.03125+.9375*(i%step+v)/step)/2)
    ob=bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(ob)
    pieces.append(ob)

# One removable plate. Model the four bolt heads in the same draw.
badge.ATLAS_SIZE=256
badge.create_textures(root,"OL_Badge")
plate=badge.build_placard("OL_Placard",root,"OL_Badge","OL identification").objects[0]
for x,y,z in badge.BOLT_CENTRES:
    rod((x,y,z),(x,y,z+.0013),.0032,2,6)
    for loop in pieces[-1].data.uv_layers.active.data:
        loop.uv=(.1+loop.uv.x*.2,.02+loop.uv.y*.16)
bpy.ops.object.select_all(action='DESELECT')
bpy.context.view_layer.objects.active=plate
for ob in pieces+[plate]:
    ob.select_set(True)
bpy.ops.object.join()
pieces.clear()
# Nameplate on the outboard (+X) cheek, text up toward the axle.
for v in plate.data.vertices:
    x,y,z=v.co
    v.co=(z,y,-x)
plate.data.update()

parts=[]
def review(name,label,instances):
    col=bpy.data.collections.new("Review_"+name)
    scene.collection.children.link(col)
    for mesh,at in [(name,(0,0,0)),*instances]:
        copy=bpy.data.objects["OL_"+mesh].copy()
        copy.location=at
        col.objects.link(copy)
    parts.append(dict(id=name,label=label,collection=col.name,source="Library.blend"))

# The bar, both supports and the plate remain separate instanced subparts.
piece((0,-.008,0),(.058,.016,.164),0,.004)
cheek(0,1)
for side in (-1,1):
    a=side*.015
    rod((a-.004,-.092,0),(a+.004,-.092,0),.046,2,12)
    z=side*.069
    rod((0,-.016,z),(0,-.024,z),.018,2,6)
finish("Bracket")
for mm in (250,500,1000,2000):
    half=mm*.0005
    rod((-half,-.092,0),(half,-.092,0),.034,2,16)
    name=f"Anchor{mm}"
    finish(name)
    x=half-.033
    review(name,f"Tether Anchor  /  {mm} mm",[("Bracket",(-x,0,0)),("Bracket",(x,0,0)),
        ("Placard",(x+.012,-.041,0))])

# 384 mm winch. One axle, recessed hubs and two pressed steel cheeks.
piece((0,-.009,0),(.384,.018,.222),0,.005)
rod((-.196,-.128,0),(.196,-.128,0),.048,2,16)
for sign in (-1,1):
    x=sign*.153
    cheek(x,1)
    for v in pieces[-1].data.vertices:
        v.co.y*=.128/.092
        v.co.z*=1.45
    for side in (-1,1):
        rod((x,-.018,side*.093),(x,-.026,side*.093),.02,2,6)
    rod((x,-.128,0),(sign*.179,-.128,0),.069,2,16)
    rod((sign*.122,-.128,0),(sign*.132,-.128,0),.19,2,20)
    rod((sign*.132,-.128,0),(sign*.145,-.128,0),.078,2,12)
coil=[]
for i in range(41):
    r=(.076,.083,.087,.083)[i%4]
    coil.append([(-.122+i*.0061,-.128+r*cos(j*pi/8),r*sin(j*pi/8)) for j in range(16)])
surface("Sleeve",coil,3,2)
finish("Spool")
review("Spool","Tether Spool",[("Placard",(.165,-.058,0))])

# Keep the face, bolts and eye on the same datum. The pack moves with
# the kitten's chest, so let the solid red plate extend 46.2 mm into it
# after scaling. Leave the ring's physics offset independent of depth.
piece((0,.026,0),(.154,.080,.154),1,.004)
for x in (-.059,.059):
    for z in (-.059,.059):
        rod((x,-.014,z),(x,-.021,z),.017,2,6)
    rod((x*.88,-.014,0),(x*.88,-.024,0),.031,2,10)
ring=[]
for i in range(15):
    a=pi*i/14
    ring.append([((.052+.009*cos(j*pi/4))*cos(a),-.020-(.052+.009*cos(j*pi/4))*sin(a),
                  .009*sin(j*pi/4)) for j in range(8)])
surface("Eye",ring,2)
finish("Harness")
for vertex in bpy.data.objects["OL_Harness"].data.vertices:
    vertex.co *= .70
review("Harness","EVA  /  Fixed eye",[])
(root/'showcase.json').write_text(json.dumps(dict(title='Out of Lifeline   /   Tethers',size=[580,300],
    samples=10,views=['oblique','face'],view_directions={'oblique':[1.8,-1.2,.85],'face':[.3,-1,.18]},profiles=['ksa'],parts=parts),indent=2))
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(root / "Library.blend"), compress=True,relative_remap=True)
