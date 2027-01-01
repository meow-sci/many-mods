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
# Leave the bolt heads on the flat red land between the insert and the bevel.
piece((0,-.145,0),(.44,.075,.47),15,.025)
for side in (-1,1):
    x = side*.173
    for z in (-.272,.272):
        rod((x,-.11,z),(x,-.15,z),.052,11,6)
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

# The deck is fixed. Blender -Y is outboard, +X is the hinge axis.
# The through-pin center at .63 m and the 45 degree stop match Tower.cs.
pivot = .63
piece((0,-.145,.055),(1.88,2.13,.11),shoe,.023)
piece((0,-.145,.128),(1.77,2.02,.047),15,.009)
piece((0,-.145,.182),(1.71,1.98,.069),shoe,.012)
for side in (-1,1):
    x = .548*side
    # A chamfered triangular cheek with a welded sole and heavy boss.
    piece((x,0,.238),(.255,1.46,.085),shoe,.016)
    piece((x,0,.625),(.124,1.48,.75),shoe)
    plate = pieces[-1]
    for v in plate.data.vertices:
        if v.co.z > 0:
            v.co.y *= .176
    # The front face follows the cheek profile. Its painted margins
    # run along the sloping edges as well as the flat ones.
    plate.data.update()
    bevel = plate.modifiers.new("Rolled edges","BEVEL")
    bevel.width = .021
    bevel.segments = 3
    bpy.ops.object.modifier_apply(modifier=bevel.name)
    for s in (-1,1):
        rod((x+.06*side,.46*s,.29),(x+.184*side,.46*s,.225),.067,shoe,4)
    def flange(a,b,d,t,n):
        rod((side*a,0,pivot),(side*b,0,pivot),d,t,n)
    flange(.466,.635,.492,red,32)
    flange(.634,.673,.394,9,32)
    flange(.672,.69,.331,15,32)
    flange(.688,.743,.274,12,32)
    flange(.741,.765,.164,10,8)
    for i in range(8):
        y,z = .207*cos(pi*i/4),pivot+.207*sin(pi*i/4)
        rod((side*.634,y,z),(side*.656,y,z),.04,12,6)
    for y in (-.975,-.43,.395,.736):
        x = side*.766
        rod((x,y,.208),(x,y,.247),.151,10,16)
        rod((x,y,.247),(x,y,.314),.113,11,6)
        rod((x,y,.314),(x,y,.345),.066,12,12)
rod((-.56,0,pivot),(.56,0,pivot),.264,10,32)
# Steel stop on a boxed pedestal. Its elastomer face touches the strike
# plate at 45 degrees, .46 m from the mast centerline.
unit = 2**-.5
def bumper(distance, thickness, width, length, tile):
    piece((0,-(.48+distance)*unit,pivot+(.48-distance)*unit),
          (width,length,thickness),tile,.012,(0,-unit,-unit))
piece((0,-.833,.256),(.84,.554,.088),shoe,.017)
for x in (-.305,.305):
    rod((x,-.99,.278),(x,-.863,.584),.143,shoe,4)
    rod((x,-.706,.277),(x,-.728,.448),.145,shoe,4)
bumper(.61,.1,.87,.434,red)
bumper(.543,.034,.8,.39,10)
bumper(.493,.066,.742,.334,15)
finish("Foot")

# Trunnion and impact shoe move with the truss. Local Z=0 is pin center.
rod((-.462,0,0),(.462,0,0),.425,red,32)
for a in (-1,1):
    rod((.383*a,0,0),(.421*a,0,0),.458,9,32)
    for b in (-1,1):
        rod((a*.34,0,0),(a*.34,b*.34,.317),.138,shoe,4)
piece((0,0,.294),(.89,.892,.119),red,.023)
piece((0,0,.367),(.856,.87,.044),10,.008)
piece((0,-.422,.48),(.803,.076,.357),11,.013)
for x in (-.32,.32):
    rod((x,-.35,.324),(x,-.387,.613),.083,9,4)
finish("Trunnion")
# Linked assembly studies for the review sheet. Only the five source
# collections are exported. Both studies use the game's actual pin and stop.
from mathutils import Matrix
for name, angle in [("Upright",0), ("Released",pi/4)]:
    preview = bpy.data.collections.new("HD_"+name)
    scene.collection.children.link(preview)
    for component, z in [("Foot",0),("Trunnion",0),("Bay",.37)]:
        obj = bpy.data.objects["HD_"+component].copy()
        preview.objects.link(obj)
        if component != "Foot":
            obj.matrix_world = (Matrix.Translation((0,0,pivot)) @ Matrix.Rotation(angle,4,'X')
                                @ Matrix.Translation((0,0,z)))
bpy.ops.wm.save_as_mainfile(filepath=str(root / "Library.blend"), compress=True,relative_remap=True)
