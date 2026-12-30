"""Load a full native Enterprise for the KSA studio. Run from the repository root."""
from pathlib import Path
import sys, json, xml.etree.ElementTree as ET
sys.path.insert(0,str(Path('harness/studio').resolve()))
from part_scene import scene

def review(catalog,save):
    craft=ET.parse(save)
    result=dict(models=[],lights=[])
    for instance in craft.iter():
        if instance.tag not in ('RootPartRef','PartRef'):continue
        if not any(s.get('InstanceOf').startswith('TW1701_Visual_') for s in instance.findall('SubPartRef')):continue
        part=scene(catalog,instance.attrib['InstanceOf'])
        base=instance.find('Transform/Position')
        # +X up to +Y up, relative to the engineering hull at (0,-20.5,-10).
        def mount(item):
            # Undo the save's eastward launch rotation for the studio.
            origin=(float(base.get('X')),-float(base.get('Z')),float(base.get('Y')))
            pos=[a+b for a,b in zip(origin,item.get('position',[0]*3))]
            assert not any(item.get('rotation',[]))
            item.update(rotation=[0,0,90],position=[-pos[1],pos[0]-20.5,pos[2]-10])
        for draw in part['models']:
            mount(draw)
            result['models'].append(draw)
        for light in part.get('lights',[]):
            light['mount']=dict(light['mount'])
            mount(light['mount'])
            result['lights'].append(light)
    if '--nacelles' in sys.argv:
        result['models']=[item for item in result['models'] if item['mesh'].endswith(('Engine','Bussard','Tail'))]
    assert len(result['models'])==(6 if '--nacelles' in sys.argv else 17) and len(result['lights'])==12
    return result

if __name__=='__main__':
    p=Path(sys.argv[1]).resolve()
    save=Path(sys.argv[3]) if len(sys.argv)>3 and sys.argv[3]!="--nacelles" else p/'Vehicles/Enterprise/vehicle.xml'
    Path(sys.argv[2]).write_text(json.dumps(review(p/'TrekWars.xml',save),indent=2),encoding='utf-8')
