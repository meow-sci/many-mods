"""Trek Wars, USS Enterprise. Execute in a clean Blender 5.3 scene.
Longitudinal stations run aft in metres from the primary hull axis.
The saved library, assembled inspection copy and KSA sources share the same layout.
"""
import bpy, bmesh, json, random
from mathutils import Vector as V, Matrix
from math import *
from pathlib import Path
ART=Path(__file__).resolve().parent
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
    if kind=='ORM':t.image.colorspace_settings.name='Non-Color'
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
nt.nodes.active=df
parts={};models={}
def part(key,title,origin,parent,seat,kg):
    global current
    current=key
    parts[key]=dict(title=title,origin=origin,parent=parent,seat=seat,mass=kg,models=[])
def begin(key,origin=None):
    global verts,faces,uvs,smooth,base,name
    verts=[];faces=[];uvs=[];smooth=[]
    name=prefix+key
    base=V(origin or parts[current]['origin'])
    parts[current]['models'].append((name,tuple(base-V(parts[current]['origin']))))
def face(indices,color,sm=False,uv=None):
    faces.append(indices);smooth.append(sm)
    if uv is None:
        i=fields.index(color);x=2621+(i%6)*255;y=2971+(i//6)*300
        uv=[(x+46*cos(tau*j/len(indices)),y+46*sin(tau*j/len(indices))) for j in range(len(indices))]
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
def turn(profile,color,axis='Z',center=(0,0,0),n=96,stretch=(1,1,1),mapping=None):
    # Samples are (axis coordinate, radius). Front/top to rear/bottom.
    rows=[];coords=[]
    for h,r in profile:
        row=[];uv=[]
        for j in range(n+1):
            t=tau*j/n
            x,y,z=(r*sin(t),r*cos(t),h) if axis=='Z' else (-r*sin(t),h,r*cos(t))
            q=tuple(center[k]+v*stretch[k] for k,v in enumerate((x,y,z)))
            if j==n or (not r and j):row.append(row[0])
            else:row.append(len(verts));verts.append(q)
            if mapping:uv.append(mapping(*q,j/n))
        rows.append(row);coords.append(uv)
    for k,(ra,rb) in enumerate(zip(rows,rows[1:])):
        for j in range(n):
            seq=[(k,j),(k,j+1),(k+1,j+1),(k+1,j)]
            if ra[j]==ra[j+1]:seq.pop(0)
            if rb[j]==rb[j+1]:seq.pop()
            face([rows[u][v] for u,v in seq],color,True,[coords[u][v] for u,v in seq] if mapping else None)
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
    if b:bmesh.ops.bevel(bm,geom=list(bm.edges),offset=b,segments=3,affect='EDGES',clamp_overlap=True)
    bm.verts.index_update()
    k=len(verts)
    for v in bm.verts:verts.append(V(at)+(rot@v.co if rot else v.co.copy()))
    for f in bm.faces:face([k+v.index for v in f.verts],c)
    bm.free()
def R(a,axis='Z'):return Matrix.Rotation(a,3,axis)
def plate(x,width,outline,col,bev):
    block((0,0,0),None,col,bev,poly=[(x+s*width/2,-a,z) for s in [-1,1] for a,z in outline])
def radial(t,r,z,dim,c,bevel=.01,tilt=0):
    block((r*sin(t),r*cos(t),z),dim,c,bevel,R(-t)@R(tilt,'X'))
def window(t,r,z,w,h,c,tilt=0):
    for dr,pad,tone in [(0,.15,'slate'),(.055,0,c)]:
        radial(t,r+dr,z,(w+pad,.094,h+pad),tone,.028,tilt)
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
    for start,z,count,lit in [(64,8.6,1,0),(67,5.7,2,1),(70,3.6,5,1),(73,2.02,3,1),(79,-2.1,2,0),(66,-5.4,1,1),(72,-7.6,1,1),(55,-10,2,0),(93,3.5,1,0),(95,-2.1,2,0),(103,1.3,2,1),(105,-2.1,4,0),(105,-6,1,1),(127,5.3,2,1),(125,.1,2,1),(128,-2.4,1,0),(119,6.7,1,0)]:
        for j in range(count):
            a=start+j*2.55;r=radius(a)
            t=asin(z/r);v=V((s*cos(t),0,sin(t)))
            center=V((0,-a,-34.5))+v*r
            rot=R(-s*t,'Y')@R(-s*.07)
            for off,sz,col in [(.018,.12,'slate'),(.085,0,random.choice(['warm','warm','dim']) if lit else 'glass')]:
                if count==1:ball(center+v*off,(.31,.35,.35),col,10) if not sz else None
                else:block(center+v*off,(.112,1.19+sz,.54+sz),col,.027,rot)
    block((s*13.84,-49.6,-34.5),(1.97,9.9,4.91),'rim',.32)
    for i in range(13):block((s*14.84,-49.6,-36.52+i*.34),(.1,9,.17),'grey',.033)
for a in (60,89,118):
    block((0,-a,-34.5-radius(a)+.18),(3,4.8,.55),'slate',.2)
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
            block((s*2.627,-a-j*2.55,z),(.115,1.52,.82),'slate',.04)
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
        ball((s*57.7,0,z),(1.18,1.18,.22),'slate',20)
        ball((s*57.7,0,z+( .16 if z>0 else -.16)),(.87,.87,.76),('green' if s>0 else 'ruby') if z>0 else 'ice',24)
    for y in [-48,-44]:
        radial(pi+s*.245,abs(y),3.66+(48+y)*.186,(1.9,1.22,.13),'yellow',.035,-.18)
ball((0,60,3.14),(.99,1.04,.54),'warm',24)
finish(True)
begin('Bridge',(0,0,8))
# Teardrop deckhouse aft of the circular bridge.
for c,z,rx,ry,h in [('jade',8.15,11.15,14.98,1.24),('paint',8.55,10.98,14.84,5.72)]:
    turn([(h*cos(i*pi/32),sin(i*pi/32) if i else 0) for i in range(19)]+[(-h*.45,0)],c,center=(0,-3.57,z),stretch=(rx,ry,1),n=128)
turn([(14.55,0),(14.43,6.8),(14.25,8.5),(13.95,9.55),(13.48,10.84),(12.68,11.82),(11.92,12.42),(10.62,13.01),(9.03,13.51),(8.23,13.55),(8.1,0)],'paint',n=144)
ring((0,0,8.53),13.5,.12,'jade')
turn([(17.42,0),(17.33,5.2),(16.98,6.22),(16.47,6.78),(15.87,7.21),(14.5,7.64),(14.18,7.6),(14.08,0)],'light')
ring((0,0,14.48),7.63,.084,'grey')
ball((0,0,17.13),(4.67,4.67,1.83),'warm',56)
block((0,-7.32,15.3),(3.4,2.79,3.19),'light',.71)
block((0,9.63,14.24),(2.3,2.1,.22),'yellow',.09,R(-.32,'X'))
for j in (-1,1):
    for t in (j*.074,j*.86,j*1.03,j*1.47,j*2.3):
        ball((12.77*sin(t),12.77*cos(t),11.03),(.29,.29,.29),'warm' if abs(t)<1 else 'glass',14)
    for i in range(4):window(j*(1.78+i*.173),12.42,11.89,1.21,.5,'dim' if i==3 else 'glass',.56)
    ball((j*6.18,3.89,15.98),(.39,.39,.41),'ruby',16)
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
for y1,y2,r,c in [(-39,-42,10.42,'dark'),(-38.8,-39.45,9.85,'brass'),(-38.41,-39.4,9.41,'black'),(-38.12,-40,5.41,'copper'),(-35.6,-40,2.38,'bronze')]:drum(y1,y2,r,c)
for r in (5.35,6.76,8.22,9.5):ring((0,-38.46,-34.5),r,.117,'brass','Y')
for j in range(24):
    t=tau*j/24
    block((7.36*sin(t),-38.32,-34.5+7.36*cos(t)),(.22,.34,2.25),'bronze',.04,R(t,'Y'))
finish(True)
begin('Reflector',(0,-36,-34.5))
dish=lambda r:-37.52+2.72*(r/8.17)**2
turn([(dish(i*.34),i*.34) for i in range(25)]+[(dish(i*.34)-.34,i*.34) for i in reversed(range(25))],'copper','Y',(0,0,-34.5),144)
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
    profile=[(79.52,8.43),(80.47,8.68),(85.1,8.68),(96,8.56),(117,8.23),(140,7.86),(173,7.29),(195,6.91),(211,6.61),(216.54,6.52)]
    turn([(-79.52,0),(-79.52,8.33)]+[(-a,r) for a,r in profile]+[(-216.54,6.43),(-216.54,0)],'paint','Y',(X,0,Z),128,mapping=lambda x,y,z,u:(24+(-y-79.52)*(17.5 if (u<.5)==(s<0) else 1.1),3350+u*700))
    for a in [84.8,85.3,85.8,86.3,86.8,212.87,214.97]:
        ring((X,-a,Z),radius(a,profile),.169 if a<90 else .09,'slate','Y')
    for j in [-1,1]:
        block((X+j*6.87,-205,Z),(.53,10.88,4.53),'grey',.22)
        for k in range(11):
            block((X+j*7.15,-205,Z-1.88+.37*k),(.105,10.37,.13),'steel',.04)
    for j in [-1,1]:
        t=j*.815
        unit=V((sin(t),0,cos(t)))
        def rail(a,r,w,h,l,c,b=.08):
            block(V((X,-a,Z))+unit*r,(w,l,h),c,b,R(t,'Y')@R(.017,'X'))
        rail(193,7.83,2.21,2.14,30.8,'light',.92)
        rail(193,8.39,2.32,1.23,26.5,'nickel',.54)
        for k in range(5):
            rr=8.8-.127*abs(k-2)
            block(V((X,-193,Z))+unit*rr+V((cos(t),0,-sin(t)))*((k-2)*.389),(.17,24.48,.44),'steel',.079,R(t,'Y')@R(.017,'X'))
        for a in [179.36,206.79]:rail(a,radius(a,profile),2.32,2.69,3.85,'light',.69)
    # Outboard Pennant, inboard field grille and coolant conduit.
    def inner(a,h,l,w,dep,col,off,b=.04):
        block((X-s*(radius(a,profile)+off),-a,Z+h),(dep,l,w),col,b,R(s*.017))
    inner(149,.03,85,5.32,1.02,'slate',-.34,.48)
    inner(163,.08,53,3.9,.52,'dark',.16,.2)
    for j in range(10):inner(163,-1.64+j*.38,52.67,.205,.28,'nickel',.34)
    for j in range(32):inner(137.5+1.63*j,0,.094,3.61,.105,'grey',.51)
    inner(122,.1,29.4,1.64,1.68,'light',.06,.76)
    for j in range(3):inner(122,-.35+j*.42,24,.14,.17,'steel',.89)
    for j in (-1,1):
        t=j*2.62
        block((X+sin(t)*8.59,-86,Z+cos(t)*8.59),(3.14,11.5,1.21),'rim',.41,R(t,'Y'))
        for i in range(5):
            block((X+sin(t)*9.23,-82.8-i*.62,Z+cos(t)*9.23),(2.86,.28,.13),'slate',.039,R(t,'Y'))
    for j in (-1,1):
        block((X+j*1.7,-127.15,Z-8.09),(.18,21,.15),'rust',.05,R(.016,'X'))
    finish(True)
    if s<0:
        begin('Bussard',(X,-80,Z))
        turn([(-79.99+8.56*cos(pi*i/64),8.13*sin(pi*i/64)) for i in range(33)],'copper','Y',(X,0,Z),128,mapping=lambda x,y,z,u:(2840+(x-X)*40.85,2430-(z-Z)*40.85))
        drum(-79.27,-80.55,8.59,'light',X,Z,.19)
        ring((X,-79.23,Z),8.19,.193,'brass','Y')
        for j in range(6):
            t=(j+.5)*tau/6
            block((X+sin(t)*8.14,-79.07,Z+cos(t)*8.14),(1.28,1.98,.52),'nickel',.17,R(t,'Y'))
            for v in [-1,1]:
                ball((X+sin(t)*8.43+v*.34*cos(t),-78.74,Z+cos(t)*8.43-v*.34*sin(t)),(.123,.123,.123),'dark',10)
        finish()
        begin('Tail',(X,-216,Z))
        drum(-214.91,-217.06,6.62,'rim',X,Z,.14)
        ring((X,-216.87,Z),6.55,.098,'dark','Y')
        # The cowl is obliquely cut. The aft pearl emerges through its undercut.
        def cap(t,f):
            r=6.54-.19*f
            return V((X-r*sin(t),-216.95-f*(4.22+3.925*cos(t)),Z+r*cos(t)))
        for j in range(160):
            t=j*tau/160;t1=(j+1)*tau/160
            off=len(verts);q=[cap(t,0),cap(t1,0),cap(t1,1),cap(t,1)]
            verts.extend(q+[V((X,-221.17,Z))])
            face([off,off+1,off+2,off+3],'nickel' if j%2 else 'grey')
            face([off+3,off+2,off+4],'steel')
        ball((X,-219.15,Z-.92),(5.33,5.43,5.47),'porcelain',52)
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
