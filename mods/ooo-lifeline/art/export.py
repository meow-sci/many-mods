"""Bake four pickable, surface-mounted parts from the authored meshes."""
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
  <MeshAtlas Id="OL_Meshes" Path="Meshes/OL.glb" />
  <Texture Id="OL_Diffuse" Category="Vessel" Path="Textures/OL_Diffuse.ktx2" />
  <Texture Id="OL_Normal" Category="Vessel" Path="Textures/OL_Normal.ktx2" />
  <Texture Id="OL_ORM" Category="Vessel" Path="Textures/OL_ORM.ktx2" />
  <PbrMaterial Id="OL_MetalAndSleeve">
    <Diffuse Ref="OL_Diffuse" />
    <Normal Ref="OL_Normal" />
    <AoRoughMetal Ref="OL_ORM" />
  </PbrMaterial>''']
for mm in [250,500,1000,2000]:
    name=f'OL_Anchor{mm}'
    length=mm/1000
    vertices, indices = evaluated_geometry(bpy.data.objects[name], graph, True)
    print(name,len(indices)//3,'triangles')
    glb.mesh(name,vertices,indices)
    xml.append(f'''  <SubPart Id="{name}_Visual">
    <Components>
      <PartModel Key="{name}_Model">
        <Mesh Ref="{name}" />
        <Material Ref="OL_MetalAndSleeve" />
        <RayTracing>Enabled</RayTracing>
      </PartModel>
      <MeshView><Mesh Ref="{name}" /></MeshView>
    </Components>
  </SubPart>
  <Part Id="OutOfOptions_TetherAnchor{mm}" DisplayName="Tether Anchor · {length:g} m">
    <EditorTags>
      <EditorTag Ref="Coupling" />
      <EditorTag Ref="Radial" />
    </EditorTags>
    <SubParts><SubPart Key="Rail" Ref="{name}_Visual" /></SubParts>
    <Connectors>
      <Connector Key="SurfaceMount">
        <Transform><Rotation Y="-1.57079632679" /></Transform>
        <Flags>ToSurface</Flags>
      </Connector>
    </Connectors>
    <InertMasses>
      <CustomMass>
        <LocationAsmb Z="-.062" />
        <Mass Kg="{.4+length*1.5:g}" />
        <MassSpecificInertia Ixx="{length**2/12+.002:.5f}" Iyy=".003" Izz="{length**2/12+.002:.5f}" />
      </CustomMass>
    </InertMasses>
    <Components>
      <Collider Key="Anchor">
        <Colliders>
          <Box Key="Bar">
            <LocationAsmb Z="-.092" />
            <LengthX M=".034" /><LengthY M="{length:g}" /><LengthZ M=".034" />
          </Box>
        </Colliders>
      </Collider>
    </Components>
  </Part>''')
(out/'Meshes/OL.glb').write_bytes(glb.bytes())
(out/'OutOfLifeline.xml').write_text('\n'.join(xml)+'\n</Assets>\n', encoding='utf-8',newline='\n')
