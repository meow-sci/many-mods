"""Run in background Blender. Derive the linked part assemblies and game-space design from layout.json."""
import bpy, json, sys
from pathlib import Path
from mathutils import Vector,Quaternion
import xml.etree.ElementTree as ET
from itertools import count
from math import cos, sin, tau
art=Path(__file__).resolve().parent
sys.path.insert(0,str(art))
from propulsion import add_propulsion
prebuilt=art.parent/'assets'/'Vehicles'/'Enterprise'
prebuilt.mkdir(exist_ok=True,parents=True)
layout=json.loads((art/'layout.json').read_text())
parts=layout['parts']
prefix='TW1701_'
visual=lambda name:prefix+'Visual_'+name.removeprefix(prefix)
source=ET.Element('Assets',Library='Library.blend',Atlas='TW1701')
for suffix in ('Diffuse','Normal','ORM','Emissive'):
    ET.SubElement(source,'Texture',Id=prefix+suffix,Category='Vessel',Path=f'Textures/TW1701_{suffix}.ktx2')
material=ET.SubElement(source,'PbrMaterial',Id=prefix+'Finish')
for slot,suffix in [('Diffuse','Diffuse'),('Normal','Normal'),('AoRoughMetal','ORM'),('Emissive','Emissive')]:
    ET.SubElement(material,slot,Ref=prefix+suffix)
for name,model in layout['models'].items():
    wrapper=ET.SubElement(source,'SubPart',Id=visual(name),Model=name)
    comps=ET.SubElement(wrapper,'Components')
    pm=ET.SubElement(comps,'PartModel',Key=name+'_Model')
    ET.SubElement(pm,'Material',Ref=prefix+'Finish')
    ET.SubElement(pm,'RayTracing').text='Enabled'
    # The native part shader uses a scalar mask. Warm the diffuser with
    # short-range point lights, mounted in the shared collector's +Z frame.
    if name==prefix+'Bussard':
        for i in range(6):
            t=tau*(i-1)/5
            radius=10.65 if i else 0
            light=ET.SubElement(comps,'Light',Key=f'TW1701_CollectorGlow{i}')
            ET.SubElement(light,'Type').text='Point'
            pos=ET.SubElement(light,'Transform')
            ET.SubElement(pos,'Position',X=f'{radius*cos(t):.6f}',Y=f'{radius*sin(t):.6f}',Z='10.6' if i else '15.7')
            ET.SubElement(light,'Range',Value='13.5' if i else '14.5')
            ET.SubElement(light,'Intensity',Value='286' if i else '341.25')
            ET.SubElement(light,'Color',R='1',G='0.37',B='0.025')
    if model['collision']:ET.SubElement(comps,'Collider',Key=name+'_Hull')
def xyz(v):
    return dict(zip('XYZ',(format(float(i),'.8g') for i in v)))
def native(v):
    return v[2],v[0],v[1]
def delta(a,b):
    return [round(x-y,5) for x,y in zip(a,b)]
def trs(parent,pos,axis=(0,0,0)):
    tr=ET.SubElement(parent,'Transform')
    ET.SubElement(tr,'Position',xyz(native(pos)))
    ET.SubElement(tr,'Rotation',xyz(axis))
    ET.SubElement(tr,'Scale',xyz((1,1,1)))
def write(xml,path):
    ET.indent(xml,space='  ')
    ET.ElementTree(xml).write(path,encoding='utf-8',xml_declaration=True)
for key,p in parts.items():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version=0
    scene=bpy.context.scene
    scene.name=p['title']
    with bpy.data.libraries.load(str(art/'Library.blend'),link=True) as (src,dst):
        dst.collections=[name for name,offset in p['models']]
    points=[]
    for name,offset in p['models']:
        ob=bpy.data.objects.new(name+'_Placement',None)
        scene.collection.objects.link(ob)
        ob.instance_type='COLLECTION';ob.instance_collection=bpy.data.collections[name]
        ob.instance_collection.library.filepath='//Library.blend'
        ob.location=offset;ob.empty_display_size=.25
        ob['ksa_key']=name.removeprefix(prefix)
        ob['ksa_template']=visual(name)
        ob['ksa_part']=prefix+key
        points += [Vector(v)+Vector(offset) for v in ob.instance_collection.objects[name].bound_box]
    bpy.context.view_layer.update()
    span=[max(q)-min(q) for q in zip(*points)]
    for area in bpy.context.screen.areas:
        if area.type=='VIEW_3D':
            view=area.spaces.active
            view.region_3d.view_distance=max(span)*1.35
            view.shading.color_type='TEXTURE';view.overlay.show_overlays=False
    bpy.ops.wm.save_as_mainfile(filepath=str(art/(key+'.blend')),relative_remap=False,compress=True)
    part=ET.SubElement(source,'Part',Id=prefix+key,DisplayName='NCC-1701 / '+p['title'],Assembly=key+'.blend')
    ET.SubElement(ET.SubElement(part,'EditorTags'),'EditorTag',Ref='Structural')
    connectors=ET.SubElement(part,'Connectors')
    for child,q in parts.items():
        if q['parent']!=key and (child!=key or not p['parent']):continue
        # Mate in opposing directions at the shared world seat.
        seat=delta(q['seat'],p['origin'])
        direction=Vector(native(delta(parts[q['parent']]['origin'],q['origin']))).normalized()
        if child!=key:direction.negate()
        orientation=Vector((0,0,1)).rotation_difference(direction).to_euler('XYZ')
        plug=ET.SubElement(connectors,'Connector',Key='Mount' if child==key else child)
        trs(plug,seat,orientation)
        if child==key:ET.SubElement(plug,'Flags').text='ToSurface'
    mass=ET.SubElement(ET.SubElement(part,'InertMasses'),'CustomMass')
    ET.SubElement(mass,'LocationAsmb',xyz((0,0,0)))
    ET.SubElement(mass,'Mass',Kg=str(p['mass']))
    dx,dy,dz=native(span)
    ET.SubElement(mass,'MassSpecificInertia',Ixx=str(round((dy*dy+dz*dz)/12,4)),Iyy=str(round((dx*dx+dz*dz)/12,4)),Izz=str(round((dx*dx+dy*dy)/12,4)))
vehicle=ET.Element('VehicleSaveData',Id='Enterprise',ActiveSequence='0')
uid=count(1)
def ref(parent,key,pid=None):
    p=parts[key];idx=str(next(uid))
    v=ET.SubElement(parent,'PartRef' if pid else 'RootPartRef',InstanceOf=prefix+key,LocalInstanceId=idx,Stage='0')
    trs(v,delta(p['origin'],parts['Engineering']['origin']))
    if pid:ET.SubElement(v,'PartConnectorRef',Index='0',ConnectedLocalInstanceId=pid)
    for model,offset in sorted(p['models']):
        ET.SubElement(v,'SubPartRef',InstanceOf=visual(model),LocalInstanceId=str(next(uid)),Stage='0')
    for child,b in parts.items():
        if b['parent']==key:ref(v,child,idx)
ref(vehicle,'Engineering')
add_propulsion(source,vehicle,uid)

def add_cabin():
    # Add crew after propulsion to preserve all existing local instance IDs.
    saucer=source.find("Part[@Id='TW1701_Saucer']")
    cabin=ET.SubElement(saucer,'Components')
    saved=vehicle.find(".//PartRef[@InstanceOf='TW1701_Saucer']")
    def module(tag,key,**attrs):
        return ET.SubElement(saved,tag,InstanceOf=key,LocalInstanceId=str(next(uid)),**attrs)

    # Local X is deck-up and Z is bow. Two rows below the bridge dome.
    for row,z in [('Front',1.2),('Rear',-1.2)]:
        for side,y in [('Port',-1),('Starboard',1)]:
            key=row+side
            seat=ET.SubElement(cabin,'IVASeat',Key=key)
            ET.SubElement(seat,'Position',xyz((3,y,z)))
            ET.SubElement(seat,'ForwardAxis',xyz((0,0,1)))
            ET.SubElement(seat,'UpAxis',xyz((1,0,0)))
            module('IVASeatData',key)
    ET.SubElement(cabin,'Control')
    module('ControlData','Control',VehicleName='Enterprise')
    habitat=ET.SubElement(cabin,'Habitat',Key='Cabin',MaxMeals='36')
    ET.SubElement(habitat,'HabitableVolume',M3='24')
    ET.SubElement(habitat,'StorageVolume',M3='0.084')
    ET.SubElement(habitat,'LocationAsmb',xyz((3,0,0)))
    module('HabitatData','Cabin',Meals='36',Canisters='8')
    ET.SubElement(cabin,'RadiationShield',Key='CabinLiner',HullGPerCm2='5')

    # One stock medium capsule supply set per pair of seats.
    for side,y in [('Port',-2),('Starboard',2)]:
        for role,phase,kg,radius,wall,z in [
            ('Air','O2(g)',5.365,.175,8.3,1),
            ('Water','H2O(l)',19.2,.1672,1,-1),
        ]:
            key=side+role
            tank=ET.SubElement(ET.SubElement(cabin,'Tank',Key=key),'SphericalTank')
            ET.SubElement(tank,'LocationAsmb',xyz((2,y,z)))
            ET.SubElement(tank,'Material',Ref='Aluminum.2014',Phase='Solid')
            ET.SubElement(tank,'OuterRadius',M=str(radius))
            ET.SubElement(tank,'WallThickness',Mm=str(wall))
            data=module('TankData',key)
            for node in (tank,data):
                ET.SubElement(node,'RoleAffinity').text=role
            mole=ET.SubElement(data,'Mole',SubstancePhaseId=phase)
            ET.SubElement(mole,'Mass',Kg=str(kg))
            ET.SubElement(mole,'MassFraction',Value='1')

add_cabin()
write(source,art/'TrekWars.source.xml')
write(vehicle,prebuilt/'vehicle.xml')
(prebuilt/'meta.toml').write_text('name = "USS_Enterprise_NCC_1701"\ncreated = 2026-12-27T00:00:00\nupdated = 2026-12-27T00:00:00\nversion = "v2026.12.16.6121"\nsystems = ["Sol"]\n')
