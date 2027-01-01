"""Export only the native visual meshes named in the part definition."""
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
import bpy

art = Path(__file__).resolve().parent
out = art.parent / 'assets'
sys.path.insert(0,str(art.parents[2]/'tools/modeling'))
from export_parts import Glb, evaluated_geometry

bpy.ops.wm.open_mainfile(filepath=str(art/'Library.blend'))
for group in bpy.context.scene.collection.children:
    group.hide_viewport = False
graph = bpy.context.evaluated_depsgraph_get()
glb = Glb()
xml = ET.parse(out/'CarbonNiteNite.xml')
for name in sorted({node.get('Ref') for node in xml.iter('Mesh')}):
    obj = bpy.data.objects[name]
    glb.mesh(name,*evaluated_geometry(obj,graph,True))
(out/'Meshes').mkdir(exist_ok=True)
(out/'Meshes/CNN.glb').write_bytes(glb.bytes())
