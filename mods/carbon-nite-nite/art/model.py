"""Author the chamber, its articulated meshes and linked assembly studies."""
import bpy
import sys
import numpy as np
from math import pi, radians
from mathutils import Vector, Matrix
from pathlib import Path
from random import Random

art = Path(__file__).resolve().parent
sys.path.insert(0, str(art))
from liner import liner_uv
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
scene = bpy.context.scene
rng = Random(125)
mat = bpy.data.materials.new('CNN • satin steel')
mat.use_nodes = True
nodes, links = mat.node_tree.nodes, mat.node_tree.links
shader = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
for i, channel in enumerate(('Diffuse','Normal','ORM','Emissive')):
    tex = nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(str(art/f'CNN_{channel}.png'))
    tex.location = (-800,450-i*350)
    if channel in ('Normal','ORM'):
        tex.image.colorspace_settings.name = 'Non-Color'
    if channel=='Normal':
        bump = nodes.new('ShaderNodeNormalMap')
        bump.location = (-320,20)
        links.new(tex.outputs[0],bump.inputs['Color'])
        links.new(bump.outputs[0],shader.inputs['Normal'])
    elif channel=='ORM':
        sep = nodes.new('ShaderNodeSeparateColor')
        sep.location = (-320,-280)
        links.new(tex.outputs[0],sep.inputs[0])
        links.new(sep.outputs[1],shader.inputs['Roughness'])
        links.new(sep.outputs[2],shader.inputs['Metallic'])
    else:
        links.new(tex.outputs[0],shader.inputs['Base Color' if i==0 else 'Emission Color'])
shader.inputs['Emission Strength'].default_value = 1.2
glass = mat.copy()
glass.name = 'CNN Window'
next(n for n in glass.node_tree.nodes if n.type=='BSDF_PRINCIPLED').inputs['Alpha'].default_value = .13
pieces = []
metal_rng = Random(2809)


def uv(tile,u,v):
    if 7 <= tile <= 9:
        # Only the first 48 columns of each indicator strip stay unpainted.
        return ((524+24*u)/2048,1-(1548+(tile-7)*128+104*v)/2048)
    if tile>=7:
        v = (tile-7+.05+v*.9)/4
        tile = 7
    return ((tile%2+.008+.984*u)/4,1-(tile//2+.008+.984*v)/4)


def mesh(verts,faces,coords,smooth=False):
    me = bpy.data.meshes.new('Casting')
    me.from_pydata(verts,[],faces)
    me.update()
    obj = bpy.data.objects.new('Piece',me)
    scene.collection.objects.link(obj)
    layer = me.uv_layers.new().data
    for face in me.polygons:
        face.use_smooth = smooth
        for i,j in enumerate(face.loop_indices):
            layer[j].uv = coords[me.loops[j].vertex_index] if smooth else coords[face.index][i]
    pieces.append(obj)


def metal_patch(tile, width, height):
    # Preserve physical aspect ratio on every panel and chamfer instead of
    # stretching a full square island onto even the narrowest metal strip.
    span = max(width, height, .54)
    w,h = .99*width/span, .99*height/span
    u0,v0 = metal_rng.random()*(1-w), metal_rng.random()*(1-h)
    if metal_rng.randrange(2):
        u0,w = u0+w,-w
    if metal_rng.randrange(2):
        v0,h = v0+h,-h
    return lambda u,v: uv(tile, u0+w*u, v0+h*v)


def box(pos,size,tile,bevel=0,axis=(0,0,1),sides=0,slat=False):
    if sides:
        bpy.ops.mesh.primitive_cylinder_add(vertices=sides,radius=.5,depth=1)
    else:
        bpy.ops.mesh.primitive_cube_add(size=1)
    ob = bpy.context.object
    me = ob.data
    for p in me.polygons:
        axes = sorted(range(3),key=lambda a:abs(p.normal[a]))[:2]
        axes.sort(key=lambda a:-size[a])
        flip = rng.choice([-1,1])
        patch = metal_patch(tile,size[axes[0]],size[axes[1]]) if tile in (1,2,3) and not sides else None
        for j in p.loop_indices:
            c = me.vertices[me.loops[j].vertex_index].co
            if slat and abs(p.normal.y) > .99:
                tex = uv(tile,.5+c.x*size[0]/1.48,.5-(pos[2]+c.z*size[2])/1.48)
            elif patch:
                tex = patch(.5+c[axes[0]],.5-c[axes[1]])
            else:
                tex = uv(tile,.5+c[axes[0]]*flip,.5-c[axes[1]])
            me.uv_layers.active.data[j].uv = tex
    ob.scale = size
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if bevel:
        m = ob.modifiers.new('Break edge','BEVEL')
        m.width = bevel
        m.segments = 1
        bpy.ops.object.modifier_apply(modifier=m.name)
    ob.rotation_mode = 'QUATERNION'
    ob.rotation_quaternion = Vector(axis).to_track_quat('Z','Y')
    ob.location = pos
    if slat:
        # Project the finished front and chamfers in the same frame as the
        # approved Blender material. The box's local X and Y are reversed.
        me = ob.data
        for p in me.polygons:
            if (ob.rotation_quaternion @ p.normal).y < -.65:
                for j in p.loop_indices:
                    co = ob.rotation_quaternion @ me.vertices[me.loops[j].vertex_index].co + ob.location
                    me.uv_layers.active.data[j].uv = liner_uv(co.x, co.z)
    pieces.append(ob)


def rod(a,b,d,t,s=8):
    v = Vector(b)-Vector(a)
    box((Vector(a)+Vector(b))*.5,(d,d,v.length),t,0,v,s)


def ring(w,h,c,y):
    return [(x,y,z) for x,z in [(-w+c,-h),(w-c,-h),(w,-h+c),(w,h-c),
                                  (w-c,h),(-w+c,h),(-w,h-c),(-w,-h+c)]]


def rim(profiles):
    for a,b in zip(profiles,profiles[1:]):
        pts = ring(*a[:4])+ring(*b[:4])
        faces = [(i,(i+1)%8,8+(i+1)%8,8+i) for i in range(8)]
        coords = []
        for p,q,r,s in faces:
            if a[4] in (1,2,3):
                width = (Vector(pts[q])-Vector(pts[p])).length
                depth = (Vector(pts[s])-Vector(pts[p])).length
                patch = metal_patch(a[4],width,depth)
            else:
                patch = lambda u,v: uv(a[4],u,v)
            coords.append([patch(u,v) for u,v in ((0,0),(1,0),(1,1),(0,1))])
        mesh(pts,faces,coords)


def face(x,y,z,w,h,tile):
    mesh([(x+u*w,y,z+v*h) for u,v in ((-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5))],
         [(0,1,2,3)],[[uv(tile,u,v) for u,v in ((0,1),(1,1),(1,0),(0,0))]])


def finish(name,material=mat):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in pieces:
        ob.select_set(True)
    ob = bpy.context.view_layer.objects.active = pieces[0]
    if len(pieces)>1:
        bpy.ops.object.join()
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    ob.name = ob.data.name = 'CNN_'+name
    ob.data.materials.append(material)
    col = bpy.data.collections.new(ob.name)
    scene.collection.children.link(col)
    for old in list(ob.users_collection):
        old.objects.unlink(ob)
    col.objects.link(ob)
    pieces.clear()
    print(name,sum(len(p.vertices)-2 for p in ob.data.polygons))


# Back mounting plane at Y=0. Tapered shoulder slopes into the window seal.
box((0,-.067,0),(1.19,.134,1.816),1,.045)
box((0,-.144,0),(.92,.046,1.45),3,.018)
for z in range(-5,6):
    box((0,-.173,z*.119),(.81,.027,.106),2,.012,slat=True)
# Overlap the flat section of the rear bevel so orbital daylight cannot leak through.
rim([(.589,.901,.12,-.074,1),(.622,.949,.153,-.121,1),(.622,.949,.153,-.734,2),
     (.615,.913,.13,-.769,1),(.536,.814,.107,-.958,3),(.499,.778,.096,-.958,2),
     (.499,.778,.096,-.129,2)])
for s in (-1,1):
    # Folded red bands and side-mounted coolant circuits.
    z = s*.823
    box((0,-.418,z),(1.29,.697,.125),0,.018)
    # The continuous shell reaches the stack planes. No cover plates under
    # the pipe runs, over the caps or on the inside of the retaining straps.
    for y,t in [(-.321,4),(-.49,3)]:
        rod((s*.673,y,-.618),(s*.673,y,.618),.056,t,10)
        for k in (-1,1):
            rod((s*.673,y,k*.61),(s*.585,y,k*.697),.058,t,10)
            rod((s*.673,y,k*.516),(s*.673,y,k*.602),.078,1,6)
            rod((s*.673,y,k*.478),(s*.673,y,k*.511),.067,0)
    for k in (-1,1):
        box((s*.666,-.406,k*.32),(.093,.312,.061),0,.009)
        # Hinge knuckles (left) and latches (right).
        rod((s*.53,-.977,k*.54-.073),(s*.53,-.977,k*.54+.073),.061,2)
        box((s*.553,-.914,k*.54),(.062,.096,.105),0,.011)
        for yy in (-.172,-.666):
            rod((s*.645,yy,k*.824),(s*.659,yy,k*.824),.048,2,6)
    box((0,-.893,s*.873),(.79,.17,.125),0,.015)
    for x in (-.352,.352):
        rod((x,-.969,s*.873),(x,-.987,s*.873),.042,2,6)

    box((s*.47,-.608,0),(.032,.071,1.399),3,.012)
# A four-bolt 25 cm equipment plate beside the status lens.
box((-.115,-.981,-.873),(.268,.018,.101),2,.006)
face(-.115,-.991,-.873,.25,.09,6)
for a in (-1,1):
    for b in (-1,1):
        x,z = -.115+a*.11325,-.873+b*.03325
        rod((x,-.992,z),(x,-.997,z),.009,4,6)
box((.147,-.981,-.873),(.191,.027,.088),3,.012)
# Recessed display between the upper fasteners. The light face is instanced in flight.
box((0,-.986,.873),(.636,.022,.11),2,.006)
box((0,-.994,.873),(.607,.009,.087),3,.003)
finish('Hull')
face(0,0,0,.0074,.0074,9)
finish('Dot')
for name,tile in [('Vacant',7),('Occupied',8)]:
    box((.147,-.999,-.873),(.138,.019,.045),tile,.007)
    finish(name)
for s in (-1,1):
    box((s*.465,-.649,0),(.025,.022,1.344),9,.006)
    box((0,-.641,s*.739),(.755,.021,.017),9)
finish('Lights')
rim([(.534,.812,.106,-.959,2),(.533,.809,.105,-.987,4),(.52,.796,.103,-1.002,1),
     (.497,.773,.093,-1.002,3),(.482,.758,.091,-.986,2),(.482,.758,.091,-.96,1),
     (.534,.812,.106,-.959,2)])
box((.51,-1.019,0),(.028,.045,.26),0,.006)
finish('Door')
pane = ring(.493,.769,.091,-.979)
mesh(pane,[tuple(range(8))],[[uv(10,x+.5,.5-z/1.55) for x,y,z in pane]])
finish('Pane',glass)

# Growing bands are anchored to the four edges of the closed window.
for i,(name,sign) in enumerate((('West',-1),('East',1),('South',-1),('North',1))):
    length = .748 if i<2 else .47
    verts,faces,coords = [],[],[]
    count = 166 if i<2 else 106
    for j in range(count+1):
        f = j/count
        d = length*(2*f-1)
        width = .028+.046*rng.random()**3+.112*abs(2*f-1)**5+.023*(.5+.5*np.sin(f*41))
        for k in range(2):
            x,z = (sign*(.487-k*width),d) if i<2 else (d,sign*(.764-k*width))
            verts.append((x,-.974+i*.0006,z))
        if j:
            q = j*2
            ids = (q-2,q-1,q+1,q)
            tex = [uv(5,t,b) for t,b in ((f-1/count,0),(f-1/count,1),(f,1),(f,0))]
            reverse = (sign>0)==(i<2)
            faces.append(ids[::-1] if reverse else ids)
            coords.append(tex[::-1] if reverse else tex)
    mesh(verts,faces,coords)
    finish(name)
    # Retain the original boundary points and UVs at both ends. At the
    # switching distance each interval is roughly two screen pixels.
    steps = 24 if i < 2 else 16
    ids = [round(q*count/steps) for q in range(steps+1)]
    distant = [verts[j*2+k] for j in ids for k in (0,1)]
    faces,coords = [],[]
    for q,(a,b) in enumerate(zip(ids,ids[1:])):
        n = q*2
        order = (n,n+1,n+3,n+2)
        tex = [uv(5,t/count,v) for t,v in ((a,0),(a,1),(b,1),(b,0))]
        faces.append(order[::-1] if reverse else order)
        coords.append(tex[::-1] if reverse else tex)
    mesh(distant,faces,coords)
    finish(name+'Far')
# Origin at the sheet's centre. Local depth is negative toward the window.
face(0,0,0,.94,1.50,4)
finish('Film')
rod((-.464,0,0),(.464,0,0),.047,4,12)
finish('Roll')
poses = mat.copy()
poses.name = 'CNN • foil variants'
for node in poses.node_tree.nodes:
    if node.type == 'TEX_IMAGE':
        space = node.image.colorspace_settings.name
        node.image = bpy.data.images.load(str(art/node.image.name.replace('CNN_', 'CNN_Poses_')))
        node.image.colorspace_settings.name = space

for tile,name in enumerate(('Imprint','Reach','Brace','Catnap','Flip'),start=-1):
    r = np.loadtxt(art/('relief.txt' if tile<0 else f'relief_{name}.txt'))
    h,w = r.shape
    verts,faces,coords = [],[],[]
    for j in range(h):
        for i in range(w):
            u,v = i/(w-1),j/(h-1)
            verts.append(((u-.5)*.94,-r[j,i],(.5-v)*1.50))
            if tile < 0:
                coords.append((.503+.494*u,.997-.994*v))
            else:
                coords.append(((tile%2+.006+.988*u)/2,1-(tile//2+.003+.994*v)/2))
            k = j*w+i
            if i*j:
                faces.append((k-1,k,k-w,k-w-1))
    mesh(verts,faces,coords,True)
    finish(name,mat if tile<0 else poses)

    # Bake the fine grid's surface directions into the coarse vertex normals.
    # The shared atlas still supplies the high-frequency residual. Both grids
    # cover the identical UV footprint, including the outer seam.
    fine = bpy.data.objects['CNN_'+name].data
    keep = [j*w+i for j in range(0,h,2) for i in range(0,w,2)]
    stride = (w+1)//2
    quads = [(k-1,k,k-stride,k-stride-1) for k in range(stride,len(keep)) if k%stride]
    mesh([verts[k] for k in keep],quads,[coords[k] for k in keep],True)
    far = pieces[0].data
    far.normals_split_custom_set_from_vertices([tuple(fine.vertices[k].normal) for k in keep])
    finish(name+'Far',mat if tile<0 else poses)

for state in ('Vacant','Open','Frozen'):
    group = bpy.data.collections.new(state)
    scene.collection.children.link(group)
    parts = ['Hull','Door','Pane','Vacant' if state=='Vacant' else 'Occupied']
    if state!='Vacant':
        parts.append('Lights')
    if state=='Frozen':
        parts.extend(['Imprint','North','South','East','West'])
    for name in parts:
        obj = bpy.data.objects['CNN_'+name].copy()
        group.objects.link(obj)
        if name=='Imprint':
            obj.location.y = -.567  # Animation.cs SealedZ
        if state=='Open' and name in ('Pane','Door'):
            p = Vector((-.53,-.977,0))
            obj.matrix_world = Matrix.Translation(p) @ Matrix.Rotation(radians(-155),4,'Z') @ Matrix.Translation(-p)
for col in scene.collection.children:
    col.hide_viewport = col.name.startswith('CNN_')
    col.hide_render = col.hide_viewport
for col in bpy.context.view_layer.layer_collection.children:
    if col.name in ('Open','Vacant'):
        col.hide_viewport = True
bpy.ops.wm.save_as_mainfile(filepath=str(art/'Library.blend'),compress=True,relative_remap=True)
