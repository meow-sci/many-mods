"""Bake pickable, surface-mounted parts from the authored meshes."""
from pathlib import Path
import sys
import bpy

art = Path(__file__).resolve().parent
out = art.parent/'assets'
sys.path.insert(0,str(art.parents[2]/'tools/modeling'))
from export_parts import Glb, evaluated_geometry

bpy.ops.wm.open_mainfile(filepath=str(art/'Library.blend'))
graph = bpy.context.evaluated_depsgraph_get()
glb = Glb()
xml = ['''<Assets>
  <MeshAtlas Id="OL_Colliders" Path="Meshes/OL_Collision.glb" HostOnly="true" />
  <MeshAtlas Id="OL_Meshes" Path="Meshes/OL.glb" />
  <Texture Id="OL_Diffuse" Category="Vessel" Path="Textures/OL_Diffuse.ktx2" />
  <Texture Id="OL_Normal" Category="Vessel" Path="Textures/OL_Normal.ktx2" />
  <Texture Id="OL_ORM" Category="Vessel" Path="Textures/OL_ORM.ktx2" />
  <PbrMaterial Id="OL_MetalAndSleeve">
    <Diffuse Ref="OL_Diffuse" />
    <Normal Ref="OL_Normal" />
    <AoRoughMetal Ref="OL_ORM" />
  </PbrMaterial>''']
xml.append("""  <EditorTagDef Id="Tethers" FaceSnapBlacklist="true" />
  <Texture Id="OL_Badge_Diffuse" Category="Vessel" Path="Textures/OL_Badge_Diffuse.ktx2" />
  <Texture Id="OL_Badge_Normal" Category="Vessel" Path="Textures/OL_Badge_Normal.ktx2" />
  <Texture Id="OL_Badge_ORM" Category="Vessel" Path="Textures/OL_Badge_ORM.ktx2" />
  <PbrMaterial Id="OL_Badge">
    <Diffuse Ref="OL_Badge_Diffuse" />
    <Normal Ref="OL_Badge_Normal" />
    <AoRoughMetal Ref="OL_Badge_ORM" />
  </PbrMaterial>""")

def visual(name,material="OL_MetalAndSleeve"):
    vertices, indices = evaluated_geometry(bpy.data.objects[name], graph, True)
    print(name,len(indices)//3,'triangles')
    glb.mesh(name,vertices,indices)
    xml.append(f"""  <SubPart Id="{name}_Visual">
    <Components>
      <PartModel Key="{name}_Model">
        <Mesh Ref="{name}" />
        <Material Ref="{material}" />
        <RayTracing>Enabled</RayTracing>
      </PartModel>
      <MeshView><Mesh Ref="{name}" /></MeshView>
    </Components>
  </SubPart>""")

# A single eight-vertex tapered hull spans the foot and the rolled apex.
# Author directly in assembly axes. Each rail reuses it at both ends.
wedge=[(a*w,b*l,z,0,0,1,(a+1)/2,(b+1)/2)
       for w,l,z in ((.082,.029,0),(.021,.014,-.125))
       for a,b in ((-1,-1),(1,-1),(1,1),(-1,1))]
indices=[0,1,2,0,2,3,4,6,5,4,7,6]
for a in range(4):
    b=(a+1)%4
    indices.extend([a,a+4,b+4,a,b+4,b])
collision = Glb()
collision.mesh("_ColMesh_OL_Bracket",wedge,indices)
(out/"Meshes/OL_Collision.glb").write_bytes(collision.bytes())
visual("OL_Bracket")
visual("OL_Placard","OL_Badge")
visual("OL_Harness")
for mm in [250,500,1000,2000,None]:
    spool = mm is None
    suffix = "Spool" if spool else f"Anchor{mm}"
    length = .392 if spool else mm/1000
    name="OL_"+suffix
    visual(name)
    display="Tether Spool" if spool else f"Tether Anchor · {length:g} m"
    x=length/2-.033
    parts = ['      <SubPart Key="{}" Ref="{}_Visual" />'.format("Drum" if spool else "Rail",name)]
    def place(key,mesh,y,z):
        parts.append(f"""      <SubPart Key="{key}" Ref="OL_{mesh}_Visual">
        <Transform><Position Y="{y:g}" Z="{z:g}" /></Transform>
      </SubPart>""")
    if not spool:
        place("Left","Bracket",-x,0)
        place("Right","Bracket",x,0)
    place("Label","Placard",.165 if spool else x+.012,-.058 if spool else -.041)
    mass,inertia=(4.5,.006) if spool else (.4+length*1.5,.003)
    # Keep the middle of each handle open. All shapes belong to the root
    # so sight and cable casts can exclude the chosen fitting as a unit.
    def box(key,y,z,w,l,h):
        return f"""          <Box Key="{key}">
            <LocationAsmb Y="{y:g}" Z="{z:g}" />
            <LengthX M="{w:g}" /><LengthY M="{l:g}" /><LengthZ M="{h:g}" />
          </Box>"""
    if spool:
        boxes=[box("Spool",0,-.1115,.222,.392,.223)]
    else:
        boxes=[box("Bar",0,-.092,.034,length,.034)]
        for sign,key in [(-1,"Left"),(1,"Right")]:
            boxes.append(f"""          <ConvexHull Key="{key}">
            <LocationAsmb Y="{sign*x:g}" />
            <Mesh Ref="_ColMesh_OL_Bracket" />
          </ConvexHull>""")
    colliders="\n".join(boxes)
    children="\n".join(parts)
    xml.append(f"""  <Part Id="OutOfOptions_Tether{suffix}" DisplayName="{display}">
    <EditorTags>
      <EditorTag Ref="Tethers" />
      <EditorTag Ref="Radial" />
    </EditorTags>
    <SubParts>
{children}
    </SubParts>
    <Connectors>
      <Connector Key="SurfaceMount">
        <Transform><Rotation Y="-1.57079632679" /></Transform>
        <Flags>ToSurface</Flags>
      </Connector>
    </Connectors>
    <InertMasses>
      <CustomMass>
        <LocationAsmb Z="{-.1 if spool else -.062:g}" />
        <Mass Kg="{mass:g}" />
        <MassSpecificInertia Ixx="{length**2/12+inertia-.001:.5f}" Iyy="{inertia:g}" Izz="{length**2/12+inertia-.001:.5f}" />
      </CustomMass>
    </InertMasses>
    <Components>
      <Collider Key="{suffix if spool else 'Anchor'}">
        <Colliders>
{colliders}
        </Colliders>
      </Collider>
    </Components>
  </Part>""")
(out/'Meshes/OL.glb').write_bytes(glb.bytes())
(out/'OutOfLifeline.xml').write_text('\n'.join(xml)+'\n</Assets>\n', encoding='utf-8',newline='\n')
