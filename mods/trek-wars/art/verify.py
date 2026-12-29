"""Blender-only source checks. No game payloads written.
Run from the many-mods checkout or pass the tools/modeling directory after --.
"""
from pathlib import Path
from mathutils import Vector, Euler
import bpy, sys, xml.etree.ElementTree as ET
art=Path(__file__).resolve().parent
sys.path.insert(0,sys.argv[-1] if '--' in sys.argv else str(art.parents[2]/'tools/modeling'))
import export_parts as ex
src=ET.parse(art/'TrekWars.source.xml').getroot()
vehicle=ET.parse(art.parent/'assets/Vehicles/Enterprise/vehicle.xml').getroot()
collector=src.find("SubPart[@Id='TW1701_Visual_Bussard']")
lamps=collector.findall('Components/Light')
assert len(lamps)==len({light.get('Key') for light in lamps})==6
for i,light in enumerate(lamps):
    pos=Vector([float(light.find('Transform/Position').get(c)) for c in 'XYZ'])
    rgb=[float(light.find('Color').get(c)) for c in 'RGB']
    assert light.findtext('Type')=='Point' and 1==rgb[0]>rgb[1]>rgb[2]>0
    assert 0<float(light.find('Intensity').get('Value'))<400
    assert 8.522<pos.z and 0<pos.length-7.72<float(light.find('Range').get('Value'))
    assert abs(pos.xy.length-(10.65 if i else 0))<.001
assert len(vehicle.findall(".//SubPartRef[@InstanceOf='TW1701_Visual_Bussard']"))==2
print('Verified two warm collectors with six point lights each')
templates={s.get('Id'):(s.get('Model'),s.get('Model')) for s in src.findall('SubPart[@Model]')}
ids=[n.get('LocalInstanceId') for n in vehicle.iter() if n.get('LocalInstanceId')]
assert len(ids)==len(set(ids))==60
library=art/'Library.blend'
ex.open_blend(library)
def verify_finish():
    refs={s.tag:s.get('Ref') for s in src.find('PbrMaterial')}
    assert refs=={role:'TW1701_'+name for role,name in [('Diffuse','Diffuse'),('Normal','Normal'),('AoRoughMetal','ORM'),('Emissive','Emissive')]}
    for ref in refs.values():
        image=bpy.data.images[ref+'.png']
        assert image.packed_file and tuple(image.size)==(4096,4096),ref
        if ref.endswith(('ORM','Normal')):assert image.colorspace_settings.name=='Non-Color'
    assert bpy.data.objects['TW1701_Bussard']['lamp_count']==6
    reflector=bpy.data.objects['TW1701_Reflector'].data
    patch=[(uv.uv.x*4096-176,(1-uv.uv.y)*4096-176)
           for uv in reflector.uv_layers.active.data if uv.uv.x<.09 and uv.uv.y>.91]
    assert patch and 158 < max((x*x+y*y)**.5 for x,y in patch) < 160, 'Missing gold reflector projection'
    # The reflector uses the four corners of the upper half of the atlas. Gold is top
    # left, the bronze hub at bottom left, and brass and nickel on the right.
    corners=set()
    for item in reflector.uv_layers.active.data:
        u,v=item.uv
        assert min(u,1-u)<.09 and (v>.91 or .5<v<.59), 'Shared alloy swatch on deflector'
        corners.add((u>.5,v>.75))
    assert len(corners)==4, 'Missing deflector material'
    # These two coaxial bands are on different meshes. Both must use the
    # bronze wall strip, including the aft band on the engineering hull.
    for model,radius in [('DeflectorWell',5.41),('Secondary',10.9)]:
        mesh=bpy.data.objects['TW1701_'+model].data
        strip=mesh.uv_layers.active.data
        wall={v.index for v in mesh.vertices if abs(v.co.x**2+v.co.z**2-radius**2)<.001}
        assert wall, model
        for loop in mesh.loops:
            if loop.vertex_index in wall:
                u,v=strip[loop.index].uv
                assert 8 < u*4096 < 251 and 1756 < (1-v)*4096 < 1825, model
    print('Verified four packed 4K maps, deflector alloys, both bronze bands and six collector lamps',flush=True)
verify_finish()
graph=ex.enable_mesh_evaluation()
total=0
for name,_ in templates.values():
    col=ex.library_collection(bpy.context.scene.collection.children,library,name)
    assert name in col.objects
    for obj in col.objects:
        assert obj.name in [name,name+'_VM',name+'_Collision']
        if obj.name==name:
            total+=len(obj.data.loop_triangles)
            assert obj.data.uv_layers.active
            assert all(0<=value<=1 for uv in obj.data.uv_layers.active.data for value in uv.uv)
        if obj.name.endswith('_Collision'):ex.validate_hull(obj.name,[(v.co.x,v.co.y,v.co.z) for v in obj.data.vertices])
        assert all(t.area>0 for t in obj.data.loop_triangles),obj.name
        assert all(n.vector.length>.9 for n in obj.data.corner_normals),obj.name
print('Verified library geometry, UVs, normals and hull volumes:',total,flush=True)
def read(el,n='Position'):
    return Vector(tuple(float(el.find('Transform/'+n).get(c)) for c in 'XYZ'))
expected={}
parts={p.get('Id'):p for p in src.findall('Part')}
def rotate(node):
    return Euler(read(node,'Rotation'),'XYZ').to_matrix()
unlaunch=Euler((1.5707963267948966,0,0),'XYZ').to_matrix()
for node in vehicle.iter():
    if node.tag not in ('RootPartRef','PartRef'): continue
    pid=node.get('InstanceOf')
    part=parts[pid]
    if not part.get('Assembly'):
        assert pid in ('TW1701_Lift','TW1701_Warp','TW1701_RCS')
        assert [s.get('Ref') for s in part.findall('SubParts/SubPart')]==[s.get('InstanceOf') for s in node.findall('SubPartRef')]
        continue
    placements,_=ex.read_assembly(art/part.get('Assembly'),library,templates,None)
    assert [s.get('Ref') for s in placements]==[s.get('InstanceOf') for s in node.findall('SubPartRef')],pid
    for item in placements:
        expected[pid,item.get('Key')]=unlaunch@(read(node)+rotate(node)@read(item))
    for child in node.findall('PartRef'):
        attach=child.find('PartConnectorRef')
        assert attach.get('ConnectedLocalInstanceId')==node.get('LocalInstanceId')
        relative=child.get('InstanceOf').removeprefix('TW1701_')
        socket=part.find(f'Connectors/Connector[@Key="{relative}"]')
        plug=parts[child.get('InstanceOf')].findall('Connectors/Connector')[int(attach.get('Index'))]
        assert (read(node)+rotate(node)@read(socket)-read(child)-rotate(child)@read(plug)).length<.0001
        axis=lambda x:Euler(read(x,'Rotation'),'XYZ').to_matrix()@Vector((0,0,1))
        assert (rotate(node)@axis(socket)).dot(rotate(child)@axis(plug))<-.9999
# Check thrust in the actual launch frame, including the rotated bridge.
refs={p.get('InstanceOf'):p for p in vehicle.iter() if p.tag in ('RootPartRef','PartRef')}
assert len(refs)==12
saucer=refs['TW1701_Saucer']
seats=parts['TW1701_Saucer'].findall('Components/IVASeat')
assert len(src.findall('.//IVASeat'))==len(seats)==4
assert [s.get('Key') for s in seats]==[s.get('InstanceOf') for s in saucer.findall('IVASeatData')]
assert len({s.get('Key') for s in seats})==4
assert all(not s.get('AssignedKittenName') for s in saucer.findall('IVASeatData'))
positions=set()
for seat in seats:
    def axis(tag):
        return Vector(tuple(float(seat.find(tag).get(c)) for c in 'XYZ'))
    pos=axis('Position')
    assert -10<pos.x<6 and pos.yz.length<5
    positions.add(tuple(pos))
    assert (rotate(saucer)@axis('ForwardAxis')-Vector((0,1,0))).length<.0001
    assert (rotate(saucer)@axis('UpAxis')-Vector((1,0,0))).length<.0001
assert len(positions)==4
assert saucer.find('HabitatData').get('Meals')=='36'
assert sorted(t.findtext('RoleAffinity') for t in saucer.findall('TankData'))==['Air','Air','Water','Water']
origin=Vector((0,0,0))
dry=sum(float(p.find('InertMasses/CustomMass/Mass').get('Kg')) for p in parts.values())
cm=sum((read(refs[k])*float(p.find('InertMasses/CustomMass/Mass').get('Kg')) for k,p in parts.items()),origin)/dry
for key,stage,axis in [('Lift',1,(1,0,0)),('Warp',2,(0,1,0)),('RCS',0,None)]:
    pid='TW1701_'+key
    ref,part=refs[pid],parts[pid]
    assert (read(ref)-cm).length<.0001
    assert part.find('Components/Tank/SphericalTank/LocationAsmb').attrib==dict.fromkeys('XYZ','0')
    if stage:
        assert ref.find('EngineController').get('Sequence')==str(stage)
        assert ref.find('EngineController').get('ActiveInStage')=='false'
        assert (rotate(ref)@Vector((1,0,0))-Vector(axis)).length<.0001
    else:
        assert len(ref.findall("ThrusterController[@ActiveInStage='true']"))==12
    torques=set()
    thrusts=set()
    for rocket in part.findall('Rockets/Rocket'):
        force=Vector((0,0,0))
        torque=Vector((0,0,0))
        exits=rocket.findall('Nozzles/Nozzle')
        if stage==1:
            assert len(exits)==7
            assert abs(sum(float(n.find('ExitDiameter').get('M'))**2 for n in part.findall('RocketNozzles/DeLavalNozzle'))-4*1.25**2)<.00001
        for exit_ref in exits:
            nozzle=part.find("RocketNozzles/DeLavalNozzle[@Key='%s']"%exit_ref.get('KeyRef'))
            assert (nozzle.find('ReactionPlumes') is not None)==(stage==1)
            vector=lambda field:rotate(ref)@Vector(tuple(float(nozzle.find(field).get(c)) for c in 'XYZ'))
            thrust=-vector('ExhaustDirection')*float(nozzle.find('ExitDiameter').get('M'))**2
            force+=thrust
            torque+=vector('ExhaustLocation').cross(thrust)
        if stage:
            assert torque.length<.001 and (force.normalized()-Vector(axis)).length<.0001
        else:
            assert (force.length<.001)!=(torque.length<.001)
            if force.length>.001:thrusts.add(tuple(round(c) for c in force.normalized()))
            if torque.length>.001:torques.add(tuple(round(c) for c in torque.normalized()))
    if not stage:assert len(torques)==len(thrusts)==6
print('Verified centered lift, eastward drive and all six degrees of freedom')
ex.open_blend(art/'Enterprise.blend')
verify_finish()
sc=bpy.context.scene
assert sc.name.startswith('Trek Wars')
origin=Vector((0,-90,-34.5))
assert len(expected)==17
bounds=[]
for obj in sc.objects:
    if 'ksa_key' not in obj:continue
    pos=obj.location-origin
    assert (Vector((pos.z,pos.x,pos.y))-expected.pop((obj['ksa_part'],obj['ksa_key']))).length<.0001
    assert obj.instance_collection.name==templates[obj['ksa_template']][0]
    bounds.extend([obj.location+v.co for v in obj.instance_collection.objects[obj.instance_collection.name].data.vertices])
assert not expected
span=[max(a)-min(a) for a in zip(*bounds)]
assert abs(span[0]-127.102)<.03 and abs(span[1]-288.646)<.03
print('PASS | 9 part assemblies, 15 models, 17 placements, 3 propulsion modules, 11 connector pairs, 4 crew seats, 60 unique IDs | dimensions',span,flush=True)
