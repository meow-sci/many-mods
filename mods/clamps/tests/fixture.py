"""Build the mixed SRB/liquid test design from the repository's stock Zimple."""
from pathlib import Path
import xml.etree.ElementTree as ET
from math import pi,cos,sin
tests = Path(__file__).resolve().parent
design = ET.parse(tests.parents[1]/'influenced/tests/game/vehicles/zimple/vehicle.xml')
design.getroot().set("Id","hold-test")
for component in design.iter():
    if component.tag == 'DecouplerData':
        component.set('Sequence','4')
    elif int(component.get('Sequence','0')) > 1:
        component.set('Sequence',str(int(component.get('Sequence'))+2))
tank = design.find(".//PartRef[@LocalInstanceId='395']")
for i in range(4):
    angle = i*pi/2
    mount = ET.SubElement(tank,"PartRef",InstanceOf="Clamps_HoldDown",LocalInstanceId=str(5000+100*i),Stage="0")
    transform = ET.SubElement(mount,"Transform")
    ET.SubElement(transform,"Position",X="-3.62",Y=str(round(1.5*sin(angle),4)),Z=str(round(-1.5*cos(angle),4)))
    ET.SubElement(transform,"Rotation",X=str(angle),Y="0",Z="0")
    ET.SubElement(transform,"Scale",X="1",Y="1",Z="1")
    ET.SubElement(mount,"PartConnectorRef",Index="0",ConnectedLocalInstanceId="395")
    ET.SubElement(mount,"DecouplerData",InstanceOf="Release",LocalInstanceId=str(5001+i*100),Sequence=str(2+i%2))
ET.indent(design)
out = tests/'game/vehicles/hold-test'
out.mkdir(parents=True,exist_ok=True)
design.write(out/'vehicle.xml',encoding="utf-8")
def metadata(path):
    (path/'meta.toml').write_text(f'name = "{path.name}"\nversion = "v2026.12.16.6121"\nsystems = ["Sol"]\n')
metadata(out)

# Hang one motor 0.55 m below the other bells and keep one off-axis clamp.
for i in (5100,5200,5300):
    tank.remove(tank.find(f"PartRef[@LocalInstanceId='{i}']"))
design.find(".//PartRef[@LocalInstanceId='417']/Transform/Position").set("X","-16.4462")
mount = tank.find("PartRef[@LocalInstanceId='5000']")
mount.find("DecouplerData").set('Sequence','1')
for engine in design.iter("EngineController"):
    engine.set('Sequence','2')
out = out.parent/'offset-test'
out.mkdir(exist_ok=True)
design.getroot().set("Id",out.name)
design.write(out/'vehicle.xml',encoding="utf-8")
metadata(out)
