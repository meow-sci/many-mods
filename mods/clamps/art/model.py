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

mat = bpy.data.materials.new("HD • Foundry")
mat.use_nodes = True
nodes, links = mat.node_tree.nodes, mat.node_tree.links
shader = nodes.get("Principled BSDF")
for i, channel in enumerate(("Diffuse","ORM","Normal")):
    tex = nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(str(root / f"HD_{channel}.png"))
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
                u *= .66
            uv[j].uv = ((index%4+.5+.984*u)/4, 1-(index//4+.5+.984*w)/4)
    obj.scale = dims
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if bevel:
        mod = obj.modifiers.new("Machined edges","BEVEL")
        mod.width = bevel
        mod.segments = 2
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
    ob.name = ob.data.name = "HD_"+name
    ob.data.materials.append(mat)
    col = bpy.data.collections.new(ob.name)
    scene.collection.children.link(col)
    for c in list(ob.users_collection):
        c.objects.unlink(ob)
    col.objects.link(ob)
    pieces.clear()

red, shoe, zinc = range(4), range(4,8), range(8,12)
# Vessel shoe, clamp forks, hydraulic cylinders and a flexible return line.
piece((0,-.055,0),(.56,.14,.72),red,.052)
piece((0,-.145,0),(.44,.075,.55),15,.025)
for side in (-1,1):
    x = side*.173
    for z in (-.28,.28):
        rod((x,-.11,z),(x,-.15,z),.069,11,6)
    piece((x,-.245,.012),(.127,.275,.426),red,.027)
    rod((side*.239,-.277,.064),(side*.266,-.277,.064),.137,9,16)
    rod((side*.266,-.277,.064),(side*.28,-.277,.064),.087,12,6)
    rod((x,-.31,.06),(x,-.792,.06),.087)
    for y in (-.38,-.702):
        rod((x,y,.06),(x,y-.065,.06),.128,10)
    rod((x,-.755,.06),(x,-1.042,.06),.146,9,16)
    rod((x,-.762,.06),(x,-.788,.06),.154,12)
for i in range(12):
    def point(k):
        return (0,-.16-.86*k/12,-.13-.224*sin(pi*k/12))
    rod(point(i),point(i+1),.057,13,10)
    if i in (0,11):
        rod(point(i),point(i+1),.079,11,6)
piece((0,-1.05,0),(.62,.145,.54),red,.033)
piece((0,-1.05,.278),(.46,.102,.018),14,.003)
finish("Head")

# One 1.25 m bay. Offset the diagonals onto opposite sides of each web.
for a in (-1,1):
    for b in (-1,1):
        x,y = .37*a,.37*b
        piece((x,y,.625),(.082,.082,1.25),zinc)
        piece((x,y,.056),(.108,.108,.112),10)
        if b < 0: continue
        for h in (.045,1.222):
            piece((x,0,h),(.065,.74,.055),9)
        for d in (-1,1):
            rod((x+.021*d,-.36*d,.07),(x+.021*d,.36*d,1.2),.049,zinc,4)
    for h in (.045,1.222):
        piece((0,.37*a,h),(.74,.065,.055),9)
    for d in (-1,1):
        rod((-.36*d,.37*a+.021*d,.07),(.36*d,.37*a+.021*d,1.2),.049,zinc,4)
finish("Bay")

piece((0,0,0),(.888,.888,.738),red,.062)
for z in (-.36,.36):
    piece((0,0,z),(.917,.917,.069),10,.014)
piece((0,0,.423),(.826,.826,.085),red,.022)
piece((0,0,.47),(.522,.522,.019),11,.005)
for a in (-1,1):
    for b in (-1,1):
        rod((a*.339,b*.339,.457),(a*.339,b*.339,.496),.065,12,6)
    piece((.444*a,0,0),(.021,.59,.443),15,.01)
    for z in range(-2,3):
        piece((.466*a,0,z*.076),(.044,.55,.031),9,.006)
    piece((0,.445*a,-.204),(.743,.018,.12),14,.004)
finish("Elbow")

# Laminated footing, diagonal load spreaders, anchor rods, washers and hex nuts.
piece((0,0,.054),(1.62,1.62,.108),shoe,.025)
piece((0,0,.133),(1.427,1.427,.056),15,.012)
piece((0,0,.194),(1.38,1.38,.084),shoe,.015)
piece((0,0,.29),(.936,.936,.125),shoe,.019)
piece((0,0,.376),(.91,.91,.048),9,.011)
for a in (-1,1):
    for b in (-1,1):
        x,y = a*.584,b*.584
        rod((x,y,.225),(x,y,.26),.164,10)
        rod((x,y,.26),(x,y,.34),.124,11,6)
        rod((x,y,.34),(x,y,.366),.066,12)
        for flip in (False,True):
            start, end = (.632*a,.26*b,.209),(.417*a,.26*b,.366)
            if flip:
                start,end = [(q,p,z) for p,q,z in (start,end)]
            rod(start,end,.103,shoe,4)
finish("Foot")
bpy.ops.wm.save_as_mainfile(filepath=str(root / "Library.blend"), compress=True,relative_remap=True)
