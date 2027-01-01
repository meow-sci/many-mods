"""Validate the library independently of the game export."""
import bpy
from pathlib import Path
from xml.etree import ElementTree as ET

art = Path(__file__).resolve().parent
bpy.ops.wm.open_mainfile(filepath=str(art/'Library.blend'))
xml = ET.parse(art.parent / 'assets/CarbonNiteNite.xml')
triangles = 0
for name in sorted({row.get("Ref") for row in xml.iter("Mesh")}):
    obj = bpy.data.objects[name]
    mesh = obj.data
    assert mesh.uv_layers.active and obj.parent is None and len(mesh.materials) == 1
    assert all(0 <= value <= 1 for c in mesh.uv_layers.active.data for value in c.uv), name
    mesh.calc_loop_triangles()
    assert all(t.area > 0 for t in mesh.loop_triangles), name
    assert all(n.vector.length > .9 for n in mesh.corner_normals), name
    if name.endswith('Far'):
        assert len(mesh.loop_triangles) in (32,48,952)
    elif name in ('CNN_Reach','CNN_Brace','CNN_Catnap','CNN_Flip'):
        assert len(mesh.loop_triangles) == 3808
    elif name != 'CNN_Dot':
        triangles += len(mesh.loop_triangles)
for image in bpy.data.images:
    if image.name.startswith("CNN_"):
        assert image.filepath.startswith("//") and Path(bpy.path.abspath(image.filepath)).is_file()
assert triangles < 9000
print(f"Library checks passed, {triangles} placed triangles per tube plus two per lit dot")
