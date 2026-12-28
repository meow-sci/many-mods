"""Render detail views using the shared Beam profile with a manually framed camera."""
import sys,json,bpy
from pathlib import Path
from mathutils import Vector
art=Path(__file__).resolve().parent
tools,output,*args=sys.argv[sys.argv.index('--')+1:]
sys.path.insert(0,tools)
import showcase
target=Path(output).resolve()
target.mkdir(exist_ok=True,parents=True)
# aim, sight line toward the camera, camera distance
shots={
    'Beacon':((-46.25,-80.88,21.89),(-.78,.35,.56),3.04),
    'BridgeLamp':((6.162,3.876,16.05),(.63,1,.56),3.31),
    'Marker':((57.7,0,3.54),(.62,.85,.58),7.5),
    'Bridge':((0,2.8,13.2),(.49,1,.52),61),
    'Amber':((0,9.59,14.15),(.38,.75,1.06),10.37),
    'Collar':((-53.1,-80.55,17.55),(-1,.57,.31),13.6),
    'Clamp':((-53.23,-79.36,17.57),(-1,.66,.22),6.3),
    'Cooling':((40,-194,20.05),(-.86,-.74,.85),54.5),
    'Dish':((0,-36.9,-34.5),(.69,1,.15),61),
    'Collector':((-46.25,-84.8,13.55),(-.835,1,.178),72),
    'Registry':((0,24,6),(-.29,1,.92),174),
    'Pennant':((13.65,-68,-33.6),(1,.35,.16),103),
    'Grille':((-38.5,-143,13.9),(1,.36,.27),125),
    'Cowling':((46.25,-206,14),(.75,-1,.365),77),
}
views=args if args and args[0]!='quick' else list(shots)[:6] if args else list(shots)
size=(1800,1030) if not args or args==['Collar'] else (1152,658)
def frame(camera,points,center,span,direction,size,margin):
    x,dir_,dist=next(v for v in shots.values() if v[1]==direction)
    point=Vector(x)
    camera.data.type='PERSP'
    camera.data.lens=62
    camera.data.clip_start=.1
    camera.data.clip_end=3000
    showcase.aim(camera,point,point+Vector(direction).normalized()*dist)
showcase.frame_perspective=frame
part=dict(id='NCC1701',scene='Trek Wars | NCC-1701',source=art/'Enterprise.blend',directions={k:v[1] for k,v in shots.items()})
showcase.render_part(part,['ksa'],{'ksa':showcase.config_profile('ksa',{})},views,size,20 if not args or args==['Collar'] else 8,target,1,False)
