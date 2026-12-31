"""Export the assembly pool, retaining native picking on the mount only."""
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
  <MeshAtlas Id="HD_Meshes" Path="Meshes/HD.glb" />
  <Texture Id="HD_Diffuse" Category="Vessel" Path="Textures/HD_Diffuse.ktx2" />
  <Texture Id="HD_Normal" Category="Vessel" Path="Textures/HD_Normal.ktx2" />
  <Texture Id="HD_ORM" Category="Vessel" Path="Textures/HD_ORM.ktx2" />
  <PbrMaterial Id="HD_Steel">
    <Diffuse Ref="HD_Diffuse" />
    <Normal Ref="HD_Normal" />
    <AoRoughMetal Ref="HD_ORM" />
  </PbrMaterial>''']
for name in ['HD_Head','HD_Elbow','HD_Foot','HD_Bay']:
    glb.mesh(name, *evaluated_geometry(bpy.data.objects[name], graph, True))
    pick = '<MeshView><Mesh Ref="HD_Head" /></MeshView>' if name=='HD_Head' else ''
    xml.append(f'''  <SubPart Id="{name}_Visual">
    <Components>
      <PartModel Key="{name}_Model">
        <Mesh Ref="{name}" />
        <Material Ref="HD_Steel" />
        <RayTracing>Enabled</RayTracing>
      </PartModel>
      {pick}
    </Components>
  </SubPart>'''.replace('      \n',''))
xml.append('''  <Part Id="Clamps_HoldDown" DisplayName="Hold-down Clamp">
    <EditorTags>
      <EditorTag Ref="Coupling" />
      <EditorTag Ref="Radial" />
    </EditorTags>
    <SubParts>
      <SubPart Key="Head" Ref="HD_Head_Visual" />''')
for key in ['Elbow','Foot'] + [f'Bay{i}' for i in range(64)]:
    model = 'Bay' if key.startswith('Bay') else key
    xml.append(f'''      <SubPart Key="{key}" Ref="HD_{model}_Visual">
        <Transform><Scale X="0.001" Y="0.001" Z="0.001" /></Transform>
      </SubPart>''')
xml.append('''    </SubParts>
    <Connectors>
      <Connector Key="SurfaceMount">
        <Transform><Rotation Y="-1.57079632679" /></Transform>
        <Flags>ToSurface</Flags>
      </Connector>
    </Connectors>
    <InertMasses>
      <CustomMass>
        <Mass Kg="18" />
        <MassSpecificInertia Ixx="0.12" Iyy="0.12" Izz="0.06" />
      </CustomMass>
    </InertMasses>
    <Components>
      <ClampsHoldDown Key="HoldDown" Gap="2" Horizontal="0" />
      <Decoupler Key="Release" Force="0">
        <Connector KeyRef="SurfaceMount" />
      </Decoupler>
    </Components>
  </Part>
</Assets>''')
(out/'Meshes/HD.glb').write_bytes(glb.bytes())
(out/'Clamps.xml').write_text('\n'.join(xml)+'\n', encoding='utf-8',newline='\n')
