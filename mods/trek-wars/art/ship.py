"""Trek Wars, USS Enterprise. Execute in a clean Blender 5.3 scene.
Longitudinal stations run aft in metres from the primary hull axis.
The saved library, assembled inspection copy and KSA sources share the same layout.
"""
import bpy, bmesh, json, random, sys
from mathutils import Vector as V, Matrix
from math import *
from pathlib import Path
ART=Path(__file__).resolve().parent
sys.path.insert(0,str(ART))
from foil import HARDWARE
TEX=ART/'textures'
fields=json.loads((TEX/'fields.json').read_text())
random.seed(1701)
prefix='TW1701_'
lib=bpy.data.scenes.new('Enterprise | Components')
if bpy.context.window: bpy.context.window.scene=lib
mat=bpy.data.materials.new('TW1701 • Enamel, copper and cabin lights')
mat.use_nodes=True
nt=mat.node_tree
p=next(n for n in nt.nodes if n.type=='BSDF_PRINCIPLED')
def tex(kind,y):
    t=nt.nodes.new('ShaderNodeTexImage');t.location=(-820,y)
    t.image=bpy.data.images.load(str(TEX/(prefix+kind+'.png')))
    if kind in ('ORM','Normal'):t.image.colorspace_settings.name='Non-Color'
    t.image.pack()
    return t
df=tex('Diffuse',410)
nt.nodes.active=df
nt.links.new(df.outputs[0],p.inputs['Base Color'])
split=nt.nodes.new('ShaderNodeSeparateColor');split.location=(-430,30)
nt.links.new(tex('ORM',65).outputs[0],split.inputs[0])
nt.links.new(split.outputs[1],p.inputs['Roughness'])
nt.links.new(split.outputs[2],p.inputs['Metallic'])
nt.links.new(tex('Emissive',-290).outputs[0],p.inputs['Emission Color'])
p.inputs['Emission Strength'].default_value=2.8
nmap=nt.nodes.new('ShaderNodeNormalMap');nmap.location=(-365,-465)
nmap.inputs['Strength'].default_value=.78
nt.links.new(tex('Normal',-660).outputs[0],nmap.inputs['Color'])
nt.links.new(nmap.outputs[0],p.inputs['Normal'])
nt.nodes.active=df
# The Beam preview reads the Principled texture inputs directly. The studio
# view also reveals the geometry behind the frosted lens and bulb sockets.
lens=mat.copy()
lens.name='TW1701 • Frosted collector'
tree=lens.node_tree
bs=next(k for k in tree.nodes if k.type=='BSDF_PRINCIPLED')
out=next(k for k in tree.nodes if k.type=='OUTPUT_MATERIAL')
bs.inputs['Emission Strength'].default_value=1.65
bs.inputs['Specular IOR Level'].default_value=.21
trans=tree.nodes.new('ShaderNodeBsdfRefraction');trans.location=(160,-420)
trans.inputs[0].default_value=(1,.91,.82,1)
trans.inputs['IOR'].default_value=1.085
trans.inputs['Roughness'].default_value=.44
mix=tree.nodes.new('ShaderNodeMixShader');mix.location=(430,50);out.location=(690,50)
mix.inputs[0].default_value=.19
tree.links.new(bs.outputs[0],mix.inputs[1])
tree.links.new(trans.outputs[0],mix.inputs[2])
tree.links.new(mix.outputs[0],out.inputs['Surface'])
emitter=mat.copy()
emitter.name='TW1701 • Collector lamps'
next(k for k in emitter.node_tree.nodes if k.type=='BSDF_PRINCIPLED').inputs['Emission Strength'].default_value=18
# The studio shader keeps physical transmission and a separate polished
# surface. The native-style pass reads the base, ORM and emission maps.
optic=mat.copy()
optic.name='TW1701 • Cast signal glass'
opt=next(n for n in optic.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
opt.inputs['IOR'].default_value=1.506
opt.inputs['Transmission Weight'].default_value=.74
opt.inputs['Coat Weight'].default_value=.36
opt.inputs['Coat Roughness'].default_value=.045
opt.inputs['Emission Strength'].default_value=.72
parts={};models={}
def part(key,title,origin,parent,seat,kg):
    global current
    current=key
    parts[key]=dict(title=title,origin=origin,parent=parent,seat=seat,mass=kg,models=[])
def begin(key,origin=None):
    global verts,faces,uvs,smooth,base,name,optical_faces,bulb_faces
    optical_faces=[];bulb_faces=[]
    verts=[];faces=[];uvs=[];smooth=[]
    name=prefix+key
    base=V(origin or parts[current]['origin'])
    parts[current]['models'].append((name,tuple(base-V(parts[current]['origin']))))
def face(indices,color,sm=False,uv=None):
    faces.append(indices);smooth.append(sm)
    if uv is None:
        i=fields.index(color)
        x=2621+(i%6)*255 if i<24 else 3391+(i-24)*255
        y=2971+(i//6)*300 if i<24 else 2621
        # Continuous oblique projection across contiguous hull patches.
        # The same vertex always samples the same atlas point in a field.
        pts=[V(verts[i])-base for i in indices]
        def coord(q,length):
            return 2*(1-abs(((q/length+.5)%2)-1))-1
        uv=[(x+101*coord(pt.x+.39*pt.y+.27*pt.z,11),
             y+118*coord(pt.z-.34*pt.y+.19*pt.x,12)) for pt in pts]
    uvs.extend([(x/4096,1-y/4096) for x,y in uv])
def finish(collision=False):
    col=bpy.data.collections.new(name);lib.collection.children.link(col)
    models[name]=dict(collision=collision,triangles=sum(len(f)-2 for f in faces))
    me=bpy.data.meshes.new(name);me.from_pydata([V(v)-base for v in verts],[],faces);me.update()
    assert not me.validate(),name
    ob=bpy.data.objects.new(name,me);col.objects.link(ob)
    ob['ksa_role']='render';ob['ksa_template']=prefix+'Visual_'+name[len(prefix):]
    ob['ksa_key']=name[len(prefix):];ob['ksa_part']=prefix+current
    col['ksa_model']=name
    me.materials.append(mat)
    if name==prefix+'Bussard':
        me.materials.append(lens);me.materials.append(emitter)
        for j in range(lens_end):me.polygons[j].material_index=1
        for i,j in lamp_faces:
            for pindex in range(i,j):me.polygons[pindex].material_index=2
        ob['lamp_count']=len(lamp_faces)
        ob['lighting']='Five perimeter lamps and one axial lamp below a frosted shell'
    if optical_faces:
        slot=len(me.materials)
        me.materials.append(optic)
        me.materials.append(emitter)
        for i in optical_faces:me.polygons[i].material_index=slot
        for i in bulb_faces:me.polygons[i].material_index=slot+1
    me.polygons.foreach_set('use_smooth',smooth)
    layer=me.uv_layers.new(name='Hull atlas')
    layer.data.foreach_set('uv',[f for pair in uvs for f in pair])
    me.update()
    if collision:
        # Low detail convex pick/collision proxy from sampled rings with extreme vertices retained.
        bm=bmesh.new()
        pts=[v.co.copy() for v in me.vertices]
        sample=set(range(0,len(pts),max(1,len(pts)//135)))
        for k in range(3):
            for s in [-1,1]:sample.add(max(range(len(pts)),key=lambda i:s*pts[i][k]))
        bv=[bm.verts.new(pts[i]) for i in sample]
        r=bmesh.ops.convex_hull(bm,input=bv,use_existing_faces=False)
        bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
        for suffix in ['_Collision','_VM']:
            mesh=bpy.data.meshes.new(name+suffix);bm.to_mesh(mesh)
            obj=bpy.data.objects.new(mesh.name,mesh);col.objects.link(obj)
            obj.hide_render=True;obj.hide_viewport=True;obj.display_type='WIRE'
            obj['ksa_role']='collision' if suffix=='_Collision' else 'picking'
        bm.free()
stock={'slate','dark','black','nickel','copper','bronze','brass','yellow','steel','blue','rust','grey','jade','rim','light','paint'}
def machined(c):
    # The wide bronze mounting collar belongs to the engineering hull.
    return (current=='Deflector' and c in HARDWARE) or (name==prefix+'Secondary' and c=='bronze')

def metal_uv(c,u,v):
    if machined(c):
        x,y=HARDWARE[c]
        return x+9+224*u,y+8+52*v
    i=fields.index(c)
    return 2509+(i%6)*255+224*u,2839+(i//6)*300+265*v
def turn(profile,color,axis='Z',center=(0,0,0),n=96,stretch=(1,1,1),mapping=None):
    # Samples are (axis coordinate, radius). Front/top to rear/bottom.
    rows=[];coords=[]
    lathed=not mapping and color in stock
    lengths=[0.]
    for first,last in zip(profile,profile[1:]):
        lengths.append(lengths[-1]+hypot(last[0]-first[0],last[1]-first[1]))
    for step,(h,r) in enumerate(profile):
        row=[];uv=[]
        for j in range(n+1):
            t=tau*j/n
            x,y,z=(r*sin(t),r*cos(t),h) if axis=='Z' else (-r*sin(t),h,r*cos(t))
            q=tuple(center[k]+v*stretch[k] for k,v in enumerate((x,y,z)))
            if j==n or (not r and j):row.append(row[0])
            else:row.append(len(verts));verts.append(q)
            if mapping=='enamel':
                # Use the actual saucer finish, keeping texel scale along the
                # curved wall by unrolling its meridian from the crown outward.
                reach=15.54*lengths[step] if r else 0
                uv.append((1024-reach*sin(t),1024+reach*cos(t)))
            elif mapping:uv.append(mapping(*q,j/n))
            elif lathed:
                # A strip follows each lathe revolution with no stretched polar projection.
                tiles=4 if n%4==0 and n>=48 else 2
                phase=1-abs(1-(tiles*j/n)%2)
                uv.append(metal_uv(color,.066+.868*phase,lengths[step]/lengths[-1]))
        rows.append(row);coords.append(uv)
    for k,(ra,rb) in enumerate(zip(rows,rows[1:])):
        for j in range(n):
            seq=[(k,j),(k,j+1),(k+1,j+1),(k+1,j)]
            if ra[j]==ra[j+1]:seq.pop(0)
            if rb[j]==rb[j+1]:seq.pop()
            ids=[rows[u][v] for u,v in seq]
            patch=[coords[u][v] for u,v in seq] if mapping or lathed else None
            # Project flat ends around the center of the circular machining marks.
            if machined(color) and axis=='Y' and len(seq)==3 and profile[k][0]==profile[k+1][0]:
                radius=max(profile[k][1],profile[k+1][1])
                x,y=HARDWARE[color]
                patch=[(x+121+100*(verts[jj][0]-center[0])/radius,
                        y+174-100*(verts[jj][2]-center[2])/radius) for jj in ids]
            face(ids,color,True,patch)
def drum(y1,y2,r,c,x=0,z=-34.5,b=.08,n=96):
    b=min(b,r*.32,(y1-y2)*.35)
    turn([(y1,0),(y1,r-b),(y1-b*.27,r-b*.27),(y1-b,r),(y2+b,r),(y2+b*.27,r-b*.27),(y2,r-b),(y2,0)],c,'Y',(x,0,z),n)
def ball(at,size,col,n=20):
    turn([(cos(pi*i/(n//2)),sin(pi*i/(n//2)) if 0<i<n//2 else 0) for i in range(n//2+1)],col,center=at,n=n,stretch=size)
def ring(at,R,r,c,axis='Z',n=96):
    turn([(r*cos(i*tau/10),R+r*sin(i*tau/10)) for i in range(11)],c,axis,at,n)
def block(at,dims,c,b=.0,rot=None,poly=None):
    bm=bmesh.new()
    if poly:
        vs=[bm.verts.new(v) for v in poly]
        m=len(vs)//2
        bm.faces.new(vs[:m]);bm.faces.new(vs[m:])
        for j in range(m):bm.faces.new([vs[j],vs[(j+1)%m],vs[(j+1)%m+m],vs[j+m]])
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    else:
        bmesh.ops.create_cube(bm,size=1)
        for v in bm.verts:v.co=V([q*w for q,w in zip(v.co,dims)])
    if dims:b=min(b,min(dims)*.4)
    if b:bmesh.ops.bevel(bm,geom=list(bm.edges),offset=b,segments=3,profile=.5,affect='EDGES',clamp_overlap=True)
    bm.verts.index_update()
    k=len(verts)
    for v in bm.verts:verts.append(V(at)+(rot@v.co if rot else v.co.copy()))
    bm.normal_update()
    for f in bm.faces:
        coords=None
        if dims and c in stock:
            # Rolled sheet grain runs parallel to the longest edge of each face.
            off=max(range(3),key=lambda q:abs(f.normal[q]))
            a0,a1=sorted([i for i in range(3) if i!=off],key=lambda q:-dims[q])
            coords=[metal_uv(c,.5+v.co[a0]/dims[a0],.5+v.co[a1]/dims[a1]) for v in f.verts]
        face([k+v.index for v in f.verts],c,False,coords)
    bm.free()
def R(a,axis='Z'):return Matrix.Rotation(a,3,axis)
def plate(x,width,outline,col,bev):
    block((0,0,0),None,col,bev,poly=[(x+s*width/2,-a,z) for s in [-1,1] for a,z in outline])
def radial(t,r,z,dim,c,bevel=.01,tilt=0):
    block((r*sin(t),r*cos(t),z),dim,c,bevel,R(-t)@R(tilt,'X'))
def window(t,r,z,w,h,c,tilt=0):
    for dr,pad,tone in [(0,.15,'steel'),(.055,0,c)]:
        radial(t,r+dr,z,(w+pad,.094,h+pad),tone,.028,tilt)
def collector_clamp():
    # Local +Z points out from the cylinder. A stepped casting straddles
    # the end of the shell and leaves a narrow ledge over the diffuser.
    def platelet(profile,tone,alloy=None):
        loops=[]
        for h,half,span,r,shift in profile:
            loop=[]
            for quadrant in range(4):
                for a in range(19):
                    phi=pi/2*(quadrant+a/18)
                    x=(half-r)*(1 if quadrant<2 else -1)+r*sin(phi)
                    y=(span-r)*(1 if quadrant in (0,3) else -1)+r*cos(phi)+shift
                    loop.append(len(verts));verts.append((x,y,h))
            loops.append(loop)
        def plane(ids):
            patch=None
            if alloy:
                patch=[(2048+verts[i][1]*314,alloy+verts[i][0]*314) for i in ids]
            face(ids,tone,False,patch)
        plane(loops[0][::-1])
        for j,(aa,bb) in enumerate(zip(loops,loops[1:])):
            for i in range(76):
                ids=[aa[i-1],aa[i],bb[i],bb[i-1]]
                # Map each straight wall along the grain.
                patch=[metal_uv(tone,.5+.56*verts[k][1]+.11*verts[k][0],.5+.94*(verts[k][2]-7.85)) for k in ids]
                face(ids,tone,False,patch)
        plane(loops[-1])
    platelet([(7.94,.413,.704,.114,.049),(7.93,.433,.724,.134,.049),
              (7.906,.443,.734,.144,.049),(7.615,.443,.734,.144,.049),
              (7.591,.429,.72,.13,.049),(7.565,.403,.694,.104,.049)],'nickel',1874)
    platelet([(7.972,.387,.641,.10,.043),(7.964,.399,.653,.112,.043),
              (7.932,.399,.653,.112,.043)],'black')
    platelet([(8.066,.361,.605,.083,.043),(8.062,.369,.613,.091,.043),
              (8.041,.390,.634,.112,.043),(8.032,.393,.637,.115,.043),
              (7.977,.393,.637,.115,.043),(7.968,.383,.627,.105,.043)],'steel',174)
    socket_screw(192)
def socket_screw(segments):
    # The washer bears on the lock plate. Its flat face, chamfer and cut
    # wall have different normals. Leave a dark seam at the foot.
    def lathe(profile,col):
        f=len(faces)
        turn(profile,col,n=segments)
        for idx in range(f,len(faces)):smooth[idx]=False
    lathe([(8.074,0),(8.074,.247),(8.061,.247),(8.061,0)],'dark')
    lathe([(8.116,0),(8.116,.227),(8.113,.234),(8.103,.243),(8.081,.243),(8.073,.233),(8.073,0)],'nickel')
    lathe([(8.124,0),(8.124,.17),(8.115,.17),(8.115,0)],'dark')
    # Broached hex, planar tool seat, concentric chamfers and machined shank.
    loops=[]
    for h,rad,hexagon in [(8.157,.083,1),(8.237,.083,1),(8.248,.095,1),
                          (8.248,.158,0),(8.245,.164,0),(8.23,.18,0),
                          (8.224,.182,0),(8.136,.182,0),(8.123,.17,0)]:
        line=[]
        for i in range(segments):
            t=tau*i/segments
            r=rad*cos(pi/6)/cos(t%(pi/3)-pi/6) if hexagon else rad
            line.append(len(verts));verts.append((r*sin(t+.14),r*cos(t+.14),h))
        loops.append(line)
    # A triangle fan avoids collinear tessellation on the six flat sides.
    center=len(verts)
    verts.append((0,0,8.157))
    for i in range(segments):
        face([center,loops[0][i],loops[0][i-1]],'black')
    for j,(aa,bb) in enumerate(zip(loops,loops[1:])):
        col=('dark','steel','nickel','nickel','steel','nickel','steel','dark')[j]
        for i in range(segments):
            ids=[aa[i-1],aa[i],bb[i],bb[i-1]]
            if j==2:
                uv=[(2048+verts[k][0]*690,1874+verts[k][1]*690) for k in ids]
            else:
                uv=[metal_uv(col,.1+.8*p/segments,.1+(verts[k][2]-8.12)*5.84) for p,k in zip((i,i+1,i+1,i),ids)]
            face(ids,col,False,uv)
    face(loops[-1],'dark')

def stud(x,y,z,r,phase):
    start=len(verts)
    socket_screw(24)
    transform=R(phase)
    for i in range(start,len(verts)):
        verts[i]=V((x,y,z))+transform@(V(verts[i])-V((0,0,8.066)))*(r/.247)

def fixture(at,scale,kind,normal=None):
    """Navigation lamp with a stepped carrier, fasteners and prism cover."""
    first=len(verts)
    seg=96 if scale>.6 else 64
    # Cut the shroud from the same sheet as the collector retainer. Project
    # in the lamp plane so the brush runs straight across the mounting face.
    turn([(.043,0),(.043,1.056),(.03,1.073),(-.09,1.073),(-.09,0)],'black',n=seg)
    turn([(.064,0),(.064,1.075),(.054,1.09),(.029,1.09),(.016,1.076),(.016,0)],'nickel',n=seg)
    start=len(faces)
    turn([(.115,0),(.115,.855),(.115,1.026),(.112,1.035),(.088,1.061),
          (.08,1.063),(.062,1.063),(.06,0)],'steel',n=seg,
         mapping=lambda x,y,z,u:(2048+y*141,174+x*141))
    for i in range(start,start+2*seg):smooth[i]=False
    ring((0,0,.115),.842,.011,'dark',n=seg)
    turn([(.19,0),(.19,.773),(.185,.784),(.145,.814),(.125,.817),(.112,.817),(.11,0)],'steel',n=seg)
    ring((0,0,.178),.781,.019,'nickel',n=seg)
    ring((0,0,.18),.737,.035,'black',n=seg)
    for k in range(8):
        t=tau*(k+.5)/8
        stud(.939*cos(t),.939*sin(t),.115,.066,t*1.37)
    turn([(.35,.59),(.345,.54),(.25,.41),(.208,.285),(.19,0)],'nickel',n=56)
    for r in [.33,.42,.51]:ring((0,0,.207+(r-.28)*.44),r,.023,'brass',n=24)
    j=len(faces)
    ball((0,0,.388),(.139,.139,.185),'hot',20)
    bulb_faces.extend(range(j,len(faces)))
    j=len(faces)
    cx,cy=[(3852,2515),(4006,2515),(4006,2711)][kind]
    contour=[(.259+.624*cos(pi*i/40),.723*sin(pi*i/40)) for i in range(21)]
    contour += [(.206,.723),(.182,.707),(.182,.651),(.258,.648)]
    contour += [(.263+.548*cos(pi*i/40),.648*sin(pi*i/40)) for i in reversed(range(20))]
    turn(contour,'glass',n=seg,mapping=lambda x,y,z,u:(cx+x*62/.723,cy-y*76/.723))
    optical_faces.extend(range(j,len(faces)))
    for z,r in [(.229,.724),(.267,.724),(.302,.721)]:
        j=len(faces)
        ring((0,0,z),r,.012,'green' if not kind else 'ruby' if kind==1 else 'glass',n=seg)
        optical_faces.extend(range(j,len(faces)))
    rotation=R(pi,'X') if kind==2 else Matrix.Identity(3)
    if normal is not None:rotation=V((0,0,1)).rotation_difference(V(normal).normalized()).to_matrix()
    for i in range(first,len(verts)):
        verts[i]=V(at)+rotation@V(verts[i])*scale

def bridge_light():
    # Fit the bezel to the slope of the forward B deck.
    first=len(verts)
    block((0,0,-.057),(2.48,2.27,.275),'slate',.107)
    start=len(faces)
    block((0,0,.07),(2.408,2.20,.128),'steel',.039)
    cursor=len(uvs)-sum(map(len,faces[start:]))
    for f in faces[start:]:
        for iv in f:
            x,y,z=verts[iv]
            uvs[cursor]=((2048+x*180)/4096,1-(174+y*134+z*30)/4096)
            cursor+=1
    block((0,0,.136),(2.13,1.908,.043),'dark',.016)
    block((0,0,.156),(1.988,1.788,.027),'bronze',.01)
    for k in range(12):
        x=(k-5.5)*.157
        block((x,0,.179),(.127,1.65,.046),'brass',.015)
        if k%2:
            j=len(faces)
            block((x,0,.199),(.039,1.52,.022),'dim',.006)
            bulb_faces.extend(range(j,len(faces)))
    j=len(faces)
    block((0,0,.25),(1.95,1.742,.082),'glass',.031)
    optical_faces.extend(range(j,len(faces)))
    cursor=len(uvs)-sum(map(len,faces[j:]))
    for f in faces[j:]:
        for iv in f:
            px,py,pz=verts[iv]
            uvs[cursor]=((3852+px*63.58)/4096,1-(2711+py*87.26)/4096)
            cursor+=1
    for s in (-1,1):
        block((s*1.015,0,.235),(.091,1.915,.194),'steel',.029)
        block((0,s*.914,.235),(1.957,.09,.194),'steel',.029)
        for t in (-1,1):
            stud(s*1.106,t*.984,.134,.066,s*t*.41)
    for i in range(first,len(verts)):
        verts[i]=V((0,9.653,13.933))+R(-.323,'X')@V(verts[i])

part('Engineering','Engineering hull',(0,-90,-34.5),None,None,41000000)
begin('Secondary')
hull=[(47,13.25),(49,14.3),(53,14.88),(59,15.17),(66,15.26),(73,15.19),(80,14.82),(88,14.13),(98,13.04),(110,11.78),(119,10.88),(120,10.79),(121,10.7),(123,10.53),(125,10.35),(128,10.14),(133,9.81),(136,9.61),(140.2,9.32)]
def radius(a,pr=hull):
    for (a0,r0),(a1,r1) in zip(pr,pr[1:]):
        if a<=a1:return r0+(a-a0)/(a1-a0)*(r1-r0)
    return pr[-1][1]
turn([(-47,0),(-47,13.08)]+[(-a,r) for a,r in hull]+[(-140.2,9.01),(-140.2,0)],'paint','Y',(0,0,-34.5),144,mapping=lambda x,y,z,u:(24+(-y-38)*22.8,2072+1230*u))
for a,r,l,c in [(40,10.9,1.8,'bronze'),(41.65,11.25,6.1,'paint'),(45,12.92,3.8,'light'),(47,13.62,2.3,'jade'),(49,14.37,.47,'grey'),(50.3,14.57,.25,'rim')]:
    drum(-a,-a-l,r,c)
def undercut(a,z):
    return (z+34.5)*(.92*sqrt(min(1,max(0,(a-119)/21)))) if z<-34.5 else 0
for v in range(len(verts)):
    x,y,z=verts[v]
    if -y>119:verts[v]=(x,y,z-undercut(-y,z))
for a in [53,66,80,110]:ring((0,-a,-34.5),radius(a),.047,'grey','Y')
for s in [-1,1]:
    for start,z,count,lit in [(64,8.6,1,0),(67,6.55,2,1),(70,4.58,5,1),(73,2.93,3,1),(79,-2.92,2,0),(66,-5.4,1,1),(72,-7.6,1,1),(55,-10,2,0),(93,3.5,1,0),(95,-2.1,2,0),(103,1.3,2,1),(105,-2.1,4,0),(105,-6,1,1),(127,5.3,2,1),(125,.1,2,1),(128,-2.4,1,0),(119,6.7,1,0)]:
        for j in range(count):
            a=start+j*2.55;r=radius(a)
            t=asin(z/r);v=V((s*cos(t),0,sin(t)))
            center=V((0,-a,-34.5))+v*r
            rot=R(-s*t,'Y')@R(-s*.07)
            for off,sz,col in [(.018,.12,'slate'),(.085,0,random.choice(['warm','warm','dim']) if lit else 'glass')]:
                if count==1:ball(center+v*off,(.31,.35,.35),col,10) if not sz else None
                else:block(center+v*off,(.112,1.19+sz,.54+sz),'steel' if sz else col,.027,rot)
    block((s*13.94,-49.05,-34.5),(2.15,9.05,4.91),'rim',.32)
    for i in range(13):block((s*15.037,-49.05,-36.52+i*.34),(.1,8.27,.17),'grey',.033)
for a in (60,89,118):
    block((0,-a,-34.5-radius(a)+.18),(3,4.8,.55),'steel',.2)
    for s in [-1,1]:ball((s*.78,-a,-34.5-radius(a)-.1),(.25,.25,.38),'dim',12)
finish(True)
begin('Shuttlebay',(0,-139,-34.5))
turn([(8.45*cos(pi*i/64),sin(pi*i/64) if i else 0) for i in range(33)]+[(-.3,.988),(-.3,0)],'grey',center=(0,-138,-34.7),stretch=(8.96,6.09,1),n=96)
for j in range(-3,4):
    t=j*pi/8
    for k in range(10):
        v=k*pi/20
        pos=(8.96*sin(t)*cos(v),-138-6.12*cos(t)*cos(v),-34.7+8.45*sin(v))
        if k:
            dif=V(pos)-last
            block((last+V(pos))*.5,(.125,.125,dif.length+.07),'slate',.025,dif.to_track_quat('Z','Y').to_matrix())
        last=V(pos)
block((0,-141,-35.4),(17.5,6.9,1.37),'rim',.45)
block((0,-144.45,-35.25),(14,.16,.72),'dark',.045)
for j in range(-5,6):block((j*1.16,-144.55,-35.24),(.6,.13,.28),'green' if abs(j)<3 else 'ruby',.04)
ball((0,-135.6,-24.85),(1.8,1.8,1.16),'porcelain',32)
for j in range(5):block((0,-121-j*2,-23.45-j*.17),(.88,1.5,.28),'red',.05)
finish()

part('Dorsal','Interconnecting dorsal',(0,-56,-12),'Engineering',(0,-68,-20),7000000)
begin('Neck')
plate(0,5.25,[(25,-1.5),(59,.2),(87,-22.3),(57,-22.3)],'paint',.82)
for s in [-1,1]:
    plate(2.59*s,.16,[(30,-3.15),(34,-3.15),(60,-20.5),(56,-20.6)],'jade',.055)
    for a,z,n,kind in [(43,-6,3,'warm'),(52,-8.6,3,'dim'),(48,-11.2,5,'warm'),(57,-13.8,2,'warm'),(59,-16.4,2,'dim'),(67,-13.8,2,'glass'),(56,-5.9,1,'glass')]:
        for j in range(n):
            if a+j*2.55<29-1.5*z:continue
            block((s*2.627,-a-j*2.55,z),(.115,1.52,.82),'steel',.04)
            block((s*2.695,-a-j*2.55,z),(.081,1.23,.6),kind,.034)
    for a in [46,60]:
        plate(2.627*s,.035,[(a,-3),(a+.07,-3),(a+21.07,-19),(a+21,-19)],'grey',0)
finish(True)
part('Saucer','Primary hull',(0,0,0),'Dorsal',(0,-43,-3),82000000)
begin('Primary')
upper=[(8.52,0),(8.48,12),(8.2,18),(7.69,23),(6.9,29),(5.89,36),(4.8,42),(3.64,48),(3.17,51),(3.12,63.21),(3.07,63.49),(2.91,63.551)]
lower=[(-2.56,60.92),(-2.95,60.46),(-3.09,59.82),(-3.14,35),(-3.3,32),(-3.8,29),(-4.99,26),(-7.88,20),(-10.41,15),(-11.46,12.65),(-11.98,10.57),(-12.17,9),(-12.19,0)]
turn(upper,'paint',n=256,mapping=lambda x,y,z,u:(1024-15.54*x,1024+15.54*y))
turn([upper[-1],(2.76,63.54),(-2.31,61.12),lower[0]],'rim',n=256)
turn(lower,'paint',n=256,mapping=lambda x,y,z,u:(3072+15.54*x,1024+15.54*y))
for z,r,b,c in [(2.88,63.49,.054,'light'),(-2.69,60.8,.057,'grey'),(-3.1,59.5,.055,'jade'),(-3.15,35,.07,'grey'),(-4.99,26,.089,'jade'),(-7.88,20,.066,'grey'),(3.14,51,.044,'jade')]:
    ring((0,0,z),r,b,c,n=224)
for j in range(24):
    radial((j+.5)*pi/12,62.22,.22,(.07,.092,5.62),'grey',.007,-.445)
for i in [-1,0,1]:
    t=i*.069
    for dr,r,c in [(0,1.38,'grey'),(.1,1.1,'warm')]:
        ball(((62.28+dr)*sin(t),(62.28+dr)*cos(t),.21),(r,.51,r*.93),c,28)
for s in (-1,1):
    for deg,q in [(39,4),(67,2),(105,2),(132,4),(157,3)]:
        for j in range(q):
            t=radians(s*(deg+1.66*j))
            window(t,62.84,1.32,1.24,.64,'warm' if deg in (39,132) else 'glass',-.444)
        window(t+s*.027,61.79,-.9,.92,.54,'dim',-.444)
    for k in [-1,1]:
        t=radians(s*(90+44*k))
        radial(t,54.8,3.15,(5.2,3.2,.14),'grey',.06)
        radial(t,54.8,3.24,(4.76,2.9,.105),'warm' if k<0 else 'light',.045)
        for j in [-1,0,1]:radial(t+.021*j,54.8,3.3,(.04,2.8,.015),'rim')
    for j in range(6):
        t=radians(s*(17+2.82*j))
        radial(t,21.38,-7.26,(.85,.84,.16),'grey',.05,.43)
        radial(t,21.38,-7.37,(.66,.58,.08),'warm',.021,.43)
    for t in [pi/2*s,pi*.78*s]:
        for j in range(-2,3):
            radial(t+.081*j,25.4,-5.3,(1.1,.62,.19),'warm' if j%2 else 'glass',.016,.42)
        radial(t,28,-4.33,(1.03,2,.27),'yellow',.05,.36)
    for z in [3.15,-3.15]:
        fixture((s*57.7,0,z),1.07,2 if z<0 else 0 if s>0 else 1)
    for y in [-48,-44]:
        radial(pi+s*.245,abs(y),3.66+(48+y)*.186,(1.9,1.22,.13),'yellow',.035,-.18)
ball((0,60,3.14),(.99,1.04,.54),'warm',24)
finish(True)
begin('Bridge',(0,0,8))
# Teardrop deckhouse aft of the circular bridge.
for c,z,rx,ry,h in [('jade',8.15,11.15,14.98,1.24),('paint',8.55,10.98,14.84,5.72)]:
    turn([(h*cos(i*pi/32),sin(i*pi/32) if i else 0) for i in range(19)]+[(-h*.45,0)],c,center=(0,-3.57,z),stretch=(rx,ry,1),n=128,mapping=lambda x,y,z,u:(1024-15.54*x,1024+15.54*y))
turn([(14.55,0),(14.43,6.8),(14.25,8.5),(13.95,9.55),(13.48,10.84),(12.68,11.82),(11.92,12.42),(10.62,13.01),(9.03,13.51),(8.23,13.55),(8.1,0)],'paint',n=144,mapping='enamel')
ring((0,0,8.53),13.5,.12,'jade')
ring((0,0,8.79),13.537,.034,'grey',n=160)
ring((0,0,14.25),8.50,.036,'grey',n=140)
for k in range(32):
    t=tau*k/32
    radial(t,13.475,9.3,(.153,.094,.092),'grey',.03,.26)
turn([(17.42,0),(17.33,5.2),(16.98,6.22),(16.47,6.78),(15.87,7.21),(14.5,7.64),(14.18,7.6),(14.08,0)],'paint',n=128,mapping='enamel')
ring((0,0,14.48),7.63,.084,'grey')
ring((0,0,17.34),4.69,.10,'steel',n=128)
ring((0,0,17.39),4.56,.074,'nickel',n=128)
turn([(17.14+1.84*cos(i*pi/52),4.64*sin(i*pi/52)) for i in range(26)],'warm',n=120,
    mapping=lambda x,y,z,u:(4006+62*x/4.64,2711-76*y/4.64))
block((0,-7.32,15.3),(3.4,2.79,3.19),'paint',.71)
bridge_light()
for j in (-1,1):
    for t in (j*.074,j*.86,j*1.03,j*1.47,j*2.3):
        center=V((12.86*sin(t),12.86*cos(t),11.03))
        norm=V((sin(t),cos(t),.40)).normalized()
        ori=V((0,0,1)).rotation_difference(norm).to_matrix()
        first=len(verts)
        ring((0,0,0),.302,.049,'steel',n=32)
        ball((0,0,.028),(.28,.28,.094),'dim' if abs(t)<1 else 'glass',22)
        for vi in range(first,len(verts)):verts[vi]=center+ori@V(verts[vi])
    for i in range(4):window(j*(1.78+i*.173),12.42,11.89,1.21,.5,'dim' if i==3 else 'glass',.56)
    fixture((j*6.04,3.80,15.98),.46,1,(j*.826,.519,.47))
finish()
begin('Sensor',(0,0,-12))
turn([(-11.95,0),(-11.95,7.95),(-12.52,7.88),(-13.25,7.45),(-13.42,7.01),(-13.44,0)],'light')
ring((0,0,-13.32),6.82,.16,'bronze')
ball((0,0,-13.01),(5.65,5.65,2.06),'warm',56)
ball((0,0,-15.07),(.47,.47,.42),'ruby',16)
for i in range(16):radial(tau*i/16,7.83,-12.53,(.21,.26,1.18),'grey',.04,-.32)
finish()
part('Impulse','Impulse drive',(0,-60,1),'Saucer',(0,-57,1),3000000)
begin('ImpulseDeck')
block((0,-60,.66),(33.6,10.05,5.02),'rim',1.71)
block((0,-64.29,.68),(29,2.44,4.52),'grey',1.07)
block((0,-65.46,.68),(25.3,.42,3.75),'slate',.2)
for j in range(8):
    x=(j-3.5)*2.67
    block((x,-65.72,.68),(1.92,.51,1.96),'black',.18)
    for k in range(5):block((x,-66,.02+k*.33),(1.58,.15,.12),'rust' if k%2 else 'steel',.024)
plate(0,3.8,[(14,8.65),(19,8.55),(61,4.89),(64,3.19),(60,2.8),(18,6.6)],'slate',.3)
for s in [-1,1]:block((s*1.87,-39.88,6.6),(.24,44.6,.4),'nickel',.1,R(.086,'X'))
finish(True)
part('Deflector','Navigational deflector',(0,-39,-34.5),'Engineering',(0,-42,-34.5),1800000)
begin('DeflectorWell')
for y1,y2,r,c in [(-39,-42,10.42,'dark'),(-38.8,-39.45,9.85,'brass'),(-38.41,-39.4,9.41,'black'),(-38.12,-40,5.41,'bronze'),(-35.6,-40,2.38,'bronze')]:drum(y1,y2,r,c)
for r in (5.35,6.76,8.22,9.5):ring((0,-38.46,-34.5),r,.117,'brass','Y')
for j in range(24):
    t=tau*j/24
    block((7.36*sin(t),-38.32,-34.5+7.36*cos(t)),(.22,.34,2.25),'bronze',.04,R(t,'Y'))
finish(True)
begin('Reflector',(0,-36,-34.5))
dish=lambda r:-37.52+2.72*(r/8.17)**2
def dish_uv(x,y,z,u):
    # One continuous sheet across the pole. A slightly smaller back projection
    # gives the thin outer edge a nonzero UV area.
    scale=19.5 if y>dish(hypot(x,z+34.5))-.17 else 19
    return 176+x*scale,176-(z+34.5)*scale
turn([(dish(i*.34),i*.34) for i in range(25)]+[(dish(i*.34)-.34,i*.34) for i in reversed(range(25))],
     'gold','Y',(0,0,-34.5),144,mapping=dish_uv)
for r in (1.65,4.88,6.32,7.95,8.15):ring((0,dish(r),-34.5),r,.114 if r>7 else .074,'brass' if r in [1.65,8.15] else 'bronze','Y',128)
for y1,y2,r,c in [(-36.6,-37.6,1.57,'bronze'),(-35.8,-36.72,1.2,'brass'),(-34,-36,.81,'nickel'),(-30,-35,.31,'brass'),(-29.64,-30.6,.54,'bronze')]:drum(y1,y2,r,c,n=48)
ball((0,-29.63,-34.5),(.47,.52,.47),'brass',24)
finish()
for s,side in [(-1,'Port'),(1,'Starboard')]:
    origin=(s*26,-111.5,-8.5)
    part(side+'Arm',side+' warp pylon',origin,'Engineering',(s*8.6,-111.5,-26.2),3100000)
    begin(side+'Pylon')
    rot=R(s*pi/4,'Y')
    def rib(dx,dy,dz,size,c,b):
        block(V(origin)+rot@V((s*dx,dy,dz)),size,c,b,rot)
    rib(0,0,0,(3.26,9.72,52.7),'paint',.53)
    for j in [-1,0,1]:
        rib(-1.63,0,14.45*j,(.095,4.94,14.1),'grey',.034)
        for i in range(3):
            rib(-1.69,0,14.45*j+5.92-i*.35,(.042,4.83,.13),'nickel',.018)
        rib(1.65,1.22,j*13.5,(.09,1.03,.57),'glass',.028)
    for j in [-1,1]:rib(0,0,j*24.2,(3.96,10.83,3.89),'jade',.57)
    finish(True)
    X=46.25*s;Z=13.72
    part(side+'Warp',side+' warp nacelle',(X,-147,Z),side+'Arm',(41.25*s,-111.5,8.1),24500000)
    begin(side+'Engine')
    # Sheets 2 and 3. Scale the 1,353 px longitudinal span to 153.655 m.
    station=lambda px:71.44+(px-513)*153.655/1353
    profile=[(79.52,7.91),(80.25,8.02),(84.43,8.02),(86.78,7.99),
             (103,7.83),(123,7.62),(148,7.35),(173,7.06),(197,6.82),(213.86,6.63)]
    def shell(a):return radius(a,profile)
    # Distinct banks on either side of the UV seam, without stretching the
    # outboard stripe across the inboard face.
    turn([(-79.52,0),(-79.52,7.81)]+[(-a,r) for a,r in profile]+[(-213.86,6.5),(-213.86,0)],'paint','Y',(X,0,Z),160,
         mapping=lambda x,y,z,u:(24+(-y-79.52)*17.5,3350+u*700))
    # Small full-wrap margins keep the hatch outline continuous around
    # the lower seam. Use a clean, unlettered field on the inner flank.
    cursor=0
    for f in faces:
        u=sum(1-uvs[cursor+k][1] for k in range(len(f)))/len(f)
        fraction=(u*4096-3350)/700
        if .06 < (fraction if s>0 else 1-fraction) < .435:
            for idx in range(cursor,cursor+len(f)):
                a0,b0=uvs[idx]
                frac=((1-b0)*4096-3350)/700
                uvs[idx]=((3224+a0*855)/4096,1-(2186+((frac if s>0 else 1-frac)-.05)*510)/4096)
        cursor+=len(f)
    # Four rolled expansion joints, scalloped compressor band and aft shear line.
    for a in (84.56,85.13,85.70,86.27):
        turn([(-a+.23,7.991),(-a+.18,8.082),(-a+.05,8.19),(-a-.045,8.2),(-a-.24,8.002)],'steel','Y',(X,0,Z),112)
        ring((X,-a-.19,Z),8.014,.044,'dark','Y')
    for a in (80.22,86.64,212.33,213.56):ring((X,-a,Z),shell(a),.052,'slate','Y')
    for k in range(16):
        t=tau*k/16
        ball((X+sin(t)*6.653,-211.94,Z+cos(t)*6.653),(.145,.144,.145),'steel',10)
    # The radiator fins sit on the aft shoulder, both sides of the casing.
    for j in [-1,1]:
        block((X+j*6.73,-204.6,Z),(.47,9.48,4.67),'steel',.16,R(-j*.011))
        for k in range(17):
            block((X+j*6.978,-204.61,Z-2.08+.26*k),(.138,9.2,.126),'nickel',.029,R(-j*.011))
    # Raised intercooler bridges, taper-following runners, and fore return lines.
    for j in [-1,1]:
        t=j*pi/4
        unit=V((sin(t),0,cos(t)))
        def rail(a,r,w,h,l,c,b=.08):
            block(V((X,-a,Z))+unit*r,(w,l,h),c,b,R(t,'Y')@R(.011,'X'))
        rail(194,8.31,2.42,1.64,29.38,'light',.73)
        rail(194,8.93,2.08,.64,21.88,'grey',.27)
        for k in range(5):
            rr=9.29-.048*(k-2)**2
            block(V((X,-194,Z))+unit*rr+V((cos(t),0,-sin(t)))*((k-2)*.362),(.17,21.16,.22),'nickel',.062,R(t,'Y')@R(.011,'X'))
        for a in [181.08,207.09]:rail(a,shell(a)+.91,2.65,2.67,3.57,'light',.81)
        rail(178.56,7.42,.93,1.02,4.28,'nickel',.38)
        rail(178.34,7.92,.11,.08,3.6,'slate',.03)
    def inner(a,h,l,w,dep,col,off,b=.04):
        block((X-s*(shell(a)+off),-a,Z+h),(dep,l,w),col,b,R(s*.0107))
    # Inward reactor fairing. The collar return, perforated grille and
    # inspection slots follow the station marks on the mirrored drawings.
    inner(station(1316),0,85.9,5.9,1.86,'grey',-.58,.89)
    for a in [station(939),station(1560)]:
        ball((X-s*(shell(a)-.28),-a,Z),(.84,3.89,2.95),'grey',36)
    inner(station(1318),0,82.8,4.54,1.13,'rim',.12,.52)
    inner(station(1359),0,47.3,3.57,.47,'slate',.62,.18)
    inner(station(1341),0,44.3,2.87,.36,'dark',.81,.13)
    a1,a2=station(1149),station(1533)
    k=len(verts)
    verts.extend([(X-s*(shell(a)+1.015),-a,Z+h) for a,h in ((a1,1.12),(a2,1.12),(a2,-1.12),(a1,-1.12))])
    order=[0,1,2,3] if s<0 else [3,2,1,0]
    face([k+m for m in order],'steel',uv=[[(3259,2105),(4047,2105),(4047,2145),(3259,2145)][m] for m in order])
    inner(121.25,0,30.2,2.21,1.48,'light',.95,.69)
    inner(109.63,0,6.74,3.17,1.84,'nickel',.57,.71)
    for off in (-.78,0,.78):
        inner(125.15,off,20.57,.29,.31,'steel',1.59,.098)
    for j in (-1,1):
        inner(122.06,j*1.38,22.43,.56,.46,'slate',.83,.16)
        inner(122.06,j*1.38,21.94,.25,.41,'nickel',.91,.12)
        inner(135.06,j*1.4,1.99,.61,.58,'grey',.76,.2)
        ball((X-s*(shell(109.31)+1.54),-109.31,Z+j*.62),(.12,.26,.18),'steel',12)
    # Curved ventral saddle wrapping around all three field-generator housings.
    for a,b,w1,w2 in [(86.72,103.2,1.067,1.067),(103.2,104.77,1.067,.728),(104.77,106.54,.728,.593),(106.54,108.74,.593,.517),(108.74,121.18,.517,.517)]:
        for k in range(48):
            v=len(verts)
            for at,width,j in ((a,w1,k),(b,w2,k),(b,w2,k+1),(a,w1,k+1)):
                t=pi+width*(2*j/48-1)
                verts.append((X+sin(t)*(shell(at)+.031),-at,Z+cos(t)*(shell(at)+.031)))
            face([v,v+1,v+2,v+3],'grey',True)
    for t in (pi-.87266,pi,pi+.87266):
        axis=V((sin(t),0,cos(t)))
        def shoe(a,r,w,l,h,c,b):block(V((X,-a,Z))+axis*r,(w,l,h),c,b,R(t,'Y')@R(.01,'X'))
        shoe(88.51,8.03,4.29,12.51,1.69,'grey',.62)
        shoe(88.33,8.52,3.96,11.16,1.32,'rim',.58)
        shoe(88.11,9.04,3.69,9.16,.47,'light',.2)
        for i in range(3):shoe(84.8+i*.53,9.31,3.1,.205,.12,'steel',.042)

    fixture((X,-80.88,Z+8.01),.484,0 if s>0 else 1)
    finish(True)
    if s<0:
        begin('Bussard',(X,-80,Z))
        # One axial and five perimeter lamps sit in recessed copper sockets.
        # Their projection is also carried by the atlas for the opaque KSA pass.
        turn([(-79.962+8.522*cos(pi*i/80),7.72*sin(pi*i/80)) for i in range(41)],'copper','Y',(X,0,Z),160,mapping=lambda x,y,z,u:(2840+(x-X)*332/7.72,2430-(z-Z)*332/7.72))
        lens_end=len(faces)
        lamp_faces=[]
        drum(-79.18,-80.38,7.99,'light',X,Z,.21)
        drum(-79.06,-79.27,7.65,'lining',X,Z,.09)
        ring((X,-79.12,Z),7.766,.134,'bronze','Y')
        ring((X,-79.33,Z),7.924,.099,'nickel','Y')
        for i in range(6):
            t=tau*(i-1)/5
            radial_dist=.571 if i else 0
            cx=X+sin(t)*radial_dist*6.79
            cz=Z+cos(t)*radial_dist*6.79
            depth=79.962-7.42*sqrt(1-radial_dist**2)
            drum(-depth-.41,-79.24,1.10,'bronze',cx,cz,.16,n=40)
            ring((cx,-depth-.4,cz),1.035,.142,'brass','Y',40)
            start=len(faces)
            ball((cx,-depth,cz),(.777,.654,.777),'hot',26)
            lamp_faces.append((start,len(faces)))
        for j in range(3):
            t=pi+j*tau/3
            seat=V((X,-79.13,Z))
            first=len(verts)
            collector_clamp()
            for idx in range(first,len(verts)):
                verts[idx]=seat+R(t,'Y')@V(verts[idx])
        finish()
        begin('Tail',(X,-216,Z))
        drum(-213.56,-214.01,6.64,'rim',X,Z,.087)
        ring((X,-213.82,Z),6.605,.068,'dark','Y')
        # Interpolate the compound curve of the cowl past the upper pearl.
        # Continuous longitudinal raised flutes run to the scalloped lip.
        def cap(t,u,ridge=0):
            c=cos(t)
            edge=214.95+10.145*(1/(1+exp(-5.55*(c-.03)))-.0034)/.992
            edge=min(225.095,edge)
            r=6.619-.011*(edge-213.93)*u+ridge
            return V((X-r*sin(t),-213.93-u*(edge-213.93),Z+r*cos(t)))
        n=384
        start=len(verts)
        for j in range(n):
            t=j*tau/n
            ridge=.059 if j%4 in (1,2) else 0
            verts.extend([cap(t,0,ridge),cap(t,.975,ridge),cap(t,1,ridge-.043),cap(t,1,-.17),cap(t,.98,-.21),cap(t,0,-.21)])
        for j in range(n):
            k=start+6*j;l=start+6*((j+1)%n)
            for i in range(5):
                face([k+i,l+i,l+i+1,k+i+1],('steel' if i>2 else 'nickel' if j%4==1 else 'grey'),i in (1,2))
        # Curved retaining plate around the rear sphere.
        for j in range(n):
            t,t1=tau*j/n,tau*(j+1)/n
            def seat(angle,inner):
                if inner:return V((X-3.38*sin(angle),-218.43-2.1*cos(angle),Z+3.38*cos(angle)))
                return cap(angle,.97,-.205)
            k=len(verts)
            verts.extend([seat(t,False),seat(t1,False),seat(t1,True),seat(t,True)])
            face([k,k+1,k+2,k+3],'steel')
        ball((X,-218.27,Z),(4.64,4.78,4.64),'porcelain',64)
        ring((X,-214.14,Z),5.21,.236,'slate','Y')
        finish()
    else:
        parts[current]['models'] += [(prefix+'Bussard',(0,67,0)),(prefix+'Tail',(0,-69,0))]
(ART/'layout.json').write_text(json.dumps(dict(parts=parts,models=models),indent=2))
lib['asset']='trek-wars'
lib['units']='1 Blender unit = 1 metre'
bpy.data.libraries.write(str(ART/'Library.blend'),{lib},fake_user=True,compress=True)
review=bpy.data.scenes.new('Trek Wars | NCC-1701')
review['asset']='trek-wars'
review['registry']='NCC-1701'
review['length_m']=288.646
review['beam_profile']='ksa'
review.unit_settings.system='METRIC'
for key,partdata in parts.items():
    group=bpy.data.collections.new(key+' | '+partdata['title']);review.collection.children.link(group)
    group['ksa_part']=prefix+key
    for model,offset in partdata['models']:
        ob=bpy.data.objects.new(key+' • '+model[len(prefix):],None)
        ob.instance_type='COLLECTION';ob.instance_collection=lib.collection.children[model]
        ob.location=V(partdata['origin'])+V(offset)
        ob['ksa_key']=model[len(prefix):];ob['ksa_template']=prefix+'Visual_'+model[len(prefix):]
        ob['ksa_part']=prefix+key
        ob['ksa_origin']=partdata['origin']
        ob.empty_display_size=.25;group.objects.link(ob)
bpy.context.window.scene=review
bpy.context.view_layer.update()
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        sp=area.spaces.active
        sp.clip_end=8000;sp.clip_start=.2;sp.overlay.show_overlays=False
        sp.shading.type='SOLID';sp.shading.color_type='TEXTURE';sp.shading.show_cavity=True
        sp.region_3d.view_location=(0,-66,-9)
        sp.region_3d.view_rotation=V((1.28,1.14,.68)).to_track_quat('Z','Y')
        sp.region_3d.view_distance=285
        sp.region_3d.view_perspective='ORTHO'
        area.tag_redraw()
print('Created',len(models),'models,',len(parts),'parts,',sum(x['triangles'] for x in models.values()),'unique triangles')

# Studio reference rig. The shared Beam showcase ignores these lights and camera.
rig=bpy.data.collections.new('Studio | inspection only')
review.collection.children.link(rig)
camera=bpy.data.objects.new('NASM | three quarter',bpy.data.cameras.new('Studio telephoto'))
rig.objects.link(camera)
review.camera=camera
camera.data.lens=65;camera.data.clip_end=5000
target=V((0,-60,-5))
camera.location=target+V((1.05,1,-.425)).normalized()*540
camera.rotation_euler=(target-camera.location).to_track_quat('-Z','Y').to_euler()
for key,vec,energy,col in [('Key',(180,150,285),5.4,(1,.91,.79)),('Bounce',(70,100,-220),1.65,(.78,.89,1)),('Rim',(-150,-140,110),7.6,(.66,.81,1)),('Reflector',(30,255,-65),1.15,(1,.85,.65))]:
    light=bpy.data.lights.new(key,'AREA');light.energy=energy*1e6;light.shape='DISK';light.size=170;light.color=col
    obj=bpy.data.objects.new(key,light);rig.objects.link(obj)
    obj.location=target+V(vec);obj.rotation_euler=(-V(vec)).to_track_quat('-Z','Y').to_euler()
review.world=bpy.data.worlds.new('Vacuum')
review.world.use_nodes=True
next(n for n in review.world.node_tree.nodes if n.type=='BACKGROUND').inputs[0].default_value=(.001,.00175,.004,1)
review.render.engine='CYCLES'
review.cycles.samples=24;review.cycles.use_denoising=True
review.render.resolution_x=2400;review.render.resolution_y=1360;review.render.resolution_percentage=100
review.view_settings.view_transform='AgX'
review.view_settings.look='AgX - Medium High Contrast'
review.view_settings.exposure=-.86
