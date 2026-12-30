"""Cycles optical test. From Blender --background Enterprise.blend -P glass_review.py -- output-directory [draft]"""
import sys,bpy
from mathutils import Vector as V
from pathlib import Path
output,*args=sys.argv[sys.argv.index('--')+1:]
out=Path(output).resolve()
out.mkdir(exist_ok=True,parents=True)
s=bpy.context.scene
cam=s.camera
cam.data.lens=67
s.cycles.samples=10 if args else 30
s.render.resolution_percentage=36 if args else 72
s.cycles.max_bounces=12
s.cycles.transmission_bounces=8
s.view_settings.exposure=-1.85
s.cycles.use_denoising=True
s.render.use_persistent_data=True
for light in bpy.data.lights:
    if light.name.startswith('Key'):
        light.shape='RECTANGLE';light.size=172;light.size_y=43
for key,coord,axis,distance in [
    ('Beacon',(-46.25,-80.88,21.89),(-.78,.35,.56),3.28),
    ('BridgeLamp',(6.162,3.876,16.05),(.63,1,.56),3.58),
    ('Clamp',(-53.23,-79.36,17.57),(-1,.66,.22),6.81),
    ('Marker',(57.70,0,3.53),(.95,.28,.50),7.65),
    ('Amber',(0,9.59,14.1),(.32,.8,1.04),10.85),
    ('Collector',(-46.25,-84.8,13.55),(-.68,1,.21),72),
    ('Bridge',(0,2,13.2),(.5,1,.6),56)]:
    if args and args[0]=='clamp' and key!='Clamp':continue
    # A broad rim light reflects almost directly back at the lens on the
    # retainer. Flag the strip to leave a reflection running across the plate.
    rim=next(o for o in s.objects if o.type=='LIGHT' and o.name.startswith('Rim'))
    previous=rim.matrix_world.copy()
    original=(rim.data.shape,rim.data.size,rim.data.energy)
    if key=='Clamp':
        s.view_settings.exposure=-2.55
        rim.data.shape='RECTANGLE';rim.data.size=156;rim.data.size_y=28;rim.data.energy=1.25e6
        rim.location=V(coord)+V((-.55,-.43,.84))*159
        rim.rotation_euler=(V(coord)-rim.location).to_track_quat('-Z','Y').to_euler()
        rim.rotation_euler.rotate_axis('Z',.6)
    target=V(coord)
    cam.location=target+V(axis).normalized()*distance
    cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
    s.render.filepath=str(out/f'Studio-{key}.png')
    bpy.ops.render.render(write_still=True)
    rim.data.shape,rim.data.size,rim.data.energy=original
    rim.matrix_world=previous
    s.view_settings.exposure=-1.85
