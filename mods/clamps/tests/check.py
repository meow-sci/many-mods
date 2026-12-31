"""Check the shipped part and the order expected by Tower.Fit without a game."""
from pathlib import Path
import json
import struct
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
assets = root / 'assets'
xml = ET.parse(assets / 'Clamps.xml')
part = xml.find("Part[@Id='Clamps_HoldDown']")
assert part.find("Connectors/Connector/Flags").text == "ToSurface"
assert part.find("Components/ClampsHoldDown").attrib == {'Key':'HoldDown','Gap':'2','Horizontal':'0'}
assert part.find("InertMasses") is None
assert not xml.findall(".//Collider")
release = part.find('Components/Decoupler')
assert float(release.get('Force')) == 0
assert part.find('Connectors/Connector').get('Key') == release.find('Connector').get('KeyRef')
slots = part.findall("SubParts/SubPart")
assert [slot.get("Ref") for slot in slots] == [
    f'HD_{name}_Visual' for name in ['Head', 'Elbow', 'Foot']+['Bay']*64+['Trunnion']]
assert len(set(slot.get('Key') for slot in slots)) == len(slots)
assert len(xml.findall('.//MeshView')) == 1
blob = (assets/xml.find('MeshAtlas').get('Path')).read_bytes()
assert blob[:4] == b'glTF' and struct.unpack_from('<I',blob,8)[0] == len(blob)
doc = json.loads(blob[20:20+struct.unpack_from('<I',blob,12)[0]])
assert {m['name'] for m in doc['meshes']} == {m.get('Ref') for m in xml.findall('.//Mesh')}
for m in doc['meshes']:
    prim, = m['primitives']
    assert set(prim['attributes']) == {'POSITION','NORMAL','TEXCOORD_0'}
    if m['name'] == 'HD_Bay':
        pos = doc['accessors'][prim['attributes']['POSITION']]
        assert abs(pos['min'][0]) < 1e-5 and abs(pos['max'][0]-1.25) < 1e-5
for texture in xml.findall('Texture'):
    path = assets / texture.get('Path')
    assert path.with_suffix('.toml').is_file()
    assert path.read_bytes().startswith(b'\xabKTX 20')
print('Clamps template, staging, bay layout, GLB and KTX2 contracts passed.')
