"""Build a data-only test contributor with unrelated part IDs and one native craft."""

from pathlib import Path
import shutil
import xml.etree.ElementTree as ET

repo = Path(__file__).resolve().parents[4]
source = repo / 'mods/ooo-rovers/assets'
stage = repo / '.harness/fixtures/independent-rover-pack'
stage.mkdir(parents=True, exist_ok=True)
for folder in ('Meshes', 'Textures'):
    shutil.copytree(source / folder, stage / folder, dirs_exist_ok=True)
craft = ET.parse(source / 'Vehicles/Plank/vehicle.xml')
references = {element.get('InstanceOf') for element in craft.iter() if element.tag in {'RootPartRef', 'PartRef', 'SubPartRef'}}
parts = ET.parse(source / 'OutOfOptionsRovers.xml')
part_ids = {element.get('Id') for element in parts.getroot() if element.tag in {'Part', 'SubPart'} and element.get('Id') in references}
renamed = {part_id: 'Independent_' + part_id.removeprefix('OutOfOptions_Rover_') for part_id in part_ids}
for element in list(parts.getroot()):
    if element.tag in {'Part', 'SubPart'}:
        if element.get('Id') not in renamed:
            parts.getroot().remove(element)
            continue
        element.set('Id', renamed[element.get('Id')])
        for node in element.iter():
            if node.tag == 'SubPart' and node.get('Ref') in renamed:
                node.set('Ref', renamed[node.get('Ref')])
parts.write(stage / 'ExampleParts.xml', encoding='utf-8', xml_declaration=True)
for element in craft.iter():
    if element.get('InstanceOf') in renamed:
        element.set('InstanceOf', renamed[element.get('InstanceOf')])
craft.getroot().set('Id', 'IndependentBuggy')
vehicle = stage / 'MyCrafts/Example'
vehicle.mkdir(parents=True, exist_ok=True)
craft.write(vehicle / 'vehicle.xml', encoding='utf-8', xml_declaration=True)
(vehicle / 'meta.toml').write_text((source / 'Vehicles/Plank/meta.toml').read_text().replace('name = "Plank"', 'name = "IndependentBuggy"'), encoding='utf-8')
(stage / 'ExamplePrebuilts.xml').write_text('''<Assets>
  <OutOfOptionsPrebuilt Id="IndependentBuggy" Name="Independent Buggy" Path="MyCrafts/Example" />
  <OutOfOptionsPrebuilt Id="MissingBuggy" Name="Missing Buggy" Path="MyCrafts/Missing" />
</Assets>
''', encoding='utf-8')
(stage / 'mod.toml').write_text('''name = "Independent Rover Fixture"
version = "0.1.0"
author = "test"
assets = ["ExampleParts.xml", "ExamplePrebuilts.xml"]
''', encoding='utf-8')
print(f'Independent fixture: {len(renamed)} renamed part templates, one native design, one intentionally incomplete design.')
